using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class Words
{
    /// <summary>Lower case words with single spaces around each, so phrases can be found as whole words.</summary>
    public static string Normalize(string text)
    {
        var letters = text.Replace("'", string.Empty).Replace("’", string.Empty).ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
        return $" {string.Join(' ', new string(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries))} ";
    }

    public static bool HasAny(string normalized, IEnumerable<string> phrases) =>
        phrases.Any(p => normalized.Contains($" {p} "));
}
