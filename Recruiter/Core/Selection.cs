using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>List selection with click, Ctrl+click and Shift+click, limited to <see cref="Max"/> players.</summary>
public sealed class Selection
{
    public const int Max = 10;

    private readonly HashSet<string> selected = [];
    private string? anchor;

    public int Count => selected.Count;

    public bool Contains(string key) => selected.Contains(key);

    public void Clear()
    {
        selected.Clear();
        anchor = null;
    }

    /// <param name="visible">Keys in the order they are shown.</param>
    /// <param name="key">The clicked row.</param>
    /// <param name="canSelect">Rows this rejects are never selected, and a range skips over them.</param>
    /// <returns>False when the limit kept a row from being selected.</returns>
    public bool Click(IReadOnlyList<string> visible, string key, bool shift, bool ctrl, Func<string, bool> canSelect)
    {
        var clicked = IndexOf(visible, key);
        if (clicked < 0)
            return true;

        var start = shift && anchor != null ? IndexOf(visible, anchor) : -1;
        if (start >= 0)
        {
            if (!ctrl)
                selected.Clear();

            // Walk from the anchor towards the click, so the limit keeps the rows nearest the anchor.
            var step = clicked >= start ? 1 : -1;
            for (var i = start; ; i += step)
            {
                if (canSelect(visible[i]) && !TryAdd(visible[i]))
                    return false;
                if (i == clicked)
                    return true;
            }
        }

        if (!canSelect(key))
            return true;

        if (ctrl)
        {
            anchor = key;
            return selected.Remove(key) || TryAdd(key);
        }

        var wasOnlySelection = selected.Count == 1 && selected.Contains(key);
        selected.Clear();
        anchor = key;
        return wasOnlySelection || TryAdd(key);
    }

    /// <summary>Drops selected rows that are no longer shown or can no longer be selected.</summary>
    public void Prune(IEnumerable<string> visible, Func<string, bool> canSelect) =>
        selected.IntersectWith(visible.Where(canSelect).ToHashSet());

    private bool TryAdd(string key)
    {
        if (selected.Contains(key))
            return true;
        if (selected.Count >= Max)
            return false;
        selected.Add(key);
        return true;
    }

    private static int IndexOf(IReadOnlyList<string> list, string key)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i] == key)
                return i;
        return -1;
    }
}
