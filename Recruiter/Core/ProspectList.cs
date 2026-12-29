using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class ProspectList
{
    private static readonly TimeSpan KeepReplies = TimeSpan.FromHours(24);

    /// <summary>
    /// The players to show: search results that pass the filters, plus everyone who replied in the last day or needs a welcome.
    /// Replies ignore the filters and need no search, so an answer is never hidden.
    /// </summary>
    public static List<Prospect> Build(
        IReadOnlyCollection<Prospect> results, Func<Prospect, bool> passesFilters, ContactHistory history, DateTime utcNow)
    {
        var replied = history.RepliedSince(utcNow - KeepReplies).Concat(history.NeedingWelcome(utcNow)).ToHashSet();
        var shown = results.Where(p => replied.Contains(p.Key) || passesFilters(p)).ToList();
        replied.ExceptWith(shown.Select(p => p.Key));
        shown.AddRange(replied.Select(Prospect.FromKey));
        return shown;
    }

    /// <summary>
    /// Puts players who are waiting for an answer at the top and AFK and do-not-contact players at the
    /// bottom, and keeps the order otherwise. Someone who replied stays at the top even when AFK.
    /// </summary>
    public static List<Prospect> Prioritize(IEnumerable<Prospect> sorted, ContactHistory history) =>
        sorted.OrderBy(p => history.IsWaiting(p.Key) ? 0 : p.IsTrial ? 4 : history.IsDoNotContact(p.Key) ? 3 : p.Activity == PlayerActivity.Afk ? 2 : 1).ToList();

    /// <summary>The list after a refresh: new details win, and players not found again are kept or dropped.</summary>
    public static List<Prospect> Merge(IEnumerable<Prospect> previous, IReadOnlyDictionary<string, Prospect> found, bool keepMissing) =>
        previous.Where(p => keepMissing && !found.ContainsKey(p.Key)).Concat(found.Values).ToList();
}
