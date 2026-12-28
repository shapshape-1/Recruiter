using System;

namespace Recruiter.Core;

[Flags]
public enum ProspectKind
{
    None = 0,
    NewAdventurer = 1,
    Returner = 2,
}

/// <summary>One player found by Player Search.</summary>
public sealed record Prospect(
    string Name,
    string World,
    ProspectKind Kind,
    string Job,
    string Location,
    string CompanyTag,
    bool IsBusy)
{
    /// <summary>Identifies the player in the contact history and in /tell.</summary>
    public string Key => $"{Name}@{World}";

    public string KindText => Kind.HasFlag(ProspectKind.NewAdventurer) ? "New" : "Returner";
}
