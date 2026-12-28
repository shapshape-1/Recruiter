using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class ProspectList
{
    private static readonly TimeSpan KeepReplies = TimeSpan.FromHours(24);

    /// <summary>
    /// The players to show: search results that pass the filters, plus everyone who replied in the last day.
    /// Replies ignore the filters and need no search, so an answer is never hidden.
    /// </summary>
    public static List<Prospect> Build(
        IReadOnlyCollection<Prospect> results, Func<Prospect, bool> passesFilters, ContactHistory history, DateTime utcNow)
    {
        var replied = history.RepliedSince(utcNow - KeepReplies).ToHashSet();
        var shown = results.Where(p => replied.Contains(p.Key) || passesFilters(p)).ToList();
        replied.ExceptWith(shown.Select(p => p.Key));
        shown.AddRange(replied.Select(Prospect.FromKey));
        return shown;
    }

    /// <summary>Moves players who are waiting for an answer to the top and keeps the order otherwise.</summary>
    public static List<Prospect> WaitingFirst(IEnumerable<Prospect> sorted, ContactHistory history) =>
        sorted.OrderByDescending(p => history.IsWaiting(p.Key)).ToList();
}
