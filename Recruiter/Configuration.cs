using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Newtonsoft.Json;
using Recruiter.Core;

namespace Recruiter;

[Serializable]
public sealed class AiExample
{
    public string Theirs { get; set; } = string.Empty;
    public string Yours { get; set; } = string.Empty;
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    private const int CurrentVersion = 5;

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

    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<QuickAnswer> Answers { get; set; } = QuickAnswer.Defaults();

    public string FollowUpText { get; set; } =
        "Hi {first}, just checking in once! The Free Company invite is still open if you'd like it. No worries at all if not. Have fun out there!";

    public string WelcomeText { get; set; } =
        "Welcome to the Free Company, {first}! Say hi in chat by typing /fc and then your message. If you need help with anything, just ask. Happy to have you!";

    /// <summary>The API key, encrypted for this Windows user. Empty keeps the AI off.</summary>
    public string AiKey { get; set; } = string.Empty;

    public bool AiEnabled { get; set; }
    public string AiAbout { get; set; } = AiPrompt.StarterFaq;
    public string AiStyle { get; set; } = AiPrompt.DefaultStyle;

    /// <summary>Drafts the user rewrote, so later ones sound more like them.</summary>
    public List<AiExample> AiExamples { get; set; } = [];

    /// <summary>Estimated cost so far in US dollars.</summary>
    public double AiSpent { get; set; }

    public bool ShowMini { get; set; }
    public Scoreboard Scoreboard { get; set; } = new();
    public Dictionary<string, ContactRecord> Contacts { get; set; } = [];

    public static Configuration Load()
    {
        var config = Plugin.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (config.Version < 2)
            DefaultScripts.Upgrade(config.Messages);
        if (config.Version < 3)
            new ContactHistory(config.Contacts, config.Scoreboard).UpgradeRecords(Workflow.Upgrade(config.Messages), config.Messages);
        if (config.Version < 4)
            QuickAnswer.Upgrade(config.Answers);

        // New installs need this too: it gives every script its ID, which must be saved to stay the same.
        var isNew = config.Messages.Exists(m => m.Id.Length == 0);
        Workflow.AddIds(config.Messages);
        if (config.Version < 5)
            new ContactHistory(config.Contacts, config.Scoreboard).UpgradeSent(config.Messages);
        Workflow.Tidy(config.Messages);
        if (config.Version == CurrentVersion && !isNew)
            return config;
        config.Version = CurrentVersion;
        config.Save();
        return config;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
