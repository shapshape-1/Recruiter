using System;
using System.Collections.Generic;
using System.Linq;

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
public sealed class ChatLine
{
    public DateTime Utc { get; set; }
    public bool FromThem { get; set; }
    public string Text { get; set; } = string.Empty;
}

[Serializable]
public sealed class ContactRecord
{
    public DateTime LastContactUtc { get; set; }
    public ContactStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;

    /// <summary>Name of the last script sent. Empty when marked by hand.</summary>
    public string Script { get; set; } = string.Empty;

    public string LastReply { get; set; } = string.Empty;
    public DateTime? LastReplyUtc { get; set; }

    /// <summary>The latest tells in both directions, oldest first.</summary>
    public List<ChatLine> Chat { get; set; } = [];

    /// <summary>They replied and have not been answered yet.</summary>
    public bool Waiting { get; set; }
}

/// <summary>Who has been contacted before. Keys are "Name@World".</summary>
public sealed class ContactHistory(Dictionary<string, ContactRecord> records)
{
    public const int MaxChatLines = 30;

    public int WaitingCount => records.Values.Count(r => r.Waiting);

    public bool WasContacted(string key) => records.ContainsKey(key);

    public ContactRecord? Find(string key) => records.GetValueOrDefault(key);

    public void Record(string key, ContactStatus status, string message, DateTime utcNow, string script = "")
    {
        if (!records.TryGetValue(key, out var record))
            records[key] = record = new ContactRecord();
        record.LastContactUtc = utcNow;
        record.Status = status;
        record.Message = message;
        record.Script = script;
    }

    public bool IsWaiting(string key) => records.TryGetValue(key, out var record) && record.Waiting;

    public IEnumerable<string> RepliedSince(DateTime utc) =>
        records.Where(r => r.Value.Waiting || r.Value.LastReplyUtc >= utc).Select(r => r.Key);

    public void RecordReply(string key, string reply, DateTime utcNow)
    {
        var record = records[key];
        AddLine(record, true, reply, utcNow);
        record.LastReply = reply.Trim();
        record.LastReplyUtc = utcNow;
        record.Waiting = true;

        // A reply proves that the message arrived.
        if (record.Status == ContactStatus.Unconfirmed)
            record.Status = ContactStatus.Contacted;
    }

    /// <summary>Any tell to them counts as an answer, including one typed by hand.</summary>
    public void RecordSent(string key, string text, DateTime utcNow)
    {
        AddLine(records[key], false, text, utcNow);
        records[key].Waiting = false;
    }

    private static void AddLine(ContactRecord record, bool fromThem, string text, DateTime utcNow)
    {
        record.Chat.Add(new ChatLine { Utc = utcNow, FromThem = fromThem, Text = text.Trim() });
        if (record.Chat.Count > MaxChatLines)
            record.Chat.RemoveRange(0, record.Chat.Count - MaxChatLines);
    }

    /// <returns>False when there was nothing to answer.</returns>
    public bool MarkAnswered(string key)
    {
        if (!IsWaiting(key))
            return false;
        records[key].Waiting = false;
        return true;
    }

    /// <summary>
    /// Finds who a tell is from. Falls back to the visible sender text when the game gives no name and world,
    /// and then only accepts a single possible player.
    /// </summary>
    public string? Match(string? name, string? world, string senderText)
    {
        if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(world))
        {
            var key = $"{name}@{world}";
            return records.ContainsKey(key) ? key : null;
        }

        var matches = records.Keys.Where(k => senderText.Contains(k.Split('@')[0], StringComparison.Ordinal)).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    public void Forget(string key) => records.Remove(key);
}
