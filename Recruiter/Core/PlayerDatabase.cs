using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>The columns of the Database tab, in the order they are shown.</summary>
public enum DatabaseColumn
{
    Number,
    Name,
    Reached,
    LastSeen,
    Kind,
    Trial,
    World,
    Job,
    Location,
    Company,
    FirstSaved,
    LastContact,
    LastReply,
    Lines,
}

/// <summary>Everyone a search ever found. Unlike the list on the Players tab, nobody is ever taken out.</summary>
public sealed class PlayerDatabase
{
    private readonly Dictionary<string, Prospect> players = [];

    public PlayerDatabase(IEnumerable<Prospect> saved) => Add(saved);

    public IEnumerable<Prospect> Players => players.Values;

    /// <summary>Adds new players and updates known ones, unless what is saved is more recent.</summary>
    /// <returns>True when there is something to save.</returns>
    public bool Add(IEnumerable<Prospect> found)
    {
        var changed = false;
        foreach (var player in found)
        {
            var known = players.GetValueOrDefault(player.Key);
            if (known != null && known.LastSeenUtc >= player.LastSeenUtc)
                continue;
            var first = known != null && known.FirstSeenUtc != default ? known.FirstSeenUtc
                : player.FirstSeenUtc != default ? player.FirstSeenUtc : player.LastSeenUtc;
            players[player.Key] = player with { FirstSeenUtc = first, Activity = PlayerActivity.Unknown };
            changed = true;
        }

        return changed;
    }

    /// <summary>What was last known about a player, or only their name and world when no search ever returned them.</summary>
    public Prospect Get(string key) => players.GetValueOrDefault(key) ?? Prospect.FromKey(key);

    /// <summary>How many players <see cref="All"/> returns.</summary>
    public int Count(ContactHistory history) => players.Count + history.Keys.Count(k => !players.ContainsKey(k));

    /// <summary>
    /// Everyone who was found or contacted. Who is online comes from the list, because that is only true for a while.
    /// </summary>
    public List<Prospect> All(IEnumerable<Prospect> list, ContactHistory history)
    {
        var activity = new Dictionary<string, PlayerActivity>();
        foreach (var player in list)
            activity[player.Key] = player.Activity;
        return players.Values.Select(p => activity.TryGetValue(p.Key, out var now) ? p with { Activity = now } : p)
            .Concat(history.Keys.Where(k => !players.ContainsKey(k)).Select(Prospect.FromKey)).ToList();
    }

    /// <summary>Looks for the text in what is known about a player and in the conversation with them.</summary>
    public static bool Matches(Prospect player, ContactRecord? record, string text)
    {
        text = text.Trim();
        bool Has(string value) => value.Contains(text, StringComparison.OrdinalIgnoreCase);
        return text.Length == 0 || Has(player.Name) || Has(player.World) || Has(player.Job) || Has(player.Location)
            || Has(player.CompanyTag) || (record != null && (Has(record.LastReply) || record.Chat.Exists(l => Has(l.Text))));
    }

    public static List<Prospect> Sort(
        IEnumerable<Prospect> players, DatabaseColumn column, bool descending, ContactHistory history, Func<Prospect, string> reached)
    {
        var order = StringComparer.OrdinalIgnoreCase;
        IOrderedEnumerable<Prospect> ByText(Func<Prospect, string> text) =>
            descending ? players.OrderByDescending(text, order) : players.OrderBy(text, order);
        IOrderedEnumerable<Prospect> ByNumber(Func<Prospect, long> number) =>
            descending ? players.OrderByDescending(number) : players.OrderBy(number);

        var sorted = column switch
        {
            DatabaseColumn.Reached => ByText(reached),
            DatabaseColumn.LastSeen => ByNumber(p => p.LastSeenUtc.Ticks),
            DatabaseColumn.Kind => ByText(p => p.KindText),
            DatabaseColumn.Trial => ByText(p => p.TrialText),
            DatabaseColumn.World => ByText(p => p.World),
            DatabaseColumn.Job => ByText(p => p.Job),
            DatabaseColumn.Location => ByText(p => p.Location),
            DatabaseColumn.Company => ByText(p => p.CompanyTag),
            DatabaseColumn.FirstSaved => ByNumber(p => p.FirstSeenUtc.Ticks),
            DatabaseColumn.LastContact => ByNumber(p => history.Find(p.Key)?.LastContactUtc.Ticks ?? 0),
            DatabaseColumn.LastReply => ByNumber(p => history.Find(p.Key)?.LastReplyUtc?.Ticks ?? 0),
            DatabaseColumn.Lines => ByNumber(p => history.Find(p.Key)?.Chat.Count ?? 0),
            _ => ByText(p => p.Name),
        };
        return sorted.ThenBy(p => p.Name, order).ThenBy(p => p.World, order).ToList();
    }
}
