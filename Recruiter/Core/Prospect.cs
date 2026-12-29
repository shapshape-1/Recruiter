using System;

namespace Recruiter.Core;

[Flags]
public enum ProspectKind
{
    None = 0,
    NewAdventurer = 1,
    Returner = 2,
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

    /// <summary>Identifies the player in the contact history and in /tell.</summary>
    public string Key => $"{Name}@{World}";

    public string KindText => Kind switch
    {
        ProspectKind.None => string.Empty,
        ProspectKind.Returner => IsTrial ? "Returner (free trial)" : "Returner",
        _ => IsTrial ? "New (free trial)" : "New",
    };

    public string ActivityText => Activity switch
    {
        PlayerActivity.Online => "Online",
        PlayerActivity.Busy => "Busy",
        PlayerActivity.Afk => "AFK",
        _ => string.Empty,
    };

    /// <summary>A player known only from the contact history, not from the current search.</summary>
    public static Prospect FromKey(string key)
    {
        var parts = key.Split('@', 2);
        return new Prospect(parts[0], parts.Length > 1 ? parts[1] : string.Empty, ProspectKind.None,
            string.Empty, string.Empty, string.Empty, PlayerActivity.Unknown);
    }
}
