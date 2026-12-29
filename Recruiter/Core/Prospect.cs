using System;
using System.Text.Json.Serialization;

namespace Recruiter.Core;

[Flags]
public enum ProspectKind
{
    None = 0,
    NewAdventurer = 1,
    Returner = 2,
    Both = NewAdventurer | Returner,
}

public enum PlayerActivity
{
    /// <summary>Not in the current search, so they may be offline.</summary>
    Unknown,
    Online,
    Busy,
    Afk,
}

/// <summary>One player found by Player Search.</summary>
public sealed record Prospect(
    string Name,
    string World,
    ProspectKind Kind,
    string Job,
    string Location,
    string CompanyTag,
    PlayerActivity Activity)
{
    /// <summary>On a free trial, so they cannot join a Free Company.</summary>
    public bool IsTrial { get; init; }

    /// <summary>Speaks the language this game client uses.</summary>
    public bool SharesLanguage { get; init; }

    /// <summary>When a search last returned them. The default for players known only from the contact history.</summary>
    public DateTime LastSeenUtc { get; init; }

    /// <summary>When a search first returned them. Only kept in the <see cref="PlayerDatabase"/>.</summary>
    public DateTime FirstSeenUtc { get; init; }

    /// <summary>Identifies the player in the contact history and in /tell.</summary>
    [JsonIgnore]
    public string Key => $"{Name}@{World}";

    [JsonIgnore]
    public string KindText => Kind switch
    {
        ProspectKind.None => string.Empty,
        ProspectKind.Returner => IsTrial ? "Returner (free trial)" : "Returner",
        _ => IsTrial ? "New (free trial)" : "New",
    };

    /// <summary>What the game said about a free trial. A question mark for players no search ever returned.</summary>
    [JsonIgnore]
    public string TrialText => IsTrial ? "Yes" : Kind == ProspectKind.None ? "?" : "No";

    [JsonIgnore]
    public string ActivityText => Activity switch
    {
        PlayerActivity.Online => "Online",
        PlayerActivity.Busy => "Busy",
        PlayerActivity.Afk => "AFK",
        _ => string.Empty,
    };

    /// <summary>The status to show, which says how long ago someone was seen when they may be offline.</summary>
    public string StatusText(DateTime utcNow)
    {
        if (Activity != PlayerActivity.Unknown || LastSeenUtc == default)
            return ActivityText;
        var ago = utcNow - LastSeenUtc;
        return ago.TotalHours < 1 ? $"Seen {Math.Max(1, (int)ago.TotalMinutes)}m ago"
            : ago.TotalDays < 1 ? $"Seen {(int)ago.TotalHours}h ago"
            : $"Seen {(int)ago.TotalDays}d ago";
    }

    /// <summary>A player known only from the contact history, not from the current search.</summary>
    public static Prospect FromKey(string key)
    {
        var parts = key.Split('@', 2);
        return new Prospect(parts[0], parts.Length > 1 ? parts[1] : string.Empty, ProspectKind.None,
            string.Empty, string.Empty, string.Empty, PlayerActivity.Unknown);
    }
}
