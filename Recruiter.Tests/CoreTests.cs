using System;
using System.Linq;
using Recruiter.Core;
using Xunit;

namespace Recruiter.Tests;

public class SelectionTests
{
    private static readonly string[] Rows = Enumerable.Range(0, 30).Select(i => $"P{i}").ToArray();
    private readonly Selection selection = new();

    private bool Click(int row, bool shift = false, bool ctrl = false, Func<string, bool>? can = null) =>
        selection.Click(Rows, Rows[row], shift, ctrl, can ?? (_ => true));

    private int[] Selected() => Enumerable.Range(0, Rows.Length).Where(i => selection.Contains(Rows[i])).ToArray();

    [Fact]
    public void Plain_click_replaces_the_selection()
    {
        Click(1);
        Click(5);
        Assert.Equal([5], Selected());
    }

    [Theory]
    [InlineData(2, 6)]
    [InlineData(6, 2)]
    public void Shift_click_selects_the_range_in_either_direction(int from, int to)
    {
        Click(from);
        Assert.True(Click(to, shift: true));
        Assert.Equal([2, 3, 4, 5, 6], Selected());
    }

    [Fact]
    public void Shift_click_stops_at_ten()
    {
        Click(0);
        Assert.True(Click(9, shift: true));
        Assert.False(Click(20, shift: true));
        Assert.Equal(Enumerable.Range(0, 10), Selected());
    }

    [Fact]
    public void Ctrl_click_toggles_and_respects_the_limit()
    {
        Click(0);
        Click(9, shift: true);
        Assert.False(Click(15, ctrl: true));
        Assert.True(Click(3, ctrl: true));
        Assert.True(Click(15, ctrl: true));
        Assert.Equal(10, selection.Count);
    }

    [Fact]
    public void Contacted_rows_are_skipped()
    {
        Click(0);
        Click(4, shift: true, can: k => k != "P2");
        Assert.Equal([0, 1, 3, 4], Selected());
        selection.Prune(Rows, k => k != "P3");
        Assert.Equal([0, 1, 4], Selected());
    }
}

public class TellBuilderTests
{
    [Fact]
    public void Fills_placeholders_and_folds_line_breaks()
    {
        Assert.True(TellBuilder.TryBuild("Hi {first}!\nJoin us, {name}", "Tataru Taru", "Gilgamesh", out var line, out _));
        Assert.Equal("/tell Tataru Taru@Gilgamesh Hi Tataru! Join us, Tataru Taru", line);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n ")]
    public void Rejects_empty_messages(string text) =>
        Assert.False(TellBuilder.TryBuild(text, "A B", "Odin", out _, out _));

    [Fact]
    public void Limit_counts_bytes_not_characters()
    {
        var room = TellBuilder.MaxBytes - "/tell A B@Odin ".Length;
        Assert.True(TellBuilder.TryBuild(new string('x', room), "A B", "Odin", out _, out _));
        Assert.False(TellBuilder.TryBuild(new string('x', room + 1), "A B", "Odin", out _, out _));
        Assert.False(TellBuilder.TryBuild(new string('é', room - 10), "A B", "Odin", out _, out _));
    }
}

public class ContactHistoryTests
{
    [Fact]
    public void Remembers_by_name_and_world_until_forgotten()
    {
        var history = new ContactHistory([]);
        history.Record("A B@Odin", ContactStatus.Unconfirmed, "hi", DateTime.UnixEpoch);
        Assert.True(history.WasContacted("A B@Odin"));
        Assert.False(history.WasContacted("A B@Shiva"));
        history.Forget("A B@Odin");
        Assert.False(history.WasContacted("A B@Odin"));
    }
}
