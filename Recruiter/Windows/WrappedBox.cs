using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Recruiter.Core;

namespace Recruiter.Windows;

/// <summary>A text box with word wrap. The text it gives back never contains the line breaks it adds.</summary>
public static class WrappedBox
{
    private static readonly Dictionary<uint, (string Text, float Width, string Shown)> Cache = [];

    // Only one box can be typed in at a time. This is the one, or 0, and what it showed last.
    private static uint owner;
    private static uint drawing;
    private static string shown = string.Empty;
    private static float shownWidth;
    private static float width;
    private static int limit;

    /// <param name="maxBytes">Longest text in UTF-8 bytes, without the added line breaks.</param>
    /// <param name="enterEnds">Enter leaves the box instead of starting a new line. See <see cref="EnterPressed"/>.</param>
    public static bool Draw(string label, ref string text, int maxBytes, Vector2 size, bool enterEnds = false)
    {
        var style = ImGui.GetStyle();
        var available = size.X > 0 ? size.X : ImGui.GetContentRegionAvail().X + size.X;

        // A little spare room, because letters next to each other can be wider than they are alone.
        var lineWidth = MathF.Max(50, (available - (style.FramePadding.X * 2) - style.ScrollbarSize) * 0.98f);

        var id = ImGui.GetID(label);
        if (!Cache.TryGetValue(id, out var cached) || cached.Text != text || cached.Width != lineWidth)
        {
            if (Cache.Count > 200)
                Cache.Clear();
            Cache[id] = cached = (text, lineWidth, SoftWrap.Wrap(text.Replace("\r", string.Empty), lineWidth, WidthOf));
        }

        var buffer = cached.Shown;
        (drawing, width, limit) = (id, lineWidth, maxBytes);

        // Undo is off: it remembers positions, and those move when lines are wrapped again.
        var flags = ImGuiInputTextFlags.CallbackAlways | ImGuiInputTextFlags.NoUndoRedo;
        if (enterEnds)
            flags |= ImGuiInputTextFlags.CtrlEnterForNewLine;
        var changed = ImGui.InputTextMultiline(label, ref buffer, (maxBytes * 2) + 256, size, flags, OnEdit);
        if (owner == id && !ImGui.IsItemActive())
            owner = 0;
        if (!changed)
            return false;

        var plain = SoftWrap.Unwrap(buffer).Text;
        if (plain == text)
            return false;
        text = plain;
        return true;
    }

    /// <summary>True once when Enter ended the box that was just drawn.</summary>
    public static bool EnterPressed() =>
        ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));

    private static float WidthOf(char c)
    {
        var font = ImGui.GetFont();
        return font.GetCharAdvance(c) * (ImGui.GetFontSize() / font.FontSize);
    }

    private static int OnEdit(scoped ref ImGuiInputTextCallbackData data)
    {
        var now = Encoding.UTF8.GetString(data.BufTextSpan);
        var cursor = Encoding.UTF8.GetCharCount(data.BufTextSpan[..Math.Clamp(data.CursorPos, 0, data.BufTextLen)]);

        // Just clicked into: whatever another box showed has nothing to do with this one.
        if (owner != drawing)
            (owner, shown, shownWidth) = (drawing, now, 0);
        if (now != shown || width != shownWidth)
            return Rewrap(ref data, now, cursor);

        var snapped = SoftWrap.Snap(now, cursor);
        if (snapped == cursor)
            return 0;
        var target = ByteOffset(now, snapped);
        if (data.SelectionStart == data.SelectionEnd)
            data.SelectionStart = data.SelectionEnd = target;
        else if (data.SelectionEnd == data.CursorPos)
            data.SelectionEnd = target;
        else if (data.SelectionStart == data.CursorPos)
            data.SelectionStart = target;
        data.CursorPos = target;
        return 0;
    }

    private static int Rewrap(scoped ref ImGuiInputTextCallbackData data, string now, int cursor)
    {
        var (plain, position) = SoftWrap.Unwrap(now, cursor);
        var bytes = Encoding.UTF8.GetByteCount(plain);

        // Full: put back what was there, unless this made it shorter.
        var before = SoftWrap.Unwrap(shown).Text;
        if (now != shown && bytes > limit && Encoding.UTF8.GetByteCount(before) <= limit)
        {
            position = Math.Min(position, before.Length);
            plain = before;
        }

        var wrapped = SoftWrap.Wrap(plain, width, WidthOf);
        (shown, shownWidth) = (wrapped, width);
        if (wrapped == now)
            return 0;
        data.DeleteChars(0, data.BufTextLen);
        data.InsertChars(0, wrapped);
        data.CursorPos = data.SelectionStart = data.SelectionEnd = ByteOffset(wrapped, SoftWrap.ToShown(wrapped, position));
        return 0;
    }

    private static int ByteOffset(string text, int chars) => Encoding.UTF8.GetByteCount(text.AsSpan(0, chars));
}
