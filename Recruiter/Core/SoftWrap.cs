using System;
using System.Text;

namespace Recruiter.Core;

/// <summary>
/// Word wrap for text boxes, which have none of their own. Lines are broken with "\r\n", where the \r is invisible
/// and marks the break as ours. A line break the user typed is a plain "\n".
/// </summary>
public static class SoftWrap
{
    private const string Break = "\r\n";

    public static string Wrap(string text, float width, Func<char, float> widthOf)
    {
        var result = new StringBuilder(text.Length + 64);
        var line = 0;
        var afterSpace = 0;
        var used = 0f;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n')
            {
                result.Append(text, line, i + 1 - line);
                line = afterSpace = i + 1;
                used = 0;
                continue;
            }

            used += widthOf(c);
            if (c == ' ')
            {
                // Spaces may hang over the edge, so a line never starts with one.
                afterSpace = i + 1;
                continue;
            }

            if (used <= width || i == line)
                continue;

            // A word longer than the line is cut, but never through the middle of a character.
            var at = afterSpace > line ? afterSpace : char.IsLowSurrogate(c) && i - 1 > line ? i - 1 : i;
            result.Append(text, line, at - line).Append(Break);
            line = at;
            used = 0;
            for (var j = at; j <= i; j++)
                used += widthOf(text[j]);
        }

        return result.Append(text, line, text.Length - line).ToString();
    }

    /// <summary>The text without our line breaks, and where the cursor is in it.</summary>
    public static (string Text, int Cursor) Unwrap(string shown, int cursor = 0)
    {
        var text = new StringBuilder(shown.Length);
        var position = 0;
        for (var i = 0; i < shown.Length; i++)
        {
            if (shown[i] != '\r')
            {
                text.Append(shown[i]);
                if (i < cursor)
                    position = text.Length;
                continue;
            }

            if (i + 1 < shown.Length && shown[i + 1] == '\n')
            {
                i++;
                continue;
            }

            // Only half of our break is left: Backspace was pressed at the start of a line. It was meant for the
            // character before the break.
            if (text.Length > 0)
                text.Length -= text.Length > 1 && char.IsLowSurrogate(text[^1]) ? 2 : 1;
            position = Math.Min(position, text.Length);
        }

        return (text.ToString(), position);
    }

    /// <summary>Where a cursor in the plain text belongs in the wrapped text: after a break, never inside one.</summary>
    public static int ToShown(string shown, int cursor)
    {
        var i = 0;
        for (var left = cursor; i < shown.Length; i++)
        {
            if (shown[i] == '\r')
                i++;
            else if (left-- == 0)
                break;
        }

        return Math.Min(i, shown.Length);
    }

    /// <summary>Moves a cursor out of a break, so that the arrow keys pass over it in one press.</summary>
    public static int Snap(string shown, int cursor)
    {
        // Came from the left: go to the start of the next line.
        if (cursor < shown.Length && shown[cursor] == '\r')
            return Math.Min(cursor + Break.Length, shown.Length);

        // Came from the right, or pressed End: go to the end of the last word.
        return cursor >= 2 && cursor < shown.Length && shown[cursor - 1] == '\r' ? cursor - 2 : cursor;
    }
}
