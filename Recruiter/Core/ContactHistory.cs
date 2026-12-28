using System;
using System.Collections.Generic;

namespace Recruiter.Core;

public enum ContactStatus
{
    /// <summary>The game showed the outgoing tell, or the user marked the player by hand.</summary>
    Contacted,

    /// <summary>A tell was attempted but the game never showed it going out.</summary>
    Unconfirmed,

    /// <summary>A Free Company invite was sent. Saved as a number, so new values go at the end.</summary>
    Invited,
}

[Serializable]
public sealed class ContactRecord
{
    public DateTime LastContactUtc { get; set; }
    public ContactStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;

    /// <summary>Name of the last script sent. Empty when marked by hand.</summary>
    public string Script { get; set; } = string.Empty;
}

/// <summary>Who has been contacted before. Keys are "Name@World".</summary>
public sealed class ContactHistory(Dictionary<string, ContactRecord> records)
{
    public int Count => records.Count;

    public bool WasContacted(string key) => records.ContainsKey(key);

    public ContactRecord? Find(string key) => records.GetValueOrDefault(key);

    public void Record(string key, ContactStatus status, string message, DateTime utcNow, string script = "") =>
        records[key] = new ContactRecord { LastContactUtc = utcNow, Status = status, Message = message, Script = script };

    public void Forget(string key) => records.Remove(key);
}
