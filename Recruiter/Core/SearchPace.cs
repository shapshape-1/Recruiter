using System;

namespace Recruiter.Core;

/// <summary>
/// How long to wait before a search counts as empty. Most areas have nobody to find, so waiting the longest time for
/// each would take up most of the search.
/// </summary>
public sealed class SearchPace
{
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(2.5);

    private TimeSpan? slowest;

    /// <summary>Three times the slowest answer so far, or the longest time while the game has not answered yet.</summary>
    public TimeSpan EmptyAfter =>
        slowest is not { } time || time * 3 > Longest ? Longest : time * 3 < Shortest ? Shortest : time * 3;

    /// <param name="after">The time from asking until the first players came in.</param>
    public void Answered(TimeSpan after)
    {
        if (slowest == null || after > slowest)
            slowest = after;
    }
}
