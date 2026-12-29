using System;
using System.Collections.Generic;

namespace Recruiter.Core;

/// <summary>List selection with click, Ctrl+click and Shift+click.</summary>
public sealed class Selection
{
    private readonly HashSet<string> selected = [];
    private string? anchor;

    public int Count => selected.Count;

    public bool Contains(string key) => selected.Contains(key);

    public void Clear()
    {
        selected.Clear();
        anchor = null;
    }

    public void SelectOnly(string key)
    {
        selected.Clear();
        selected.Add(key);
        anchor = key;
    }

    /// <param name="visible">Keys in the order they are shown.</param>
    /// <param name="key">The clicked row.</param>
    /// <param name="inRange">A Shift+click range skips rows this rejects. They can still be clicked one by one.</param>
    public void Click(IReadOnlyList<string> visible, string key, bool shift, bool ctrl, Func<string, bool> inRange)
    {
        var clicked = IndexOf(visible, key);
        if (clicked < 0)
            return;

        var start = shift && anchor != null ? IndexOf(visible, anchor) : -1;
        if (start >= 0)
        {
            if (!ctrl)
                selected.Clear();
            for (var i = Math.Min(start, clicked); i <= Math.Max(start, clicked); i++)
            {
                if (i == clicked || inRange(visible[i]))
                    selected.Add(visible[i]);
            }

            return;
        }

        if (ctrl)
        {
            anchor = key;
            if (!selected.Remove(key))
                selected.Add(key);
            return;
        }

        SelectOnly(key);
    }

    /// <summary>Drops selected rows that are no longer shown.</summary>
    public void Prune(IEnumerable<string> visible) => selected.IntersectWith(visible);

    private static int IndexOf(IReadOnlyList<string> list, string key)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i] == key)
                return i;
        return -1;
    }
}
