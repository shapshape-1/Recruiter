using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class ProspectList
{
    /// <summary>
    /// The players to show: search results that pass the filters, plus everyone the user is talking with.
    /// Those ignore the filters and need no search, so an answer is never hidden. Members who are not in a
    /// conversation are left out: there is nobody left to recruit.
    /// </summary>
    /// <param name="known">Gives the saved details of someone who is not in the results, such as a free trial.</param>
    public static List<Prospect> Build(
        IReadOnlyCollection<Prospect> results, Func<Prospect, bool> passesFilters, ContactHistory history, DateTime utcNow,
        Func<string, Prospect>? known = null)
    {
        var talking = history.Talking(utcNow).ToHashSet();
        var shown = results.Where(p => talking.Contains(p.Key) || (history.Find(p.Key)?.Status != ContactStatus.Joined && passesFilters(p))).ToList();
        talking.ExceptWith(shown.Select(p => p.Key));
        shown.AddRange(talking.Select(known ?? Prospect.FromKey));
        return shown;
    }

    /// <summary>Everyone with this in their name, from the latest search and the contact history, whatever the filters hide.</summary>
    public static List<Prospect> Find(IReadOnlyCollection<Prospect> results, ContactHistory history, string name,
        Func<string, Prospect>? known = null)
    {
        var listed = results.Select(p => p.Key).ToHashSet();
        return results.Concat(history.Keys.Where(k => !listed.Contains(k)).Select(known ?? Prospect.FromKey))
            .Where(p => p.Name.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Keeps the order, but puts players who may be offline below those who are around, free trial players below
    /// everyone who can join, and players who were contacted before at the very bottom.
    /// </summary>
    public static List<Prospect> Prioritize(IEnumerable<Prospect> sorted, ContactHistory history) =>
        sorted.OrderBy(p => history.IsDoNotContact(p.Key) ? 4 : history.WasContacted(p.Key) ? 3 : p.IsTrial ? 2
            : p.Activity == PlayerActivity.Unknown ? 1 : 0).ToList();

    /// <summary>Someone who went quiet and could still join. Only useful for players who are online.</summary>
    public static bool IsFollowUp(Prospect player, ContactHistory history, DateTime utcNow) =>
        player is { IsTrial: false, CompanyTag.Length: 0, Activity: not PlayerActivity.Unknown } && history.IsFollowUpDue(player.Key, utcNow);

    /// <summary>
    /// Conversations: whoever waits for an answer first, longest wait on top, then the most recent ones, then
    /// players to follow up with.
    /// </summary>
    public static List<Prospect> ByConversation(IEnumerable<Prospect> players, ContactHistory history, DateTime utcNow) =>
        players.OrderBy(p => history.IsWaiting(p.Key) ? 0 : history.IsFollowUpDue(p.Key, utcNow) ? 2 : 1)
            .ThenBy(p => history.IsWaiting(p.Key) ? history.Find(p.Key)!.LastReplyUtc!.Value.Ticks : -history.LastActivity(p.Key).Ticks)
            .ThenBy(p => p.Key, StringComparer.Ordinal).ToList();

    /// <summary>
    /// The list after a search: new details win, and nobody is removed. Players not found again keep their place, but
    /// no longer count as online once they were last seen before <paramref name="offlineBefore"/>.
    /// </summary>
    public static List<Prospect> Merge(IEnumerable<Prospect> previous, IReadOnlyDictionary<string, Prospect> found, DateTime offlineBefore) =>
        previous.Where(p => !found.ContainsKey(p.Key))
            .Select(p => p.LastSeenUtc < offlineBefore ? p with { Activity = PlayerActivity.Unknown } : p)
            .Concat(found.Values).ToList();
}
