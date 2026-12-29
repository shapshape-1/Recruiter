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

    private readonly SendQueue queue = new();
    private Tell? pending;
    private readonly List<string> unconfirmed = [];
    private DateTime nextSend;

    public bool IsSending => pending != null || queue.Count > 0;
    public string Status { get; private set; } = string.Empty;

    /// <summary>
    /// Sends a saved message. While others are still going out, one for a single player or a goodbye goes next, and one for a group
    /// goes after them.
    /// </summary>
    /// <returns>False when nothing is sent. <see cref="Status"/> says why.</returns>
    public bool Send(IReadOnlyList<Prospect> players, MessageTemplate script)
    {
        // Build every line first, so a message that is too long stops the batch before anything goes out.
        var lines = new List<Tell>();
        var alreadyWaiting = false;
        foreach (var player in players)
        {
            if (history.IsDoNotContact(player.Key))
                continue;
            if (script.OnlyNew && history.WasContacted(player.Key))
                continue;
            if (queue.Has(player.Key, script.Title) || (pending is { } sent && sent.Player.Key == player.Key && sent.Script == script.Title))
            {
                alreadyWaiting = true;
                continue;
            }

            var toCompany = WelcomePost.Is(script);
            if (toCompany && history.Find(player.Key)?.Status != ContactStatus.Joined)
                continue;
            if (!TryPrepare(player, script.Text, out var command, out var error, toCompany))
            {
                Status = error;
                return false;
            }

            lines.Add(new Tell(player, command, script.Title, script.Id) { ToCompany = toCompany, OnlyNew = script.OnlyNew, First = players.Count == 1 || script.Title == SpecialScripts.Goodbye });
        }

        if (lines.Count == 0)
        {
            Status = alreadyWaiting ? "That message is already waiting to go out."
                : "Nothing was sent. They were already contacted, are marked Do not contact, or have not joined yet.";
            return false;
        }

        if (IsSending)
            Status = lines[0].First ? (lines.Count == 1 ? $"Your message to {lines[0].Player.Name} goes out next." : $"{lines.Count} messages go out next.") : $"{lines.Count} more messages go out after the ones before them.";
        StartIfIdle();
        lines.ForEach(queue.Add);
        return true;
    }

    /// <summary>Sends right away when nothing else is going out. Otherwise the time between messages stays.</summary>
    private void StartIfIdle()
    {
        if (IsSending)
            return;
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

        StartIfIdle();
        queue.Add(new Tell(player, command, title, string.Empty) { First = true });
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

        queue.AddInvite(new Tell(player, command, SpecialScripts.Recruit, string.Empty) { First = true });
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
        if (queue.Count > 0 && (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas]))
        {
            Stop("Stopped: tells cannot be sent during a duty or while changing areas.");
            return;
        }

        if (queue.Next(history) is not { } next)
        {
            Status = unconfirmed.Count == 0 ? "Done." : $"Done, but these may not have arrived: {string.Join(", ", unconfirmed)}.";
            return;
        }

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
