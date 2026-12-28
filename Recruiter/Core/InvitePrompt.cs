using System;
using System.Linq;

namespace Recruiter.Core;

public static class InvitePrompt
{
    /// <summary>
    /// True when a Yes/No prompt is the Free Company invite for this player.
    /// </summary>
    /// <param name="prompt">The text on screen.</param>
    /// <param name="template">The game's own invite question, without the name.</param>
    /// <param name="name">The player being invited.</param>
    public static bool Matches(string prompt, string template, string name)
    {
        var expected = Letters(template);
        var at = prompt.IndexOf(name, StringComparison.Ordinal);
        return expected.Length > 0 && at >= 0 && Letters(prompt.Remove(at, name.Length)) == expected;
    }

    // The game wraps lines and adds invisible characters, so only letters and digits are compared.
    private static string Letters(string text) => new(text.Where(char.IsLetterOrDigit).ToArray());
}

public static class NameSearch
{
    /// <summary>
    /// The /search line that finds a player. The game takes one name part, so this uses the longer, rarer one.
    /// </summary>
    public static string Command(string name)
    {
        var parts = name.Split(' ', 2);
        return parts.Length < 2 || parts[0].Length > parts[1].Length
            ? $"/search forename \"{parts[0]}\" JA EN FR DE"
            : $"/search surname \"{parts[1]}\" JA EN FR DE";
    }
}
