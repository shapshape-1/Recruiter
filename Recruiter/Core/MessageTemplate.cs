using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Recruiter.Core;

[Serializable]
public sealed class MessageTemplate
{
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>Stays the same when the script is renamed or moved. Empty for messages that are not saved scripts.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>For opening messages: players who were already contacted are skipped.</summary>
    public bool OnlyNew { get; set; }

    /// <summary>Place in the workflow, starting at 1. Scripts with the same number are versions of one message. 0 keeps the script out of it.</summary>
    public int Step { get; set; }
}

/// <summary>Names of the messages that are not script buttons. The history recognises them by name.</summary>
public static class SpecialScripts
{
    public const string Recruit = "Recruit";
    public const string FollowUp = "Follow-up";
    public const string Welcome = "Welcome";
    public const string AiReply = "AI reply";
    public const string HowToAccept = "How to accept the invite";

    /// <summary>The saved answer that has its own place in the menu.</summary>
    public const string GoodbyeAnswer = "Polite goodbye";

    /// <summary>The name the scoreboard already uses for it.</summary>
    public const string Goodbye = "Answer: " + GoodbyeAnswer;

    public const string HowToAcceptText =
        "Look at the BOTTOM RIGHT of your screen for a small notification, {first}. Click it, then hit accept! On controller, press the touchpad/Select until your cursor is on it, then confirm. It runs out after about 5 minutes, so if it's gone just tell me and I'll send another :)";
}

public static class DefaultScripts
{
    public const string OldSecondText = "Hi {first}, welcome back! Our Free Company is looking for members. Would you like to join us?";

    public static List<MessageTemplate> Create() =>
    [
        new() { Title = "Message 1", OnlyNew = true, Step = 1, Text = "Hi {first}! Welcome to Eorzea. Our Free Company is happy to help new players. Would you like an invite?" },
        new() { Title = "Message 2", OnlyNew = true, Step = 1, Text = LongOpening },
        new() { Title = "More Info", Step = 2, Text = InfoText },
    ];

    private const string LongOpening = "Hi {first}! I saw you're new or just getting back into the game, so I wanted to say welcome. I'm recruiting for our Free Company, which is like a guild. We enjoy helping people with dungeons, gear, quests and any questions, and there's no pressure to play a certain way. It's free to join, and you can leave whenever you like. Would you like to hear more, or should I send you an invite?";

    private const string InfoText = "Thanks for the reply, {first}! We're a friendly Free Company that welcomes new and returning players, and we're happy to help with dungeons, gear and questions. Would you like to join? Just say yes and I'll send the invite.";

    /// <summary>Turns the two numbered messages of version 1 into scripts, keeping any text the user wrote.</summary>
    public static void Upgrade(List<MessageTemplate> scripts)
    {
        string[] titles = ["Initiate", "FC Info"];
        for (var i = 0; i < titles.Length && i < scripts.Count; i++)
        {
            scripts[i].Title = titles[i];
            scripts[i].OnlyNew = i == 0;
        }

        if (scripts.Count > 1 && scripts[1].Text == OldSecondText)
            scripts[1].Text = InfoText;
    }
}

public static class TellBuilder
{
    /// <summary>The game's limit for one chat box entry, in UTF-8 bytes.</summary>
    public const int MaxBytes = 500;

    /// <summary>Fills in {first}, {name} and {world}, and folds line breaks into spaces.</summary>
    public static string Fill(string template, string name, string world)
    {
        var filled = template
            .Replace("{first}", name.Split(' ')[0], StringComparison.OrdinalIgnoreCase)
            .Replace("{name}", name, StringComparison.OrdinalIgnoreCase)
            .Replace("{world}", world, StringComparison.OrdinalIgnoreCase);
        var printable = new string(filled.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        return string.Join(' ', printable.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Builds the full /tell line, or the /fc line for Free Company chat, or explains why it cannot be sent.</summary>
    public static bool TryBuild(string template, string name, string world, out string command, out string error, bool toCompany = false)
    {
        command = string.Empty;
        error = string.Empty;

        var body = Fill(template, name, world);
        if (body.Length == 0)
        {
            error = "The message is empty.";
            return false;
        }

        var line = toCompany ? $"/fc {body}" : $"/tell {name}@{world} {body}";
        var bytes = Encoding.UTF8.GetByteCount(line);
        if (bytes > MaxBytes)
        {
            error = $"The message is {bytes - MaxBytes} bytes too long for {name}.";
            return false;
        }

        command = line;
        return true;
    }
}
