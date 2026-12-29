using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Recruiter.Core;

/// <summary>The smallest place that the game's Player Search can look in, such as Limsa Lominsa.</summary>
public sealed record SearchZone(string Name, ushort Place);

/// <summary>One location in the game's Player Search window, such as La Noscea, with all of its zones.</summary>
public sealed record SearchArea(string Name, IReadOnlyList<SearchZone> Zones);

public sealed record SearchStep(ProspectKind Kind, int MinLevel, int MaxLevel)
{
    /// <summary>Which jobs to include, one bit each. All of them unless one level alone is too full.</summary>
    public ulong Jobs { get; init; } = ulong.MaxValue;

    /// <summary>Where to look. Null means everywhere at once.</summary>
    public SearchArea? Area { get; init; }

    /// <summary>Where it looks, for the user.</summary>
    public string Place => Area == null ? "every zone" : Area.Zones.Count == 1 ? Area.Zones[0].Name : Area.Name;

    /// <summary>Halves the zones, then the level range, and then the jobs. Null when none of them is possible.</summary>
    public (SearchStep First, SearchStep Second)? Split()
    {
        if (Area is { Zones.Count: > 1 } area)
        {
            var half = area.Zones.Count / 2;
            return (this with { Area = area with { Zones = area.Zones.Take(half).ToList() } },
                this with { Area = area with { Zones = area.Zones.Skip(half).ToList() } });
        }

        if (MinLevel < MaxLevel)
        {
            var middle = (MinLevel + MaxLevel) / 2;
            return (this with { MaxLevel = middle }, this with { MinLevel = middle + 1 });
        }

        var bits = BitOperations.PopCount(Jobs);
        if (bits < 2)
            return null;

        var rest = Jobs;
        for (var i = 0; i < bits / 2; i++)
            rest &= rest - 1; // Clears the lowest set bit.
        return (this with { Jobs = Jobs & ~rest }, this with { Jobs = rest });
    }
}

/// <summary>
/// Decides which searches to run. The game returns at most 200 players for one search, so a full one is
/// repeated as two smaller ones until everything fits. Looks everywhere at once first, which includes places that
/// belong to no area, and then in each area, for anyone the first searches left out. Every search is for both kinds of
/// players together. Only when a kind is missing is it searched alone, and if that finds someone, the game does not look
/// for both together, so each area is searched for one kind after the other.
/// </summary>
public sealed class SearchPlan
{
    public const int GameLimit = 200;
    public const int PageSize = 10;
    public const int MaxLevel = 100;

    /// <summary>Keeps a very busy world from searching forever.</summary>
    public const int MaxSearches = 150;

    private enum Phase
    {
        Everywhere,
        MissingKinds,
        Areas,
        OtherZones,
    }

    private readonly Stack<(SearchStep Step, double Share)> remaining = new();
    private readonly IReadOnlyList<SearchArea> areas;

    // The part of the progress for each phase, and for each area.
    private readonly double stepShare;

    // One step for each zone after the first of an area, in case it turns out that the game only looks in the first.
    private readonly List<SearchStep> others = [];
    private bool othersWork;
    private Phase phase;
    private ProspectKind seen;
    private bool missedKind;
    private int done;
    private bool foundAnyone;

    public SearchPlan(IReadOnlyList<SearchArea>? areas = null)
    {
        this.areas = areas ?? [];
        stepShare = 1.0 / (this.areas.Count > 0 ? this.areas.Count + 3 : 2);
        Add(ProspectKind.Both, null, stepShare);
    }

    /// <summary>The search to run now, or null when finished.</summary>
    public SearchStep? Current => done < MaxSearches && remaining.TryPeek(out var next) ? next.Step : null;

    /// <summary>True when some players were probably left out.</summary>
    public bool Incomplete { get; private set; }

    /// <summary>
    /// How much is done, from 0 to 1. Each search owns a share, and a full one passes two thirds of it on to the
    /// two that replace it, so this never goes back.
    /// </summary>
    public double Progress { get; private set; }

    /// <summary>The part of the progress that the current search is sure to add, even if it has to be split.</summary>
    public double CurrentShare => Current != null ? remaining.Peek().Share / 3 : 0;

    /// <summary>True when the last page was full, so another one may still be on its way.</summary>
    public static bool MayHaveMore(int returned) => returned is > 0 and < GameLimit && returned % PageSize == 0;

    /// <param name="returned">How many players the game returned.</param>
    /// <param name="cutOff">Players were still coming in when the time was up.</param>
    /// <param name="kinds">The kinds of players that were in the results.</param>
    /// <param name="othersSeen">Someone came back who is not in the first zone, which proves that the game looks in all.</param>
    public void Complete(int returned, bool cutOff = false, ProspectKind kinds = ProspectKind.Both, bool othersSeen = false)
    {
        Incomplete |= cutOff;
        var (step, share) = remaining.Pop();
        done++;
        if (returned > 0)
        {
            foundAnyone = true;
            seen |= kinds;
            missedKind |= phase == Phase.MissingKinds && (kinds & step.Kind) != 0;
        }

        othersWork |= othersSeen;
        if (returned >= GameLimit)
        {
            if (step.Split() is { } halves)
            {
                share /= 3;
                remaining.Push((halves.Second, share));
                remaining.Push((halves.First, share));
            }
            else
            {
                Incomplete = true;
            }
        }
        else if (step.Area is { Zones.Count: > 1 } area)
        {
            others.AddRange(area.Zones.Skip(1).Select(zone => step with { Area = area with { Zones = [zone] } }));
        }

        Progress += share;
        while (remaining.Count == 0 && phase != Phase.OtherZones)
            StartNextPhase();
        if (remaining.Count == 0)
            Progress = 1;
        if (done >= MaxSearches && remaining.Count > 0)
            Incomplete = true;
    }

    private void StartNextPhase()
    {
        phase++;
        switch (phase)
        {
            case Phase.MissingKinds:
                // The last one added is searched first.
                ProspectKind[] missing = [.. new[] { ProspectKind.Returner, ProspectKind.NewAdventurer }.Where(kind => !seen.HasFlag(kind))];
                foreach (var kind in missing)
                    Add(kind, null, stepShare / missing.Length);
                if (missing.Length == 0)
                    Progress += stepShare;
                break;

            // When nobody came back from anywhere, the search is not working, and every area would only take longer.
            case Phase.Areas when foundAnyone:
                foreach (var area in areas.Reverse())
                {
                    if (!missedKind)
                    {
                        Add(ProspectKind.Both, area, stepShare);
                        continue;
                    }

                    Add(ProspectKind.Returner, area, stepShare / 2);
                    Add(ProspectKind.NewAdventurer, area, stepShare / 2);
                }

                break;
            case Phase.OtherZones when !othersWork:
                others.ForEach(step => remaining.Push((step, stepShare / others.Count)));
                break;
        }
    }

    private void Add(ProspectKind kind, SearchArea? area, double share) =>
        remaining.Push((new SearchStep(kind, 1, MaxLevel) { Area = area }, share));
}
