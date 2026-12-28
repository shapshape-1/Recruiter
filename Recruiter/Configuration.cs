using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;
using Recruiter.Core;

namespace Recruiter;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Replace, not append: otherwise loading would add the saved messages after these defaults.
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public MessageTemplate[] Messages { get; set; } =
    [
        new() { Title = "Message 1", Text = "Hi {first}! Welcome to Eorzea. Our Free Company is happy to help new players. Would you like an invite?" },
        new() { Title = "Message 2", Text = "Hi {first}, welcome back! Our Free Company is looking for members. Would you like to join us?" },
    ];

    public int ActiveMessage { get; set; }
    public bool HideContacted { get; set; }

    /// <summary>Sent right after a Free Company invite.</summary>
    public string InviteMessage { get; set; } =
        "Hi {first}, I just sent your Free Company invite! Click the small notification at the bottom right of your screen, then accept. On controller, press the touchpad/Select until the cursor is on it, then confirm. Missed it? It expires in about 5 minutes, so just reply here and I'll send a new one. Or right-click my character, choose View Company Profile, then Submit Application. Welcome!";

    public Dictionary<string, ContactRecord> Contacts { get; set; } = [];

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
