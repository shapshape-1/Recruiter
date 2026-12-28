using System;
using System.Linq;
using System.Text;

namespace Recruiter.Core;

[Serializable]
public sealed class MessageTemplate
{
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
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
