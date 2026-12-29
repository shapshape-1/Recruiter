using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>Reads chat text loosely: capitals, punctuation, common short forms and small typos do not matter.</summary>
public static class Words
{
    private static readonly Dictionary<string, string> ShortForms = new()
    {
        ["u"] = "you", ["ya"] = "you", ["yall"] = "you", ["ur"] = "your", ["r"] = "are", ["youre"] = "you are",
        ["wat"] = "what", ["wut"] = "what", ["whats"] = "what is", ["hows"] = "how is", ["wheres"] = "where is",
        ["whos"] = "who is", ["pls"] = "please", ["plz"] = "please", ["thx"] = "thanks", ["ty"] = "thanks",
        ["idk"] = "i dont know", ["dunno"] = "dont know", ["rn"] = "right now", ["tmrw"] = "tomorrow", ["bc"] = "because",
        ["wanna"] = "want to", ["gonna"] = "going to", ["gotta"] = "have to", ["disc"] = "discord", ["guys"] = "", ["a"] = "", ["an"] = "", ["the"] = "",
    };

    // Too common to say what a message is about.
    private static readonly HashSet<string> Common =
    [
        "i", "im", "you", "your", "it", "is", "are", "am", "was", "to", "of", "in", "on", "for", "and", "or", "do", "does", "have",
        "has", "with", "me", "my", "we", "be", "so", "that", "this", "there", "any", "if", "at", "can", "would", "will", "what",
        "how", "just", "like", "fc", "free", "company", "hi", "hey", "hello", "lol", "haha", "oh", "um",
    ];

    /// <summary>Lower case words with single spaces around each, so phrases can be found as whole words.</summary>
    public static string Normalize(string text)
    {
        var letters = text.Replace("'", string.Empty).Replace("’", string.Empty).ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
        return $" {string.Join(' ', new string(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries))} ";
    }

    public static bool HasAny(string normalized, IEnumerable<string> phrases) =>
        phrases.Any(p => normalized.Contains($" {p} "));

    /// <summary>The words of a message with short forms written out.</summary>
    public static string[] Read(string text)
    {
        var words = Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => ShortForms.GetValueOrDefault(w, w));
        return string.Join(' ', words).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>True when the phrase stands somewhere in the message.</summary>
    public static bool Contains(string[] message, string[] phrase)
    {
        if (phrase.Length == 0)
            return false;
        for (var i = 0; i + phrase.Length <= message.Length; i++)
        {
            if (phrase.Select((w, j) => Same(message[i + j], w)).All(same => same))
                return true;
        }

        return false;
    }

    /// <summary>How much two messages are about the same thing, from 0 to 1.</summary>
    public static double Similarity(string[] a, string[] b)
    {
        var left = Topic(a);
        var right = Topic(b);
        if (left.Length == 0 || right.Length == 0)
            return a.Length > 0 && a.SequenceEqual(b) ? 1 : 0;
        return 2.0 * left.Count(w => right.Any(r => Same(w, r))) / (left.Length + right.Length);
    }

    private static string[] Topic(string[] words) => words.Where(w => !Common.Contains(w)).Distinct().ToArray();

    /// <summary>The same word, its plural, or one typo away when it is long enough to be sure.</summary>
    private static bool Same(string a, string b)
    {
        if (a == b)
            return true;
        if (a.Length >= 4 && b.Length >= 4 && (a == b + "s" || b == a + "s"))
            return true;
        return Math.Min(a.Length, b.Length) >= 5 && OneTypoApart(a, b);
    }

    private static bool OneTypoApart(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1)
            return false;
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start])
            start++;
        if (a.Length != b.Length)
            return a.Length > b.Length ? a[(start + 1)..] == b[start..] : a[start..] == b[(start + 1)..];

        // One wrong letter, or two swapped ones.
        return a[(start + 1)..] == b[(start + 1)..]
               || (start + 1 < a.Length && a[start] == b[start + 1] && a[start + 1] == b[start] && a[(start + 2)..] == b[(start + 2)..]);
    }
}
