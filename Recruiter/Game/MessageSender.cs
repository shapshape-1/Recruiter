using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Client.System.String;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>Sends the tells the user asked for, one at a time.</summary>
public sealed unsafe class MessageSender(Configuration config, ContactHistory history)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(4);

    private readonly Queue<Tell> queue = new();
    private Tell? pending;
    private readonly List<string> unconfirmed = [];
    private DateTime nextSend;

    private sealed record Tell(Prospect Player, string Command, string Script, string Id, bool ToCompany = false, bool Typed = false);

    public bool IsSending => pending != null || queue.Count > 0;
    public string Status { get; private set; } = string.Empty;

    public void Send(IReadOnlyList<Prospect> players, MessageTemplate script)
    {
        if (IsSending)
            return;

        // Build every line first, so a message that is too long stops the batch before anything goes out.
        var lines = new List<Tell>();
        foreach (var player in players)
        {
            if (history.IsDoNotContact(player.Key))
                continue;
            if (script.OnlyNew && history.WasContacted(player.Key))
                continue;
            var toCompany = WelcomePost.Is(script);
            if (toCompany && history.Find(player.Key)?.Status != ContactStatus.Joined)
                continue;
            if (!TryPrepare(player, script.Text, out var command, out var error, toCompany))
            {
                Status = error;
                return;
            }

            lines.Add(new Tell(player, command, script.Title, script.Id, toCompany));
        }

        foreach (var line in lines)
            queue.Enqueue(line);
        if (lines.Count == 0)
            Status = "Nothing was sent. They were already contacted, are marked Do not contact, or have not joined yet.";
        unconfirmed.Clear();
        nextSend = DateTime.UtcNow;
    }

    /// <summary>
    /// Sends what the user typed to one player. It goes before the rest of a batch, and never waits for the batch
    /// to be started again.
    /// </summary>
    /// <param name="title">What the scoreboard calls it. Empty when the user wrote it.</param>
    /// <returns>False when it cannot be sent. <see cref="Status"/> says why.</returns>
    public bool SendTyped(Prospect player, string text, string title)
    {
        if (history.IsDoNotContact(player.Key))
        {
            Status = $"{player.Name} is marked do not contact.";
            return false;
        }

        if (!TryPrepare(player, text, out var command, out var error))
        {
            Status = error;
            return false;
        }

        if (!IsSending)
        {
            unconfirmed.Clear();
            nextSend = DateTime.UtcNow;
        }

        var waiting = queue.ToList();
        waiting.Insert(waiting.TakeWhile(t => t.Typed).Count(), new Tell(player, command, title, string.Empty, Typed: true));
        queue.Clear();
        waiting.ForEach(queue.Enqueue);
        Status = $"Your message to {player.Name} goes out next.";
        return true;
    }

    /// <summary>Checks that a message can be sent to this player, without sending it.</summary>
    public static bool TryPrepare(Prospect player, string template, out string command, out string error, bool toCompany = false)
    {
        if (!TellBuilder.TryBuild(template, player.Name, player.World, out command, out error, toCompany))
            return false;
        if (Sanitize(command) == command)
            return true;
        error = "The message has characters the game chat does not allow.";
        return false;
    }

    /// <summary>Sends the accept instructions to a player who was just invited, before the rest of a batch.</summary>
    public void SendFollowUp(Prospect player, string command)
    {
        if (!IsSending)
            unconfirmed.Clear();

        // A batch that was paused for the invite may still have an opening message for them.
        var waiting = queue.Where(t => t.Typed || t.Player.Key != player.Key).ToList();
        queue.Clear();
        queue.Enqueue(new Tell(player, command, SpecialScripts.Recruit, string.Empty));
        waiting.ForEach(queue.Enqueue);
        var soon = DateTime.UtcNow.AddSeconds(1);
        if (nextSend < soon)
            nextSend = soon;
    }

    public void Stop(string reason)
    {
        if (!IsSending)
            return;
        queue.Clear();
        SettlePending();
        Status = reason;
    }

    public void Update()
    {
        if (!IsSending || DateTime.UtcNow < nextSend)
            return;

        SettlePending();
        if (queue.Count == 0)
        {
            Status = unconfirmed.Count == 0 ? "Done." : $"Done, but these may not have arrived: {string.Join(", ", unconfirmed)}.";
            return;
        }

        if (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas])
        {
            Stop("Stopped: tells cannot be sent during a duty or while changing areas.");
            return;
        }

        var next = queue.Dequeue();

        // A long batch takes a while, so they may have been marked since it started.
        if (history.IsDoNotContact(next.Player.Key))
            return;

        if (!history.WasContacted(next.Player.Key))
        {
            // Recorded before sending: if anything goes wrong, nobody gets an opening message twice.
            history.Record(next.Player.Key, ContactStatus.Unconfirmed, next.Command, DateTime.UtcNow, next.Script);
        }

        history.RecordAttempt(next.Player.Key, next.Script, next.Id);
        config.Save();

        pending = next;
        nextSend = DateTime.UtcNow + Interval;
        Status = $"{(next.ToCompany ? "Welcoming" : "Messaging")} {next.Player.Name}... ({queue.Count} left)";
        GameChat.Send(next.Command);
    }

    /// <summary>The game echoes a tell it accepted, which confirms the pending one.</summary>
    public void OnChatMessage(IHandleableChatMessage message)
    {
        if (pending is not { } sent)
            return;
        if (sent.ToCompany)
        {
            // Everyone in the Free Company sees it, but only our own line confirms it.
            if (message.LogKind == XivChatType.FreeCompany && message.Sender.TextValue.Contains(Plugin.PlayerState.CharacterName, StringComparison.Ordinal))
                pending = null;
            return;
        }

        if (message.LogKind != XivChatType.TellOutgoing)
            return;
        if (!message.Sender.TextValue.Contains(sent.Player.Name, StringComparison.Ordinal))
            return;

        pending = null;
        history.Record(sent.Player.Key, ContactStatus.Contacted, sent.Command, DateTime.UtcNow, sent.Script);
        config.Save();
    }

    private void SettlePending()
    {
        if (pending is not { } sent)
            return;
        Plugin.Log.Warning("No outgoing message was seen for {Player}", sent.Player.Key);
        unconfirmed.Add(sent.Player.Name);
        pending = null;
    }

    private static string Sanitize(string text)
    {
        var value = Utf8String.FromString(text);
        try
        {
            // The filter the game applies to its own chat box.
            value->SanitizeString((AllowedEntities)0x27F);
            return value->ToString();
        }
        finally
        {
            value->Dtor(true);
        }
    }
}
