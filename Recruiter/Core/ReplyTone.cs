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
        "im good", "dont want", "dont need", "dont message", "leave me alone", "not looking", "not really", "stop",
    ];

    private static readonly string[] Yes =
    [
        "yes", "yeah", "yea", "yep", "yup", "ya", "sure", "ok", "okay", "please", "interested", "love to", "like to",
        "sounds good", "sounds great", "sounds fun", "invite me", "count me in", "im in", "why not", "down",
    ];

    // Not a yes, but no reason to give up on them either.
    private static readonly string[] Later = ["maybe", "later", "not right now", "not now", "not yet", "not sure", "busy", "no rush"];

    private static readonly string[] QuestionStarts =
        ["what", "whats", "how", "hows", "who", "whos", "where", "wheres", "when", "why", "do you", "do u", "does", "is it", "are you", "can i", "can you", "wut", "wat"];

    // Contain a "no" word but do not mean no.
    private static readonly string[] NotNo = ["no problem", "no worries", "why not", "dont mind", "dont have an fc", "dont have one", "no idea", "no clue", "no rush", "not right now", "no not yet"];

    public static ReplyTone Guess(string reply)
    {
        var words = Words.Normalize(reply);
        var withoutFalseNo = NotNo.Aggregate(words, (text, phrase) => text.Replace($" {phrase} ", " "));
        if (Words.HasAny(withoutFalseNo, No))
            return ReplyTone.No;
        if (reply.Contains('?') || (QuestionStarts.Any(q => words.StartsWith($" {q} ")) && !words.StartsWith(" why not ")))
            return ReplyTone.Question;
        if (Words.HasAny(words, Later))
            return ReplyTone.Unclear;
        return Words.HasAny(words, Yes) ? ReplyTone.Yes : ReplyTone.Unclear;
    }
}
