using System;

namespace Recruiter.Core;

/// <summary>
/// How long to wait for a search. The game says when it has sent everyone, and then there is no need to wait. When it
/// does not say so, a search ends once no more players come in.
/// </summary>
public sealed class SearchPace
{
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(2.5);

    /// <summary>Results arrive in pages of 10, so a search without a signal ends when the count stops growing.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(1.5);

    // Ending after a full page could miss everyone on a page that is late, so those get longer.
    private static readonly TimeSpan FullPage = TimeSpan.FromSeconds(5);
    // Once the game is known to say so when nobody is found, silence means it skipped the search. Short enough to do it
    // again within 10 seconds.
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan AfterSignal = TimeSpan.FromSeconds(0.2);

    private static readonly TimeSpan FastPause = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan SlowPause = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(2);

    private TimeSpan? slowest;
    private bool lastSignalled = true;
    private bool signalled;
    private bool signalsEmpty;
    private bool retrying;
    private bool slow;

    /// <summary>Three times the slowest answer so far, or the longest time while the game has not answered yet.</summary>
    public TimeSpan EmptyAfter =>
        slowest is not { } time || time * 3 > Limit ? Limit : time * 3 < Shortest ? Shortest : time * 3;

    private TimeSpan Limit => signalsEmpty ? LongestSilence : Longest;

    /// <summary>How long to wait before the next search. Longer once the game has skipped one.</summary>
    public TimeSpan Pause => retrying ? RetryPause : slow || !lastSignalled ? SlowPause : FastPause;

    /// <summary>About how long the next search takes, for the progress bar.</summary>
    public TimeSpan Expected => signalled ? TimeSpan.FromSeconds(1) : EmptyAfter;

    /// <param name="after">The time from asking until the first players came in.</param>
    public void Answered(TimeSpan after)
    {
        if (slowest == null || after > slowest)
            slowest = after;
    }

    /// <param name="count">How many players came in so far.</param>
    /// <param name="sinceSignal">The time since the game said it was finished, or null when it has not.</param>
    public bool IsDone(int count, TimeSpan sinceAsked, TimeSpan sinceGrowth, TimeSpan? sinceSignal)
    {
        if (sinceSignal >= AfterSignal && sinceGrowth >= AfterSignal && Trusts(count))
            return true;
        return count > 0 ? sinceGrowth >= (SearchPlan.MayHaveMore(count) ? FullPage : Settle) : sinceAsked >= EmptyAfter;
    }

    /// <summary>Call when a search has ended.</summary>
    /// <returns>
    /// True when it has to be done again: the game normally says so when nobody is found, but this time it said nothing.
    /// </returns>
    public bool ShouldRetry(int count, bool hasSignal)
    {
        signalled = hasSignal && Trusts(count);
        var skipped = count == 0 && !signalled && signalsEmpty;
        retrying = skipped && !retrying;
        slow |= skipped;
        signalsEmpty |= count == 0 && signalled;
        lastSignalled = signalled;
        return retrying;
    }

    // After a search without a signal, a late one could still belong to that search.
    private bool Trusts(int count) => count > 0 || lastSignalled;
}
