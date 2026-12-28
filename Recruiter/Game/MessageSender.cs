using System;
using System.Collections.Generic;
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
    private DateTime nextSend;

    /// <param name="IsFollowUp">Sent with an invite: the player's history already says so and must not change.</param>
    private sealed record Tell(Prospect Player, string Command, bool IsFollowUp);

    public bool IsSending => pending != null || queue.Count > 0;
    public string Status { get; private set; } = string.Empty;

    public void Send(IReadOnlyList<Prospect> players, string template)
    {
        if (IsSending)
            return;

        // Build every line first, so a message that is too long stops the batch before anything goes out.
        var lines = new List<Tell>();
        foreach (var player in players)
        {
            if (lines.Count == Selection.Max)
                break;
            if (history.WasContacted(player.Key))
                continue;
            if (!TryPrepare(player, template, out var command, out var error))
            {
                Status = error;
                return;
            }

            lines.Add(new Tell(player, command, false));
        }

        foreach (var line in lines)
            queue.Enqueue(line);
        nextSend = DateTime.UtcNow;
    }

    /// <summary>Checks that a message can be sent to this player, without sending it.</summary>
    public static bool TryPrepare(Prospect player, string template, out string command, out string error)
    {
        if (!TellBuilder.TryBuild(template, player.Name, player.World, out command, out error))
            return false;
        if (Sanitize(command) == command)
            return true;
        error = "The message has characters the game chat does not allow.";
        return false;
    }

    /// <summary>Sends the accept instructions to a player who was just invited.</summary>
    public void SendFollowUp(Prospect player, string command)
    {
        queue.Enqueue(new Tell(player, command, true));
        nextSend = DateTime.UtcNow.AddSeconds(1);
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

        var missed = SettlePending();
        if (queue.Count == 0)
        {
            Status = missed ? "Done, but the last message was not confirmed by the game." : "Done.";
            return;
        }

        if (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas])
        {
            Stop("Stopped: tells cannot be sent during a duty or while changing areas.");
            return;
        }

        var next = queue.Dequeue();
        if (!next.IsFollowUp)
        {
            // Recorded before sending: if anything goes wrong, nobody gets the message twice.
            history.Record(next.Player.Key, ContactStatus.Unconfirmed, next.Command, DateTime.UtcNow);
            config.Save();
        }

        pending = next;
        nextSend = DateTime.UtcNow + Interval;
        Status = $"Messaging {next.Player.Name}... ({queue.Count} left)";
        GameChat.Send(next.Command);
    }

    /// <summary>The game echoes a tell it accepted, which confirms the pending one.</summary>
    public void OnChatMessage(IHandleableChatMessage message)
    {
        if (pending is not { } sent || message.LogKind != XivChatType.TellOutgoing)
            return;
        if (!message.Sender.TextValue.Contains(sent.Player.Name, StringComparison.Ordinal))
            return;

        pending = null;
        if (sent.IsFollowUp)
            return;
        history.Record(sent.Player.Key, ContactStatus.Contacted, sent.Command, DateTime.UtcNow);
        config.Save();
    }

    /// <returns>True when the last message was never confirmed.</returns>
    private bool SettlePending()
    {
        if (pending is not { } sent)
            return false;
        Plugin.Log.Warning("No outgoing tell was seen for {Player}", sent.Player.Key);
        pending = null;
        return true;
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
