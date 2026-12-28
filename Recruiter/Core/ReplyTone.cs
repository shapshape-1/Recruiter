using System;
using System.Linq;

namespace Recruiter.Core;

public enum ReplyTone
{
    Unclear,
    Yes,
    No,
    Question,
}

/// <summary>
/// A rough guess from common English words, shown as a hint only. Nothing is ever sent because of it.
/// </summary>
public static class ReplyToneGuess
{
    private static readonly string[] No =
    [
        "no", "nope", "nah", "not interested", "no thanks", "no thank", "already in", "already have", "have an fc",
        "im good", "not right now", "not now", "maybe later", "dont", "not looking", "not really", "stop",
    ];

    private static readonly string[] Yes =
    [
        "yes", "yeah", "yea", "yep", "yup", "ya", "sure", "ok", "okay", "please", "interested", "love to", "like to",
        "sounds good", "sounds great", "sounds fun", "invite me", "count me in", "im in", "why not", "down",
    ];

    // Contain a "no" word but do not mean no.
    private static readonly string[] NotNo = ["no problem", "no worries", "why not", "dont mind", "dont have an fc", "dont have one"];

    public static ReplyTone Guess(string reply)
    {
        var letters = reply.Replace("'", string.Empty).Replace("’", string.Empty).ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
        var words = $" {string.Join(' ', new string(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries))} ";

        var withoutFalseNo = NotNo.Aggregate(words, (text, phrase) => text.Replace($" {phrase} ", " "));
        if (HasAny(withoutFalseNo, No))
            return ReplyTone.No;
        if (reply.Contains('?'))
            return ReplyTone.Question;
        return HasAny(words, Yes) ? ReplyTone.Yes : ReplyTone.Unclear;
    }

    private static bool HasAny(string words, string[] phrases) => phrases.Any(p => words.Contains($" {p} "));
}
