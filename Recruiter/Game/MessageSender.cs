using System;
using System.Collections.Generic;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>Sends the tells the user asked for, one at a time.</summary>
public sealed unsafe class MessageSender(Configuration config, ContactHistory history)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(4);

    private readonly Queue<(Prospect Player, string Command)> queue = new();
    private (Prospect Player, string Command)? pending;
    private DateTime nextSend;

    public bool IsSending => pending != null || queue.Count > 0;
    public string Status { get; private set; } = string.Empty;

    public void Send(IReadOnlyList<Prospect> players, string template)
    {
        if (IsSending)
            return;

        // Build every line first, so a message that is too long stops the batch before anything goes out.
        var lines = new List<(Prospect, string)>();
        foreach (var player in players)
        {
            if (lines.Count == Selection.Max)
                break;
            if (history.WasContacted(player.Key))
                continue;
            if (!TellBuilder.TryBuild(template, player.Name, player.World, out var command, out var error))
            {
                Status = error;
                return;
            }

            if (Sanitize(command) != command)
            {
                Status = "The message has characters the game chat does not allow.";
                return;
            }

            lines.Add((player, command));
        }

        foreach (var line in lines)
            queue.Enqueue(line);
        nextSend = DateTime.UtcNow;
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
            Status = "Done.";
            return;
        }

        if (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas])
        {
            Stop("Stopped: tells cannot be sent during a duty or while changing areas.");
            return;
        }

        var next = queue.Dequeue();
        // Recorded before sending: if anything goes wrong, nobody gets the message twice.
        history.Record(next.Player.Key, ContactStatus.Unconfirmed, next.Command, DateTime.UtcNow);
        config.Save();
        pending = next;
        nextSend = DateTime.UtcNow + Interval;
        Status = $"Messaging {next.Player.Name}... ({queue.Count} left)";
        SendToChat(next.Command);
    }

    /// <summary>The game echoes a tell it accepted, which confirms the pending one.</summary>
    public void OnChatMessage(IHandleableChatMessage message)
    {
        if (pending is not { } sent || message.LogKind != XivChatType.TellOutgoing)
            return;
        if (!message.Sender.TextValue.Contains(sent.Player.Name, StringComparison.Ordinal))
            return;

        history.Record(sent.Player.Key, ContactStatus.Contacted, sent.Command, DateTime.UtcNow);
        config.Save();
        pending = null;
    }

    private void SettlePending()
    {
        if (pending is { } sent)
            Plugin.Log.Warning("No outgoing tell was seen for {Player}", sent.Player.Key);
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

    private static void SendToChat(string text)
    {
        var value = Utf8String.FromString(text);
        try
        {
            UIModule.Instance()->ProcessChatBoxEntry(value);
        }
        finally
        {
            value->Dtor(true);
        }
    }
}
