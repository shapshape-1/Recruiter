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
    public void Ranges_skip_contacted_rows_but_a_direct_click_selects_them()
    {
        Click(0);
        Click(4, shift: true, can: k => k != "P2");
        Assert.Equal([0, 1, 3, 4], Selected());
        Click(2, can: k => k != "P2");
        Assert.Equal([2], Selected());
        selection.Prune(["P1"]);
        Assert.Empty(Selected());
    }
}

public class ProspectSortTests
{
    private static Prospect Player(string name, string job) =>
        new(name, "Odin", ProspectKind.NewAdventurer, job, "Gridania", "", false);

    [Fact]
    public void Sorts_by_the_column_then_by_name()
    {
        Prospect[] players = [Player("b B", "WHM"), Player("C C", "ACN"), Player("A A", "WHM")];
        string Names(ProspectColumn column, bool descending) =>
            string.Join(",", ProspectSort.Sort(players, column, descending, p => p.Name == "C C" ? "Yes" : "No", _ => "").Select(p => p.Name));

        Assert.Equal("A A,b B,C C", Names(ProspectColumn.Name, false));
        Assert.Equal("C C,A A,b B", Names(ProspectColumn.Job, false));
        Assert.Equal("A A,b B,C C", Names(ProspectColumn.Job, true));
        Assert.Equal("C C,A A,b B", Names(ProspectColumn.Status, true));
    }
}

public class InviteTests
{
    [Theory]
    [InlineData("Invite Tataru Taru to your\nfree company?", true)]
    [InlineData("Invite Tataru Tarutaru to your free company?", false)]
    [InlineData("Invite Other Person to your free company?", false)]
    [InlineData("Dismiss Tataru Taru from your free company?", false)]
    public void Only_the_invite_prompt_for_that_player_matches(string prompt, bool expected) =>
        Assert.Equal(expected, InvitePrompt.Matches(prompt, "Invite  to your free company?", "Tataru Taru"));

    [Fact]
    public void Searches_by_the_longer_name_part()
    {
        Assert.Equal("/search forename \"Tataru\" JA EN FR DE", NameSearch.Command("Tataru Taru"));
        Assert.Equal("/search surname \"Leveilleur\" JA EN FR DE", NameSearch.Command("Alisaie Leveilleur"));
    }

    [Fact]
    public void Default_instructions_fit_in_one_message_for_the_longest_name()
    {
        var text = System.Text.RegularExpressions.Regex.Match(
            System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Configuration.cs")),
            "InviteMessage.*?\"(.*?)\";", System.Text.RegularExpressions.RegexOptions.Singleline).Groups[1].Value;
        Assert.True(text.Length > 100);
        Assert.True(TellBuilder.TryBuild(text, "Abcdefghijklmno Pqrst", "Behemothxxxx", out _, out var error), error);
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

public class DefaultScriptsTests
{
    [Fact]
    public void Upgrade_renames_the_old_messages_and_keeps_custom_text()
    {
        var custom = new System.Collections.Generic.List<MessageTemplate>
        {
            new() { Title = "Message 1", Text = "mine" }, new() { Title = "Message 2", Text = "also mine" },
        };
        DefaultScripts.Upgrade(custom);
        Assert.Equal(["Initiate", "FC Info"], custom.Select(s => s.Title));
        Assert.Equal(["mine", "also mine"], custom.Select(s => s.Text));
        Assert.Equal([true, false], custom.Select(s => s.OnlyNew));

        var untouched = DefaultScripts.Create();
        untouched[1].Text = DefaultScripts.OldSecondText;
        DefaultScripts.Upgrade(untouched);
        Assert.Equal(DefaultScripts.Create()[1].Text, untouched[1].Text);
    }

    [Fact]
    public void Defaults_can_be_sent() => Assert.All(DefaultScripts.Create(), s =>
        Assert.True(TellBuilder.TryBuild(s.Text, "Abcdefghijklmno Pqrst", "Behemothxxxx", out _, out _)));
}

public class ReplyTests
{
    private static readonly DateTime Now = DateTime.UnixEpoch;

    private static ContactHistory Contacted(params string[] keys)
    {
        var history = new ContactHistory([]);
        foreach (var key in keys)
            history.Record(key, ContactStatus.Unconfirmed, "hi", Now, "Initiate");
        return history;
    }

    [Theory]
    [InlineData("yes please!", ReplyTone.Yes)]
    [InlineData("Sure, I'd love to", ReplyTone.Yes)]
    [InlineData("I don't have an FC, sure", ReplyTone.Yes)]
    [InlineData("why not", ReplyTone.Yes)]
    [InlineData("No thanks, I'm good", ReplyTone.No)]
    [InlineData("yeah I'm already in one, sorry", ReplyTone.No)]
    [InlineData("sure, what do you guys do?", ReplyTone.Question)]
    [InlineData("know any good dungeons", ReplyTone.Unclear)]
    [InlineData("hello", ReplyTone.Unclear)]
    public void Guesses_the_tone(string reply, ReplyTone expected) => Assert.Equal(expected, ReplyToneGuess.Guess(reply));

    [Fact]
    public void Replies_show_first_even_when_filtered_or_not_searched()
    {
        var history = Contacted("Zed Z@Odin", "Gone G@Odin", "Quiet Q@Odin");
        history.RecordReply("Zed Z@Odin", "yes", Now);
        history.RecordReply("Gone G@Odin", "hm", Now);
        history.MarkAnswered("Gone G@Odin");
        Prospect[] results = [Prospect.FromKey("Zed Z@Odin"), Prospect.FromKey("Quiet Q@Odin"), Prospect.FromKey("Ann A@Odin")];

        string Shown(DateTime at)
        {
            var list = ProspectList.Build(results, p => p.Name.StartsWith('A'), history, at);
            var sorted = ProspectSort.Sort(list, ProspectColumn.Name, false, _ => "", _ => "");
            return string.Join(",", ProspectList.WaitingFirst(sorted, history).Select(p => p.Name));
        }

        Assert.Equal("Zed Z,Ann A,Gone G", Shown(Now));
        Assert.Equal("Zed Z,Ann A", Shown(Now.AddDays(2)));
    }

    [Fact]
    public void A_reply_survives_the_next_message_and_confirms_the_first()
    {
        var history = Contacted("A B@Odin");
        history.RecordReply("A B@Odin", "tell me more", Now);
        Assert.Equal(ContactStatus.Contacted, history.Find("A B@Odin")!.Status);
        history.Record("A B@Odin", ContactStatus.Contacted, "info", Now, "FC Info");
        Assert.Equal("tell me more", history.Find("A B@Odin")!.LastReply);
    }

    [Fact]
    public void Chat_keeps_both_sides_and_only_the_latest_lines()
    {
        var history = Contacted("A B@Odin");
        for (var i = 0; i < ContactHistory.MaxChatLines; i++)
            history.RecordReply("A B@Odin", $"r{i}", Now);
        history.RecordSent("A B@Odin", "answer", Now);

        var chat = history.Find("A B@Odin")!.Chat;
        Assert.Equal(ContactHistory.MaxChatLines, chat.Count);
        Assert.Equal("r1", chat[0].Text);
        Assert.Equal(("answer", false), (chat[^1].Text, chat[^1].FromThem));
        Assert.False(history.IsWaiting("A B@Odin"));
    }

    [Fact]
    public void Matches_only_known_players()
    {
        var history = Contacted("A B@Odin", "C D@Odin", "C D@Shiva");
        Assert.Equal("A B@Odin", history.Match("A B", "Odin", ""));
        Assert.Null(history.Match("A B", "Shiva", "A B"));
        Assert.Equal("A B@Odin", history.Match(null, null, "*A B"));
        Assert.Null(history.Match(null, null, "C D"));
        Assert.Null(history.Match(null, null, "Some Stranger"));
    }
}
