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

    /// <summary>They are now a member.</summary>
    Joined,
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

    /// <summary>The AI's answer to the last reply, with the user's changes. Empty when there is none.</summary>
    public string Draft { get; set; } = string.Empty;
    public string OriginalDraft { get; set; } = string.Empty;

    /// <summary>What the last reply means according to the AI. Null when only the word lists were used.</summary>
    public ReplyTone? Meaning { get; set; }

    [Newtonsoft.Json.JsonIgnore]
    public ReplyTone Tone => Meaning ?? ReplyToneGuess.Guess(LastReply);

    internal void ClearDraft()
    {
        Draft = OriginalDraft = string.Empty;
        Meaning = null;
    }

    /// <summary>Never message or invite this player.</summary>
    public bool DoNotContact { get; set; }

    /// <summary>The user is done with this conversation. A new reply opens it again.</summary>
    public bool Closed { get; set; }

    /// <summary>Added from another officer's list.</summary>
    public bool Shared { get; set; }

    /// <summary>The script that started the conversation, which gets the credit when they join.</summary>
    public string FirstScript { get; set; } = string.Empty;

    /// <summary>Every script that was tried, confirmed or not.</summary>
    public List<string> SentScripts { get; set; } = [];

    /// <summary>The saved scripts they got, by <see cref="MessageTemplate.Id"/>.</summary>
    public List<string> SentIds { get; set; } = [];

    /// <summary>The furthest workflow step they got. Only used to upgrade data from before version 5.</summary>
    public int Step { get; set; }

    public bool ReplyCounted { get; set; }
    public DateTime? JoinedUtc { get; set; }
}

/// <summary>Who has been contacted before. Keys are "Name@World".</summary>
public sealed class ContactHistory
{
    private readonly Dictionary<string, ContactRecord> records;
    private readonly Scoreboard scoreboard;

    // Players who were never contacted and cannot join. True while blocked, false once the user allowed or contacted
    // them, so they are not blocked again. Kept apart from the records, because those count as contacted.
    private readonly Dictionary<string, bool> unavailable;

    public ContactHistory(Dictionary<string, ContactRecord> records, Scoreboard scoreboard, Dictionary<string, bool>? unavailable = null)
    {
        this.unavailable = unavailable ?? [];
        this.records = records;
        this.scoreboard = scoreboard;

        // Older versions let a new reply ask for an answer that could not be sent.
        foreach (var record in records.Values.Where(r => r.DoNotContact))
            record.Waiting = false;
    }

    public const int MaxChatLines = 200;

    private static readonly TimeSpan FollowUpAfter = TimeSpan.FromHours(24);
    private static readonly TimeSpan FollowUpUntil = TimeSpan.FromDays(14);
    private static readonly TimeSpan TalkingFor = TimeSpan.FromDays(7);
    private static readonly TimeSpan WelcomeUntil = TimeSpan.FromDays(3);

    public int WaitingCount => records.Values.Count(r => r.Waiting);

    public bool WasContacted(string key) => records.ContainsKey(key);

    public ContactRecord? Find(string key) => records.GetValueOrDefault(key);

    public void Record(string key, ContactStatus status, string message, DateTime utcNow, string script = "")
    {
        if (!records.TryGetValue(key, out var record))
            records[key] = record = new ContactRecord();
        LiftBlock(key);
        record.LastContactUtc = utcNow;
        record.Message = message;
        record.Script = script;
        record.ReplyCounted = false;

        // Talking to someone who was invited or joined does not undo that.
        if (record.Status is not (ContactStatus.Invited or ContactStatus.Joined) || status == ContactStatus.Invited)
            record.Status = status;
        if (status == ContactStatus.Invited)
        {
            record.Closed = false;
            record.Waiting = false;
            record.ClearDraft();
        }

        if (script.Length == 0)
            return;
        if (record.FirstScript.Length == 0)
            record.FirstScript = script;
        if (status == ContactStatus.Contacted)
            scoreboard.CountSent(script, utcNow.ToLocalTime().Hour);
    }

    /// <summary>Remembers a script before it is sent, so an unconfirmed one is not suggested again.</summary>
    public void RecordAttempt(string key, string script, string id = "")
    {
        if (!records.TryGetValue(key, out var record))
            return;
        if (id.Length > 0 && !record.SentIds.Contains(id))
            record.SentIds.Add(id);
        if (script.Length > 0 && !record.SentScripts.Contains(script))
            record.SentScripts.Add(script);
    }

    public bool IsDoNotContact(string key) =>
        IsBlockedAutomatically(key) || (records.TryGetValue(key, out var record) && record.DoNotContact);

    public bool IsBlockedAutomatically(string key) => unavailable.GetValueOrDefault(key);

    public int BlockedAutomatically => unavailable.Values.Count(blocked => blocked);

    /// <summary>
    /// Marks everyone who is in a Free Company, from another world or on a free trial as do not contact. Leaves out anyone who was
    /// contacted before, because they may be a member or in a conversation, and anyone the user allowed again.
    /// Whoever can join now, such as someone who left their Free Company, is unmarked.
    /// </summary>
    /// <returns>How many players were marked or unmarked.</returns>
    public int BlockUnavailable(IEnumerable<Prospect> players, string homeWorld)
    {
        // Not logged in, so everyone would seem to be from another world.
        if (homeWorld.Length == 0)
            return 0;
        var count = 0;
        foreach (var player in players)
        {
            var changed = player.CompanyTag.Length > 0 || player.World != homeWorld || player.IsTrial
                ? !records.ContainsKey(player.Key) && unavailable.TryAdd(player.Key, true)
                : IsBlockedAutomatically(player.Key) && unavailable.Remove(player.Key);
            if (changed)
                count++;
        }

        return count;
    }

    private void LiftBlock(string key)
    {
        if (unavailable.ContainsKey(key))
            unavailable[key] = false;
    }

    public void SetDoNotContact(string key, bool value, DateTime utcNow)
    {
        LiftBlock(key);

        // Someone who was only blocked automatically counts as new again.
        if (!value && !records.ContainsKey(key))
            return;
        if (!records.TryGetValue(key, out var record))
            records[key] = record = new ContactRecord { LastContactUtc = utcNow };
        record.DoNotContact = value;
        record.Waiting = false;
    }

    /// <summary>They got a script a day or more ago, never replied, and were not reminded or closed yet.</summary>
    public bool IsFollowUpDue(string key, DateTime utcNow) =>
        records.TryGetValue(key, out var r) && r is { Status: ContactStatus.Contacted, DoNotContact: false, Closed: false, LastReplyUtc: null }
        && r.Script.Length > 0 && !r.SentScripts.Contains(SpecialScripts.FollowUp)
        && utcNow - r.LastContactUtc >= FollowUpAfter && utcNow - r.LastContactUtc <= FollowUpUntil;

    /// <summary>
    /// Everyone who could turn up as a new member. Not only invited players, because invites sent by hand can be missed.
    /// Other officers' contacts count once they were invited here.
    /// </summary>
    public IEnumerable<string> MayJoin => records
        .Where(r => r.Value.Status == ContactStatus.Invited || (r.Value.Status != ContactStatus.Joined && !r.Value.Shared))
        .Select(r => r.Key);

    /// <returns>False when they were already known to have joined.</returns>
    public bool MarkJoined(string key, DateTime utcNow)
    {
        if (!records.TryGetValue(key, out var record) || record.Status == ContactStatus.Joined)
            return false;
        record.Status = ContactStatus.Joined;
        record.Closed = false;
        record.JoinedUtc = utcNow;
        if (record.FirstScript.Length > 0)
            scoreboard.CountJoin(record.FirstScript);
        return true;
    }

    /// <summary>
    /// The user says they are in the Free Company, so there is nothing left to do: no conversation and no welcome.
    /// Works for anyone, also for someone marked do not contact.
    /// </summary>
    public void MarkRecruited(string key, DateTime utcNow)
    {
        if (!records.TryGetValue(key, out var record))
            records[key] = record = new ContactRecord { LastContactUtc = utcNow };
        LiftBlock(key);
        MarkJoined(key, utcNow);
        SkipWelcome(key);
        record.DoNotContact = false;
        record.Waiting = false;
        record.Closed = true;
    }

    /// <summary>Counts as welcomed, so it is not asked again.</summary>
    public void SkipWelcome(string key) => RecordAttempt(key, SpecialScripts.Welcome);

    public bool IsRecruited(string key) => records.TryGetValue(key, out var r) && r.Status == ContactStatus.Joined;

    public IEnumerable<string> Keys => records.Keys;

    /// <summary>New members nobody said hello to yet, the first to join on top.</summary>
    public IEnumerable<string> ToWelcome(DateTime utcNow) =>
        records.Where(r => NeedsWelcome(r.Value, utcNow)).OrderBy(r => r.Value.JoinedUtc).Select(r => r.Key);

    /// <summary>An invite went out or they are a member, so there is nothing left to offer.</summary>
    public bool IsSettled(string key) => records.TryGetValue(key, out var r) && r.Status is (ContactStatus.Invited or ContactStatus.Joined);

    /// <summary>How many players are at each point now. Other officers' contacts do not count.</summary>
    public (int Contacted, int Invited, int Recruited, int DoNotContact) Totals()
    {
        var own = records.Values.Where(r => !r.Shared || r.Status is ContactStatus.Invited or ContactStatus.Joined).ToList();
        int Count(ContactStatus status) => own.Count(r => r.Status == status && !r.DoNotContact);
        return (own.Count, Count(ContactStatus.Invited), Count(ContactStatus.Joined), own.Count(r => r.DoNotContact));
    }

    public bool NeedsWelcome(string key, DateTime utcNow) => records.TryGetValue(key, out var r) && NeedsWelcome(r, utcNow);

    private static bool NeedsWelcome(ContactRecord r, DateTime utcNow) =>
        WelcomePost.IsNeeded(r) && utcNow - r.JoinedUtc <= WelcomeUntil;

    /// <summary>Fills in what version 2 did not save, so old contacts count and scripts are not repeated.</summary>
    public void UpgradeRecords(IReadOnlyDictionary<string, string> renamed, IReadOnlyList<MessageTemplate> scripts)
    {
        foreach (var record in records.Values.Where(r => r.Script.Length > 0 && r.SentScripts.Count == 0))
        {
            record.Script = renamed.GetValueOrDefault(record.Script, record.Script);
            record.Step = scripts.FirstOrDefault(s => s.Title == record.Script)?.Step ?? 0;
            record.FirstScript = record.Script;
            record.SentScripts.Add(record.Script);
            if (record.Status == ContactStatus.Unconfirmed)
                continue;
            var hour = record.LastContactUtc.ToLocalTime().Hour;
            scoreboard.CountSent(record.Script, hour);
            record.ReplyCounted = record.LastReplyUtc != null;
            if (record.ReplyCounted)
                scoreboard.CountReply(record.Script, hour);
        }
    }

    /// <summary>Turns the step numbers of version 4 into the scripts they stood for. Steps must not have moved yet.</summary>
    public void UpgradeSent(IReadOnlyList<MessageTemplate> scripts)
    {
        foreach (var record in records.Values)
        {
            var sent = scripts.Where(s => record.SentScripts.Contains(s.Title)).ToList();
            if (record.Step > 0 && !sent.Exists(s => s.Step >= record.Step) && scripts.FirstOrDefault(s => s.Step == record.Step) is { } reached)
                sent.Add(reached);
            record.SentIds = record.SentIds.Union(sent.Select(s => s.Id)).ToList();
            record.Step = 0;
        }
    }

    /// <summary>Keeps the history and the scoreboard together when a script gets a new name.</summary>
    public void RenameScript(string from, string to)
    {
        scoreboard.Rename(from, to);
        foreach (var record in records.Values)
        {
            if (record.Script == from)
                record.Script = to;
            if (record.FirstScript == from)
                record.FirstScript = to;
            var at = record.SentScripts.IndexOf(from);
            if (at >= 0)
                record.SentScripts[at] = to;
        }
    }

    public IEnumerable<SharedContact> Export() =>
        records.Select(r => new SharedContact(r.Key, r.Value.LastContactUtc, r.Value.DoNotContact));

    /// <summary>Adds players another officer contacted. What is already known here is kept.</summary>
    /// <returns>How many players were new.</returns>
    public int Import(IEnumerable<SharedContact> contacts, DateTime utcNow)
    {
        var added = 0;
        foreach (var contact in contacts)
        {
            if (records.TryGetValue(contact.Player, out var known))
            {
                known.DoNotContact |= contact.DoNotContact;
                continue;
            }

            records[contact.Player] = new ContactRecord
            {
                LastContactUtc = contact.LastContactUtc < utcNow ? contact.LastContactUtc : utcNow,
                DoNotContact = contact.DoNotContact,
                Shared = true,
            };
            added++;
        }

        return added;
    }

    public IEnumerable<KeyValuePair<string, ContactRecord>> Waiting => records.Where(r => r.Value.Waiting);

    public bool IsWaiting(string key) => records.TryGetValue(key, out var record) && record.Waiting;

    /// <summary>
    /// They replied or were invited, and something happened in the last week. The welcome ends it, and a new reply
    /// starts it again. Players who only got a message are not there yet.
    /// </summary>
    public bool IsTalking(string key, DateTime utcNow) => records.TryGetValue(key, out var r) && IsTalking(r, utcNow);

    public IEnumerable<string> Talking(DateTime utcNow) => records.Where(r => IsTalking(r.Value, utcNow)).Select(r => r.Key);

    private static bool IsTalking(ContactRecord r, DateTime utcNow)
    {
        if (r.Waiting)
            return true;

        if (r.DoNotContact || r.Closed || (r.LastReplyUtc == null && r.Status is not (ContactStatus.Invited or ContactStatus.Joined)))
            return false;

        // The welcome ends it. After that, only a new tell from them brings them back.
        if (r.Status == ContactStatus.Joined && !NeedsWelcome(r, utcNow))
            return false;
        return utcNow - LastActivity(r) <= TalkingFor;
    }

    public DateTime LastActivity(string key) => records.TryGetValue(key, out var r) ? LastActivity(r) : DateTime.MinValue;

    private static DateTime LastActivity(ContactRecord r) =>
        new[] { r.LastContactUtc, r.LastReplyUtc ?? DateTime.MinValue, r.JoinedUtc ?? DateTime.MinValue }.Max();

    /// <summary>Puts them back with everyone else until they write again.</summary>
    public void CloseTalk(string key)
    {
        if (!records.TryGetValue(key, out var record))
            return;
        record.Closed = true;
        record.Waiting = false;
    }

    public void RecordReply(string key, string reply, DateTime utcNow)
    {
        var record = records[key];
        AddLine(record, true, reply, utcNow);
        record.ClearDraft();
        record.LastReply = reply.Trim();
        record.LastReplyUtc = utcNow;

        // Kept in the conversation, but someone who must not be messaged never waits for an answer.
        record.Waiting = !record.DoNotContact;
        record.Closed = false;

        // A reply proves that the message arrived.
        var hour = record.LastContactUtc.ToLocalTime().Hour;
        if (record.Status == ContactStatus.Unconfirmed)
        {
            record.Status = ContactStatus.Contacted;
            if (record.Script.Length > 0)
                scoreboard.CountSent(record.Script, hour);
        }

        if (record.Script.Length > 0 && !record.ReplyCounted)
        {
            record.ReplyCounted = true;
            scoreboard.CountReply(record.Script, hour);
        }
    }

    /// <summary>Any tell to them counts as an answer, including one typed by hand.</summary>
    public void RecordSent(string key, string text, DateTime utcNow)
    {
        AddLine(records[key], false, text, utcNow);
        records[key].Waiting = false;
        records[key].ClearDraft();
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
