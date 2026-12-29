using System.Collections.Generic;
using System.Numerics;

namespace Recruiter.Core;

public sealed record SearchStep(ProspectKind Kind, int MinLevel, int MaxLevel)
{
    /// <summary>Which jobs to include, one bit each. All of them unless one level alone is too full.</summary>
    public ulong Jobs { get; init; } = ulong.MaxValue;

    /// <summary>Halves the level range, or the jobs once a single level is left. Null when neither is possible.</summary>
    public (SearchStep First, SearchStep Second)? Split()
    {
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
/// repeated as two smaller ones until everything fits.
/// </summary>
public sealed class SearchPlan
{
    public const int GameLimit = 200;
    public const int PageSize = 10;
    public const int MaxLevel = 100;

    /// <summary>Keeps a very busy world from searching forever.</summary>
    public const int MaxSearches = 40;

    private readonly Stack<(SearchStep Step, double Share)> remaining = new();
    private int done;

    public SearchPlan()
    {
        remaining.Push((new SearchStep(ProspectKind.Returner, 1, MaxLevel), 0.5));
        remaining.Push((new SearchStep(ProspectKind.NewAdventurer, 1, MaxLevel), 0.5));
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
    public void Complete(int returned, bool cutOff = false)
    {
        Incomplete |= cutOff;
        var (step, share) = remaining.Pop();
        done++;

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

        Progress += share;
        if (done >= MaxSearches && remaining.Count > 0)
            Incomplete = true;
    }
}
