using System;
using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>Notices tells from players who were contacted before. Other tells are ignored and never stored.</summary>
public sealed class ReplyInbox(Configuration config, ContactHistory history)
{
    /// <summary>Raised with the player's name when a reply arrives.</summary>
    public event Action<string>? ReplyReceived;

    public void OnChatMessage(IHandleableChatMessage message)
    {
        if (message.LogKind is not (XivChatType.TellIncoming or XivChatType.TellOutgoing))
            return;

        var player = message.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        var key = history.Match(player?.PlayerName, player?.World.ValueNullable?.Name.ExtractText(), message.Sender.TextValue);
        if (key == null)
            return;

        if (message.LogKind == XivChatType.TellOutgoing)
        {
            history.RecordSent(key, message.Message.TextValue, DateTime.UtcNow);
        }
        else
        {
            history.RecordReply(key, message.Message.TextValue, DateTime.UtcNow);
            if (history.IsWaiting(key))
                ReplyReceived?.Invoke(key.Split('@')[0]);
        }

        config.Save();
    }
}
