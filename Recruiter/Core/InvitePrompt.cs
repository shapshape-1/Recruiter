using System;
using System.Linq;
using System.Text.RegularExpressions;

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

    /// <summary>True when a menu entry is the invite, whatever invisible characters surround it.</summary>
    public static bool IsLabel(string entry, string label) =>
        Letters(label).Length > 0 && Letters(entry).Contains(Letters(label), StringComparison.Ordinal);

    /// <summary>Who the user invited, from the game's own line about it, or null for any other line.</summary>
    public static string? InvitedName(string line)
    {
        var match = Regex.Match(line.Trim(), @"^You invite (\S+ \S+) to your free company\.$", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    // The game wraps lines and adds invisible characters, so only letters and digits are compared.
    private static string Letters(string text) => new(text.Where(char.IsLetterOrDigit).ToArray());
}

public static class NameSearch
{
    /// <summary>A search without a name. It makes the game forget the name, and the kind of name, of the last one.</summary>
    public const string Forget = "/search JA EN FR DE";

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
