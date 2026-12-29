using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Recruiter.Core;

/// <summary>The list of players, as it is kept between sessions.</summary>
public static class SavedPlayers
{
    /// <summary>Players nobody has seen for this long are taken off, so the list cannot grow forever.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(14);

    public static string Write(IEnumerable<Prospect> players) => JsonSerializer.Serialize(players);

    /// <summary>Reads the list back. Nobody counts as online until a search finds them again.</summary>
    /// <exception cref="JsonException">The text is damaged.</exception>
    public static List<Prospect> Read(string json, DateTime utcNow) => DropOld(ReadAll(json), utcNow);

    /// <summary>The same, with everyone who was not seen for a long time.</summary>
    /// <exception cref="JsonException">The text is damaged.</exception>
    public static List<Prospect> ReadAll(string json) =>
        (JsonSerializer.Deserialize<List<Prospect?>>(json) ?? [])
            .Where(p => !string.IsNullOrEmpty(p?.Name) && !string.IsNullOrEmpty(p.World)
                && p.Job != null && p.Location != null && p.CompanyTag != null)
            .Select(p => p! with { Activity = PlayerActivity.Unknown })
            .DistinctBy(p => p.Key).ToList();

    public static List<Prospect> DropOld(IEnumerable<Prospect> players, DateTime utcNow) =>
        players.Where(p => utcNow - p.LastSeenUtc < KeepFor).ToList();
}
