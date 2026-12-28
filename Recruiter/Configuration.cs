using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;
using Recruiter.Core;

namespace Recruiter;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    private const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    // Replace, not append: otherwise loading would add the saved scripts after these defaults.
    // Still called Messages, so scripts saved by version 1 are found.
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<MessageTemplate> Messages { get; set; } = DefaultScripts.Create();

    public bool HideContacted { get; set; }
    public bool ReplyGlow { get; set; } = true;

    /// <summary>Sent right after a Free Company invite.</summary>
    public string InviteMessage { get; set; } =
        "Hi {first}, I just sent your Free Company invite! Click the small notification at the bottom right of your screen, then accept. On controller, press the touchpad/Select until the cursor is on it, then confirm. Missed it? It expires in about 5 minutes, so just reply here and I'll send a new one. Or right-click my character, choose View Company Profile, then Submit Application. Welcome!";

    public Dictionary<string, ContactRecord> Contacts { get; set; } = [];

    public static Configuration Load()
    {
        var config = Plugin.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (config.Version >= CurrentVersion)
            return config;
        DefaultScripts.Upgrade(config.Messages);
        config.Version = CurrentVersion;
        config.Save();
        return config;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
