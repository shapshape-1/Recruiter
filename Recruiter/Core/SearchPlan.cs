using System.Collections.Generic;
using System.Numerics;

namespace Recruiter.Core;

/// <summary>One area that the game's Player Search can look in. Some hold several zones, such as La Noscea.</summary>
public sealed record SearchArea(string Name, ushort Place);

public sealed record SearchStep(ProspectKind Kind, int MinLevel, int MaxLevel)
{
    /// <summary>Which jobs to include, one bit each. All of them unless one level alone is too full.</summary>
    public ulong Jobs { get; init; } = ulong.MaxValue;

    /// <summary>Where to look. Null means everywhere at once.</summary>
    public SearchArea? Area { get; init; }

    /// <summary>Another area for the same search, or null.</summary>
    public SearchArea? Second { get; init; }

    /// <summary>Where it looks, for the user.</summary>
    public string Place => Area == null ? "every zone" : Second == null ? Area.Name : $"{Area.Name} and {Second.Name}";

    /// <summary>
    /// Looks for both kinds everywhere, to see if the game takes them in one search. If so, each area needs only one.
    /// </summary>
    public bool IsTrial => Kind == ProspectKind.Both && Area == null;

    /// <summary>Halves the areas, then the level range, and then the jobs. Null when none of them is possible.</summary>
    public (SearchStep First, SearchStep Second)? Split()
    {
        if (Second != null)
            return (this with { Second = null }, this with { Area = Second, Second = null });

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
/// belong to no area, and then in every area, two at a time, for anyone the first searches left out. The areas are searched for both kinds
/// of players at once when the game can do that, and otherwise for one kind after the other.
/// </summary>
public sealed class SearchPlan
{
    public const int GameLimit = 200;
    public const int PageSize = 10;
    public const int MaxLevel = 100;

    /// <summary>Keeps a very busy world from searching forever.</summary>
    public const int MaxSearches = 150;

    private readonly Stack<(SearchStep Step, double Share)> remaining = new();
    private readonly IReadOnlyList<SearchArea> areas;
    private readonly double stepShare;

    // The second areas that were searched, to search them alone if it turns out that the game ignores them.
    private readonly List<SearchStep> seconds = [];
    private bool secondsWork;
    private int done;
    private bool foundAnyone;

    public SearchPlan(IReadOnlyList<SearchArea>? areas = null)
    {
        this.areas = areas ?? [];
        stepShare = 1.0 / (this.areas.Count > 0 ? ((this.areas.Count + 1) / 2) + 4 : 2);

        // The last one added is searched first.
        if (this.areas.Count > 0)
            Add(ProspectKind.Both, null, stepShare);
        Add(ProspectKind.Returner, null, stepShare);
        Add(ProspectKind.NewAdventurer, null, stepShare);
    }

    private void Add(ProspectKind kind, SearchArea? area, double share, SearchArea? second = null) =>
        remaining.Push((new SearchStep(kind, 1, MaxLevel) { Area = area, Second = second }, share));

    private void AddAreas(bool together)
    {
        for (var i = (areas.Count - 1) / 2 * 2; i >= 0; i -= 2)
        {
            var second = i + 1 < areas.Count ? areas[i + 1] : null;
            if (together)
            {
                Add(ProspectKind.Both, areas[i], stepShare, second);
                continue;
            }

            Add(ProspectKind.Returner, areas[i], stepShare / 2, second);
            Add(ProspectKind.NewAdventurer, areas[i], stepShare / 2, second);
        }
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
    /// <param name="allKinds">False when a kind of player that is online was missing from the results.</param>
    /// <param name="secondSeen">Someone in the second area came back, which proves that the game looks in both.</param>
    public void Complete(int returned, bool cutOff = false, bool allKinds = true, bool secondSeen = false)
    {
        Incomplete |= cutOff;
        var (step, share) = remaining.Pop();
        done++;

        if (step.IsTrial)
        {
            AddAreas(returned > 0 && allKinds);
        }
        else if (returned >= GameLimit)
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
        else if (step.Second != null)
        {
            seconds.Add(step with { Area = step.Second, Second = null });
        }

        Progress += share;
        secondsWork |= secondSeen;
        if (remaining.Count == 0 && areas.Count > 0)
        {
            if (secondsWork || seconds.Count == 0)
                Progress = 1;
            else
                seconds.ForEach(s => remaining.Push((s, stepShare / seconds.Count)));
            seconds.Clear();
        }

        // When nobody came back from anywhere, the search is not working, and every area would only take longer.
        foundAnyone |= returned > 0;
        if (!foundAnyone && (remaining.Count == 0 || remaining.Peek().Step.IsTrial))
        {
            remaining.Clear();
            Progress = 1;
        }

        if (done >= MaxSearches && remaining.Count > 0)
            Incomplete = true;
    }
}
