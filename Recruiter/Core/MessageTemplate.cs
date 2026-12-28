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

    /// <summary>For opening messages: players who were already contacted are skipped.</summary>
    public bool OnlyNew { get; set; }
}

public static class DefaultScripts
{
    public const string OldSecondText = "Hi {first}, welcome back! Our Free Company is looking for members. Would you like to join us?";

    public static List<MessageTemplate> Create() =>
    [
        new() { Title = "Initiate", OnlyNew = true, Text = "Hi {first}! Welcome to Eorzea. Our Free Company is happy to help new players. Would you like an invite?" },
        new() { Title = "FC Info", Text = InfoText },
    ];

    private const string InfoText = "Thanks for the reply, {first}! We're a friendly Free Company that welcomes new and returning players, and we're happy to help with dungeons, gear and questions. Would you like to join? Just say yes and I'll send the invite.";

    /// <summary>Turns the two numbered messages of version 1 into scripts, keeping any text the user wrote.</summary>
    public static void Upgrade(List<MessageTemplate> scripts)
    {
        var defaults = Create();
        for (var i = 0; i < defaults.Count && i < scripts.Count; i++)
        {
            scripts[i].Title = defaults[i].Title;
            scripts[i].OnlyNew = defaults[i].OnlyNew;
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

    /// <summary>Builds the full /tell line, or explains why it cannot be sent.</summary>
    public static bool TryBuild(string template, string name, string world, out string command, out string error)
    {
        command = string.Empty;
        error = string.Empty;

        var body = Fill(template, name, world);
        if (body.Length == 0)
        {
            error = "The message is empty.";
            return false;
        }

        var line = $"/tell {name}@{world} {body}";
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
