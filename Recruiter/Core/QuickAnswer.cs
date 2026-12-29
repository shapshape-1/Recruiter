using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>A saved answer to a common question or remark.</summary>
[Serializable]
public sealed class QuickAnswer
{
    public const int MaxExamples = 25;

    public string Title { get; set; } = string.Empty;

    /// <summary>Words or phrases, separated by commas.</summary>
    public string Keywords { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    /// <summary>Messages the user chose this answer for, so similar ones get it next time.</summary>
    public List<string> Examples { get; set; } = [];

    /// <summary>For anything no other answer fits.</summary>
    public bool Fallback { get; set; }

    /// <summary>Facts about the Free Company start empty, because only the user knows them.</summary>
    public static List<QuickAnswer> Defaults() =>
    [
        new()
        {
            Title = "What is an FC?",
            Keywords = "what is fc, what is free company, what is that, how does it work, dont know what that is, dont know what fc is, never heard, whats a guild, like a guild",
            Text = "A Free Company is like a guild, {first}! Members share a chat and help each other out, and it can give small bonuses such as extra EXP. It's free to join, and you can leave any time. Would you like an invite?",
        },
        new() { Title = "House", Keywords = "house, housing, estate, mansion, cottage, private room, workshop" },
        new() { Title = "Discord", Keywords = "discord, voice chat, vc, voice" },
        new() { Title = "Rules", Keywords = "rules, requirement, required, mandatory, have to, need to do, expect, how often, inactive" },
        new() { Title = "Members", Keywords = "how many, how big, members, how active, are you active, active players, active people, size, small fc, big fc" },
        new() { Title = "What we do", Keywords = "what do you do, what kind of, raid, raiding, savage, events, content, casual, hardcore, roleplay, rp" },
        new()
        {
            Title = "Cost and leaving",
            Keywords = "cost, pay, fee, is it free, does it cost, can i leave, leave later, quit, commitment, catch",
            Text = "It's completely free to join, {first}, and you can leave whenever you want. No catch! Would you like an invite?",
        },
        new()
        {
            Title = "I'm new",
            Keywords = "im new, so new, still new, just started, new to this, new to game, no idea, no clue, dont know how to play, dont know what im doing, low level, only level, bad at, noob, newbie, beginner, still learning, first mmo",
            Text = "That's totally fine, {first}! Everyone starts somewhere, and we're happy to answer questions and help you along. You don't need to be any level to join. Would you like an invite?",
        },
        new()
        {
            Title = "Solo or shy",
            Keywords = "play solo, solo player, play alone, by myself, shy, anxiety, anxious, dont talk much, not social, introvert, dont talk",
            Text = "No pressure at all, {first}! You can play at your own pace and chat as much or as little as you like. Would you like an invite?",
        },
        new()
        {
            Title = "Maybe later",
            Keywords = "maybe later, not right now, not now, busy, in dungeon, in duty, in cutscene, brb, tomorrow, think about it, let me think, not sure, get back to you, maybe",
            Text = "No rush, {first}! Take your time, and just send me a message whenever you're ready. Have fun!",
        },
        new()
        {
            Title = "Already in an FC",
            Keywords = "already in, already have fc, have fc, already joined, in one already, have one already, my friends fc",
            Text = "Oh nice, glad you found a home, {first}! Have fun out there, and feel free to say hi any time.",
        },
        new()
        {
            Title = "Who are you?",
            Keywords = "who are you, who is this, do i know you, are you bot, is this bot, bot, why me, why are you messaging, how did you find me",
            Text = "Hi {first}! I'm recruiting for my Free Company, and I found you through Player Search because you're new or just came back. No worries if you're not interested!",
        },
        new()
        {
            Title = "How to accept",
            Keywords = "how do i accept, how to accept, how do i join, how to join, where do i click, where is it, dont see it, dont see anything, cant find it, cant see it, where is invite, how do i get in, what do i press, didnt get it, didnt get anything, no notification, nothing popped up, nothing came up, nothing happened",
            Text = "Once I send the invite, look for a small notification at the bottom right of your screen, {first}. Click it, then accept. On controller, press the touchpad/Select until the cursor is on it. If you don't see it, tell me and I'll send another!",
        },
        new()
        {
            Title = SpecialScripts.GoodbyeAnswer,
            Keywords = "no thanks, no thank you, not interested, no",
            Text = "No problem at all, {first}! Have fun out there.",
        },
        new()
        {
            Title = "Anything else",
            Fallback = true,
            Text = "Thanks for getting back to me, {first}! Do you have any questions, or would you like me to send you an invite?",
        },
    ];

    /// <summary>Adds newer built-in answers and keywords to a saved list. Text the user wrote is never changed.</summary>
    public static void Upgrade(List<QuickAnswer> answers)
    {
        foreach (var added in Defaults())
        {
            if (answers.Find(a => a.Title == added.Title) is not { } known)
            {
                answers.Add(added);
                continue;
            }

            var keywords = Split(known.Keywords).Concat(Split(added.Keywords)).Distinct(StringComparer.OrdinalIgnoreCase);
            known.Keywords = string.Join(", ", keywords);
        }
    }

    /// <summary>
    /// The answer that fits a message best, or null. Longer phrases count for more than single words, and
    /// messages the user already matched to an answer count the most.
    /// </summary>
    public static QuickAnswer? Match(string message, IEnumerable<QuickAnswer> answers)
    {
        var words = Words.Read(message);
        return answers.Select(a => (Answer: a, Score: a.Score(words))).Where(m => m.Score > 0)
            .OrderByDescending(m => m.Score).Select(m => m.Answer).FirstOrDefault();
    }

    /// <summary>Remembers that this answer was the right one for a message, and not any of the others.</summary>
    public static void Learn(string message, QuickAnswer chosen, IEnumerable<QuickAnswer> answers)
    {
        foreach (var answer in answers)
            answer.Examples.Remove(message);
        if (chosen.Fallback)
            return;
        chosen.Examples.Add(message);
        if (chosen.Examples.Count > MaxExamples)
            chosen.Examples.RemoveAt(0);
    }

    private double Score(string[] message)
    {
        var phrases = Split(Keywords).Select(Words.Read).Where(p => Words.Contains(message, p)).Sum(p => p.Length * p.Length);
        var closest = Examples.Select(e => Words.Similarity(message, Words.Read(e))).DefaultIfEmpty().Max();
        return phrases + (closest >= 0.6 ? 30 * closest : 0);
    }

    private static string[] Split(string keywords) =>
        keywords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
