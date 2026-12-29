using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>A saved answer to a common question, found by its keywords.</summary>
[Serializable]
public sealed class QuickAnswer
{
    public string Title { get; set; } = string.Empty;

    /// <summary>Words or phrases, separated by commas.</summary>
    public string Keywords { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    /// <summary>Most answers start empty, because only the user knows the facts about their Free Company.</summary>
    public static List<QuickAnswer> Defaults() =>
    [
        new()
        {
            Title = "What is an FC?",
            Keywords = "what is an fc, whats an fc, whats fc, what is fc, what is a fc, whats a fc, what is a free company, whats a free company, what is that, whats that, how does it work",
            Text = "A Free Company is like a guild, {first}! Members share a chat and help each other out, and it can give small bonuses such as extra EXP. It's free to join, and you can leave any time. Would you like an invite?",
        },
        new() { Title = "House", Keywords = "house, housing, estate, mansion, cottage" },
        new() { Title = "Discord", Keywords = "discord, voice chat, vc" },
        new() { Title = "Rules", Keywords = "rule, rules, requirement, requirements, required, mandatory, have to" },
        new() { Title = "Members", Keywords = "how many, how big, members, active, size" },
        new() { Title = "What we do", Keywords = "what do you do, what do you guys do, what do yall do, what kind, raid, raids, raiding, event, events, content" },
    ];

    /// <summary>The answer whose keywords fit a message best, or null.</summary>
    public static QuickAnswer? Match(string message, IEnumerable<QuickAnswer> answers)
    {
        var words = Words.Normalize(message);
        return answers
            .Select(a => (Answer: a, Hits: a.Keywords.Split(',').Select(k => Words.Normalize(k)).Count(k => k.Trim().Length > 0 && words.Contains(k))))
            .Where(m => m.Hits > 0)
            .OrderByDescending(m => m.Hits)
            .Select(m => m.Answer)
            .FirstOrDefault();
    }
}
