using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class ProspectList
{
    /// <summary>
    /// The players to show: search results that pass the filters, plus everyone the user is talking with.
    /// Those ignore the filters and need no search, so an answer is never hidden.
    /// </summary>
    public static List<Prospect> Build(
        IReadOnlyCollection<Prospect> results, Func<Prospect, bool> passesFilters, ContactHistory history, DateTime utcNow)
    {
        var talking = history.Talking(utcNow).ToHashSet();
        var shown = results.Where(p => talking.Contains(p.Key) || passesFilters(p)).ToList();
        talking.ExceptWith(shown.Select(p => p.Key));
        shown.AddRange(talking.Select(Prospect.FromKey));
        return shown;
    }

    /// <summary>
    /// Puts players who are waiting for an answer at the top and AFK and do-not-contact players at the
    /// bottom, and keeps the order otherwise. Someone who replied stays at the top even when AFK.
    /// </summary>
    public static List<Prospect> Prioritize(IEnumerable<Prospect> sorted, ContactHistory history) =>
        sorted.OrderBy(p => history.IsWaiting(p.Key) ? 0 : p.IsTrial ? 4 : history.IsDoNotContact(p.Key) ? 3 : p.Activity == PlayerActivity.Afk ? 2 : 1).ToList();

    /// <summary>Conversations: whoever waits for an answer first, longest wait on top, then the most recent ones.</summary>
    public static List<Prospect> ByConversation(IEnumerable<Prospect> players, ContactHistory history) =>
        players.OrderBy(p => history.IsWaiting(p.Key) ? 0 : 1)
            .ThenBy(p => history.IsWaiting(p.Key) ? history.Find(p.Key)!.LastReplyUtc!.Value.Ticks : -history.LastActivity(p.Key).Ticks)
            .ThenBy(p => p.Key, StringComparer.Ordinal).ToList();

    /// <summary>The list after a refresh: new details win, and players not found again are kept or dropped.</summary>
    public static List<Prospect> Merge(IEnumerable<Prospect> previous, IReadOnlyDictionary<string, Prospect> found, bool keepMissing) =>
        previous.Where(p => keepMissing && !found.ContainsKey(p.Key)).Concat(found.Values).ToList();
}
