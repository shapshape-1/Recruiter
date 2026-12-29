using System;
using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>
/// Notices when an invited player becomes a member: from the game's own message, or from the member list, which
/// the game only fills once the Free Company window has been opened.
/// </summary>
public sealed unsafe class JoinTracker(Configuration config, ContactHistory history)
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private DateTime nextCheck;

    /// <summary>Raised with the player's name.</summary>
    public event Action<string>? Joined;

    public void OnChatMessage(IHandleableChatMessage message)
    {
        if (message.LogKind is not (XivChatType.FreeCompanyAnnouncement or XivChatType.SystemMessage))
            return;
        var text = message.Message.TextValue;
        var key = history.Invited.FirstOrDefault(k => JoinMessage.Matches(text, k.Split('@')[0]));
        if (key != null)
            MarkJoined(key);
    }

    public void Update()
    {
        if (DateTime.UtcNow < nextCheck || !Plugin.PlayerState.IsLoaded)
            return;
        nextCheck = DateTime.UtcNow + Interval;

        var invited = history.Invited.ToHashSet();
        var members = InfoProxyFreeCompanyMember.Instance();
        if (invited.Count == 0 || members == null || members->CharData == null)
            return;

        // Everyone in a Free Company shares its home world, so the name is enough.
        var world = Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText();
        foreach (ref readonly var member in members->CharDataSpan)
        {
            var key = $"{member.NameString.Trim()}@{world}";
            if (invited.Contains(key))
                MarkJoined(key);
        }
    }

    public void MarkJoined(string key)
    {
        if (!history.MarkJoined(key, DateTime.UtcNow))
            return;
        config.Save();
        Joined?.Invoke(key.Split('@')[0]);
    }
}
