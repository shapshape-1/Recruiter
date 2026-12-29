using System;
using System.Linq;
using Recruiter.Core;
using Xunit;

namespace Recruiter.Tests;

public class SelectionTests
{
    private static readonly string[] Rows = Enumerable.Range(0, 30).Select(i => $"P{i}").ToArray();
    private readonly Selection selection = new();

    private void Click(int row, bool shift = false, bool ctrl = false, Func<string, bool>? can = null) =>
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
        Click(to, shift: true);
        Assert.Equal([2, 3, 4, 5, 6], Selected());
    }

    [Fact]
    public void Any_number_can_be_selected_and_ctrl_click_toggles()
    {
        Click(0);
        Click(29, shift: true);
        Assert.Equal(30, selection.Count);
        Click(3, ctrl: true);
        Assert.Equal(29, selection.Count);
        Click(3, ctrl: true);
        Assert.Equal(30, selection.Count);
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
        new(name, "Odin", ProspectKind.NewAdventurer, job, "Gridania", "", PlayerActivity.Online);

    [Fact]
    public void Sorts_by_the_column_then_by_name()
    {
        Prospect[] players = [Player("b B", "WHM"), Player("C C", "ACN"), Player("A A", "WHM")];
        string Names(ProspectColumn column, bool descending) =>
            string.Join(",", ProspectSort.Sort(players, column, descending, p => p.Name == "C C" ? "Yes" : "No", _ => "", _ => 0).Select(p => p.Name));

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
        var history = new ContactHistory([], new Scoreboard());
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
        Assert.Equal(DefaultScripts.Create()[2].Text, untouched[1].Text);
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
        var history = new ContactHistory([], new Scoreboard());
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
    [InlineData("hello", ReplyTone.Interested)]
    public void Guesses_the_tone(string reply, ReplyTone expected) => Assert.Equal(expected, ReplyToneGuess.Guess(reply));

    [Fact]
    public void Replies_show_even_when_filtered_or_not_searched()
    {
        var history = Contacted("Zed Z@Odin", "Gone G@Odin", "Quiet Q@Odin");
        history.RecordReply("Zed Z@Odin", "yes", Now);
        history.RecordReply("Gone G@Odin", "hm", Now);
        history.MarkAnswered("Gone G@Odin");
        Prospect[] results = [Prospect.FromKey("Zed Z@Odin"), Prospect.FromKey("Quiet Q@Odin"), Prospect.FromKey("Ann A@Odin")];

        string Shown(DateTime at)
        {
            var list = ProspectList.Build(results, p => p.Name.StartsWith('A'), history, at);
            var sorted = ProspectSort.Sort(list, ProspectColumn.Name, false, _ => "", _ => "", _ => 0);
            return string.Join(",", ProspectList.Prioritize(sorted, history).Select(p => p.Name));
        }

        Assert.Equal("Ann A,Gone G,Zed Z", Shown(Now));
        Assert.Equal("Ann A,Zed Z", Shown(Now.AddDays(8)));
    }

    [Fact]
    public void Contacted_players_go_to_the_very_bottom_below_free_trials()
    {
        var history = Contacted("A A@Odin", "B B@Odin");
        history.SetDoNotContact("A A@Odin", true, Now);
        Prospect[] players =
        [
            Prospect.FromKey("A A@Odin"), Prospect.FromKey("B B@Odin"), Prospect.FromKey("C C@Odin") with { IsTrial = true },
            Prospect.FromKey("D D@Odin") with { Activity = PlayerActivity.Afk }, Prospect.FromKey("E E@Odin"),
        ];
        Assert.Equal(["D D", "E E", "C C", "B B", "A A"], ProspectList.Prioritize(players, history).Select(p => p.Name));
    }

    [Fact]
    public void Refresh_updates_players_and_drops_the_missing_only_when_told()
    {
        Prospect[] before = [Prospect.FromKey("A A@Odin"), Prospect.FromKey("B B@Odin")];
        var found = new System.Collections.Generic.Dictionary<string, Prospect>
        {
            ["B B@Odin"] = before[1] with { Activity = PlayerActivity.Afk },
        };
        Assert.Equal(["B B"], ProspectList.Merge(before, found, false).Select(p => p.Name));
        var kept = ProspectList.Merge(before, found, true);
        Assert.Equal(["A A", "B B"], kept.Select(p => p.Name));
        Assert.Equal(PlayerActivity.Afk, kept[1].Activity);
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

public class SearchPlanTests
{
    [Fact]
    public void Quiet_world_needs_two_searches()
    {
        var plan = new SearchPlan();
        Assert.Equal(new SearchStep(ProspectKind.NewAdventurer, 1, 100), plan.Current);
        plan.Complete(120);
        Assert.Equal(new SearchStep(ProspectKind.Returner, 1, 100), plan.Current);
        plan.Complete(0);
        Assert.Null(plan.Current);
        Assert.False(plan.Incomplete);
    }

    [Fact]
    public void Full_searches_split_until_everyone_is_found()
    {
        // 9 New Adventurers at each level from 1 to 60, and 600 Returners who are all level 100 on 20 jobs.
        var world = Enumerable.Range(0, 540).Select(i => (Id: i, Kind: ProspectKind.NewAdventurer, Level: 1 + (i / 9), Job: i % 20))
            .Concat(Enumerable.Range(540, 600).Select(i => (Id: i, Kind: ProspectKind.Returner, Level: 100, Job: 19 + (i % 20)))).ToList();
        var found = new System.Collections.Generic.HashSet<int>();
        var plan = new SearchPlan();
        while (plan.Current is { } step)
        {
            var hits = world.Where(p => p.Kind == step.Kind && p.Level >= step.MinLevel && p.Level <= step.MaxLevel
                && (step.Jobs & (1ul << p.Job)) != 0).Take(SearchPlan.GameLimit).ToList();
            found.UnionWith(hits.Select(h => h.Id));
            plan.Complete(hits.Count);
        }

        Assert.Equal(world.Count, found.Count);
        Assert.False(plan.Incomplete);
    }

    [Fact]
    public void Always_ends_and_says_when_it_could_not_find_everyone()
    {
        var plan = new SearchPlan();
        var searches = 0;
        for (; plan.Current != null; searches++)
            plan.Complete(SearchPlan.GameLimit);
        Assert.Equal(SearchPlan.MaxSearches, searches);
        Assert.True(plan.Incomplete);
    }
}

public class WorkflowTests
{
    private static readonly DateTime Now = new(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
    private readonly Scoreboard board = new();
    private readonly ContactHistory history;
    private readonly NextStepOptions options = new(DefaultScripts.Create(), QuickAnswer.Defaults(), "nudge", "welcome", "Odin", new Scoreboard(), new System.Collections.Generic.HashSet<string>());

    public WorkflowTests()
    {
        history = new ContactHistory([], board);
        foreach (var script in options.Scripts)
            script.Id = script.Title;
    }

    private static Prospect Player(string name) =>
        new(name, "Odin", ProspectKind.NewAdventurer, "WHM", "Gridania", "", PlayerActivity.Online) { SharesLanguage = true };

    private NextStep? Next(params Prospect[] players) => Next([], players);

    private NextStep? Next(string[] skipped, Prospect[] players) =>
        NextUp.Decide(players, history, options, skipped.ToHashSet(), Now);

    private void Opened(string name, double hoursAgo = 1)
    {
        history.Record($"{name}@Odin", ContactStatus.Contacted, "", Now.AddHours(-hoursAgo), "Message 1");
        history.RecordAttempt($"{name}@Odin", "Message 1", "Message 1");
    }

    [Theory]
    [InlineData("yes please", NextAction.Recruit, null)]
    [InlineData("no thanks", NextAction.DoNotContact, null)]
    [InlineData("whats an fc?", NextAction.Send, "Answer: What is an FC?")]
    [InlineData("do you have a house?", NextAction.Read, null)]
    [InlineData("tell me more?", NextAction.Send, "More Info")]
    [InlineData("hi there", NextAction.Send, "More Info")]
    [InlineData("yeah tell me more", NextAction.Send, "More Info")]
    [InlineData("tell me more about the rules", NextAction.Read, null)]
    [InlineData("lol my cat is on the keyboard", NextAction.Send, "Answer: Anything else")]
    public void Suggests_a_step_for_each_kind_of_reply(string reply, NextAction action, string? script)
    {
        Opened("A A");
        history.RecordReply("A A@Odin", reply, Now);
        var step = Next(Player("Z Z"), Player("A A"))!;
        Assert.Equal((action, "A A", script), (step.Action, step.Player.Name, step.Script?.Title));
    }

    [Fact]
    public void Information_is_sent_once_and_invited_players_are_only_read()
    {
        Opened("A A");
        history.RecordAttempt("A A@Odin", "More Info", "More Info");
        history.RecordReply("A A@Odin", "hmm", Now);
        Assert.Equal("Answer: Anything else", Next(Player("A A"))!.Script!.Title);
        history.RecordAttempt("A A@Odin", "Answer: Anything else");
        Assert.Equal(NextAction.Read, Next(Player("A A"))!.Action);
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        history.RecordReply("A A@Odin", "yes got it", Now);
        Assert.Equal(NextAction.Read, Next(Player("A A"))!.Action);
        history.RecordReply("A A@Odin", "no notification here", Now);
        Assert.Equal("Answer: How to accept", Next(Player("A A"))!.Script!.Title);
    }

    [Fact]
    public void Skipping_moves_on_until_a_new_reply()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "yes", Now);
        Prospect[] players = [Player("A A"), Player("B B")];
        var id = Next(players)!.Id;
        Assert.Equal("B B", Next([id], players)!.Player.Name);
        history.RecordReply("A A@Odin", "yes!!", Now.AddMinutes(1));
        Assert.Equal("A A", Next([id], players)!.Player.Name);
    }

    [Fact]
    public void Opens_only_with_players_who_can_join()
    {
        var best = Player("Good G");
        Assert.Null(Next(best with { IsTrial = true }, best with { CompanyTag = "ABC" }, best with { World = "Shiva" },
            best with { Activity = PlayerActivity.Afk }));
        Assert.Equal("Good G", Next(Player("A A") with { SharesLanguage = false }, best)!.Player.Name);
        history.SetDoNotContact(best.Key, true, Now);
        Assert.Null(Next(best));
    }

    [Fact]
    public void Nudges_once_after_a_day_of_silence()
    {
        Opened("Early E", 23);
        Opened("Quiet Q", 25);
        Prospect[] players = [Player("Early E"), Player("Quiet Q")];
        Assert.Equal((SpecialScripts.FollowUp, "Quiet Q"), (Next(players)!.Script!.Title, Next(players)!.Player.Name));
        history.RecordAttempt("Quiet Q@Odin", SpecialScripts.FollowUp);
        Assert.Null(Next(players));
    }

    [Fact]
    public void Joining_asks_for_one_welcome_and_credits_the_first_script()
    {
        Opened("A A");
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        history.Record("A A@Odin", ContactStatus.Contacted, "", Now, SpecialScripts.Recruit);
        Assert.Equal(["A A@Odin"], history.MayJoin);
        Assert.True(history.MarkJoined("A A@Odin", Now));
        Assert.False(history.MarkJoined("A A@Odin", Now));
        Assert.Equal(1, board.Scripts["Message 1"].Joins);

        var shown = ProspectList.Build([], _ => false, history, Now);
        Assert.Equal(SpecialScripts.Welcome, Next([.. shown])!.Script!.Title);
        Assert.True(WelcomePost.Is(Next([.. shown])!.Script!));
        Assert.Equal(Workflow.Welcome, Workflow.Current(history.Find("A A@Odin"), options.Scripts, options.Answers));
        history.RecordAttempt("A A@Odin", SpecialScripts.Welcome);
        Assert.Null(Next([.. shown]));
        Assert.Equal(Workflow.Finished, Workflow.Current(history.Find("A A@Odin"), options.Scripts, options.Answers));
    }

    [Fact]
    public void Scoreboard_counts_one_reply_for_each_script()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "hi", Now);
        history.RecordReply("A A@Odin", "hello?", Now);
        history.Record("B B@Odin", ContactStatus.Unconfirmed, "", Now, "Message 1");
        history.RecordReply("B B@Odin", "hi", Now);
        Assert.Equal((2, 2), (board.Scripts["Message 1"].Sent, board.Scripts["Message 1"].Replies));
        Assert.Null(board.BestHour());
        for (var i = 0; i < Scoreboard.MinimumForBestHour; i++)
            board.CountSent("x", 5);
        board.CountReply("x", 5);
        Assert.Equal(5, board.BestHour());
    }

    [Fact]
    public void Shared_lists_add_players_and_never_undo_do_not_contact()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "secret chat", Now);
        history.SetDoNotContact("B B@Odin", true, Now);
        var code = ShareCode.Create(history.Export());
        Assert.DoesNotContain("secret", code);
        Assert.True(ShareCode.TryRead($" {code}\n", out var contacts));

        var other = new ContactHistory([], new Scoreboard());
        other.SetDoNotContact("A A@Odin", true, Now);
        Assert.Equal(1, other.Import(contacts, Now));
        Assert.True(other.IsDoNotContact("A A@Odin"));
        Assert.True(other.IsDoNotContact("B B@Odin"));
        Assert.Equal(0, other.Import(contacts, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("RECRUITER1:not base64")]
    [InlineData("RECRUITER1:AAAA")]
    public void Refuses_text_that_is_not_a_code(string text) => Assert.False(ShareCode.TryRead(text, out _));

    [Theory]
    [InlineData("Ann Bee has joined the free company.", true)]
    [InlineData("Ann Bee joins the Free Company!", true)]
    [InlineData("You invite Ann Bee to join your free company.", false)]
    [InlineData("Ann Bee declines to join the free company.", false)]
    [InlineData("Ann Bee joins the party.", false)]
    [InlineData("Cat Dee has joined the free company.", false)]
    public void Recognises_joining(string message, bool expected) => Assert.Equal(expected, JoinMessage.Matches(message, "Ann Bee"));

    [Fact]
    public void Do_not_contact_players_are_only_read()
    {
        Opened("A A");
        history.SetDoNotContact("A A@Odin", true, Now);
        history.RecordReply("A A@Odin", "actually yes", Now);
        Assert.Equal(NextAction.Read, Next(Player("A A"))!.Action);
    }

    [Fact]
    public void Upgrading_counts_old_contacts_once()
    {
        history.Record("A A@Odin", ContactStatus.Contacted, "", Now);
        var record = history.Find("A A@Odin")!;
        (record.Script, record.LastReplyUtc) = ("FC Info", Now);
        history.UpgradeRecords(new System.Collections.Generic.Dictionary<string, string> { ["FC Info"] = "More Info" }, DefaultScripts.Create());
        history.UpgradeRecords(new System.Collections.Generic.Dictionary<string, string> { ["FC Info"] = "More Info" }, DefaultScripts.Create());
        Assert.Equal((1, 1), (board.Scripts["More Info"].Sent, board.Scripts["More Info"].Replies));
        Assert.Equal(["More Info"], record.SentScripts);
        Assert.Equal(2, record.Step);
    }

    [Fact]
    public void Walks_through_every_step_and_ends_with_recruit()
    {
        var scripts = DefaultScripts.Create();
        scripts.Add(new MessageTemplate { Title = "Extra", Text = "x", Step = 3 });
        scripts.ForEach(x => x.Id = x.Title);
        int Current(string name = "A A") => Workflow.Current(history.Find($"{name}@Odin"), scripts, options.Answers);
        void Reply(string text) => history.RecordReply("A A@Odin", text, Now);
        void Sent(string title)
        {
            history.RecordAttempt("A A@Odin", title, title);
            history.RecordSent("A A@Odin", title, Now);
        }

        Assert.Equal(1, Current());
        Opened("A A");
        Assert.Equal(Workflow.AwaitingReply, Current());

        // One version of step 1 is enough: the other one is not next.
        Assert.Equal(2, Workflow.UpNext(history.Find("A A@Odin"), scripts, options.Answers));
        Reply("tell me more");
        Assert.Equal(2, Current());
        Sent("More Info");
        Assert.Equal(Workflow.AwaitingReply, Current());
        Reply("do you have a house?");
        Assert.Equal(Workflow.NeedsAnswer, Current());
        Sent("Answer: House");
        Assert.Equal(Workflow.AwaitingReply, Current());
        Reply("cool, tell me more");
        Assert.Equal(3, Current());
        Sent("Extra");
        Reply("tell me more");
        Assert.Equal(Workflow.NeedsAnswer, Current());
        Reply("ok sure");
        Assert.Equal(Workflow.Recruit, Current());
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        Assert.Equal(Workflow.Finished, Current());
        Assert.Equal(Workflow.Welcome, Workflow.UpNext(history.Find("A A@Odin"), scripts, options.Answers));
        history.Record("B B@Odin", ContactStatus.Contacted, "", Now);
        Assert.Equal(2, Workflow.Next(history.Find("B B@Odin")!, scripts));
    }

    [Fact]
    public void The_ai_decides_whether_the_next_step_fits()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "do you have a house?", Now);
        var record = history.Find("A A@Odin")!;
        (record.Draft, record.Meaning) = ("draft", ReplyTone.Interested);
        Assert.Equal("More Info", Next(Player("A A"))!.Script!.Title);
        record.Meaning = ReplyTone.Unclear;
        Assert.Equal(SpecialScripts.AiReply, Next(Player("A A"))!.Script!.Title);
        Assert.Contains("prepared next message: hello", AiPrompt.Conversation("A A", record, "hello"));
    }

    [Fact]
    public void Scores_explain_themselves()
    {
        var trial = Player("A A") with { IsTrial = true, Kind = ProspectKind.Returner };
        Assert.Equal((0, "Returner (free trial)"), (ProspectScore.Of(trial, "Odin"), trial.KindText));
        Assert.Contains("free trial", ProspectScore.Explain(trial, "Odin"));
        Assert.Equal(100, ProspectScore.Of(Player("A A"), "Odin"));
        Assert.StartsWith("Fit: 100 of 100", ProspectScore.Explain(Player("A A"), "Odin"));
        var worst = new Prospect("B B", "Zodiark", ProspectKind.Returner, "", "", "TAG", PlayerActivity.Afk);
        Assert.Equal(10, ProspectScore.Of(worst, "Odin"));
        Assert.Contains("0 of 20  AFK.", ProspectScore.Explain(worst, "Odin"));
    }

    [Fact]
    public void Versions_take_turns_unless_one_is_picked()
    {
        var scripts = DefaultScripts.Create();
        scripts.ForEach(x => x.Id = x.Title);
        var picked = new System.Collections.Generic.HashSet<string>();
        string Pick() => Workflow.Pick(scripts, 1, board, picked)!.Title;
        Assert.Equal("Message 1", Pick());
        board.CountSent("Message 1", 1);
        Assert.Equal("Message 2", Pick());
        picked.Add("Message 1");
        Assert.Equal("Message 1", Pick());
    }

    [Fact]
    public void Upgrade_builds_a_workflow_and_keeps_written_text()
    {
        System.Collections.Generic.List<MessageTemplate> scripts =
        [
            new() { Title = "Initiate", OnlyNew = true, Text = "mine" },
            new() { Title = "Our FC", Text = "info" },
            new() { Title = "Raid", Text = "raid" },
        ];
        var renamed = Workflow.Upgrade(scripts);
        Assert.Equal([("Message 1", 1), ("Message 2", 1), ("Our FC", 2), ("Raid", 0)], scripts.Select(x => (x.Title, x.Step)));
        Assert.Equal("mine", scripts[0].Text);
        Assert.Equal("Message 1", renamed["Initiate"]);
    }

    [Fact]
    public void Default_messages_fit_in_one_tell()
    {
        foreach (var script in DefaultScripts.Create())
            Assert.True(TellBuilder.TryBuild(script.Text, "Abcdefghijklmn Opqrs", "Zalera Longname", out _, out var error), error);
    }

    [Theory]
    [InlineData("wut is an fc lol", "What is an FC?")]
    [InlineData("i dont know what that is", "What is an FC?")]
    [InlineData("do u guys have a hosue", "House")]
    [InlineData("is there a dicsord", "Discord")]
    [InlineData("does it cost anything?", "Cost and leaving")]
    [InlineData("im still pretty new, only level 12", "I'm new")]
    [InlineData("i mostly play solo", "Solo or shy")]
    [InlineData("maybe later im in a dungeon", "Maybe later")]
    [InlineData("im already in an fc sorry", "Already in an FC")]
    [InlineData("are you a bot?", "Who are you?")]
    [InlineData("ok how do i accept", "How to accept")]
    [InlineData("how many people are in it", "Members")]
    [InlineData("no thank you", "Polite goodbye")]
    [InlineData("banana", null)]
    public void Reads_what_a_message_is_about(string message, string? expected) =>
        Assert.Equal(expected, QuickAnswer.Match(message, QuickAnswer.Defaults())?.Title);

    [Fact]
    public void Learns_from_the_answer_the_user_picks()
    {
        var answers = QuickAnswer.Defaults();
        var house = answers.Find(a => a.Title == "House")!;
        QuickAnswer.Learn("got a hot tub i can chill in?", house, answers);
        Assert.Same(house, QuickAnswer.Match("is there a hot tub to chill in", answers));
        Assert.Null(QuickAnswer.Match("purple elephants", answers));

        var discord = answers.Find(a => a.Title == "Discord")!;
        QuickAnswer.Learn("got a hot tub i can chill in?", discord, answers);
        Assert.Same(discord, QuickAnswer.Match("is there a hot tub to chill in", answers));
    }

    [Theory]
    [InlineData("i dont know what that is", ReplyTone.Unclear)]
    [InlineData("not right now", ReplyTone.Unclear)]
    [InlineData("ok maybe later", ReplyTone.Unclear)]
    [InlineData("how do i join", ReplyTone.Question)]
    [InlineData("i dont want to", ReplyTone.No)]
    [InlineData("why not", ReplyTone.Yes)]
    public void Tells_a_no_from_a_not_yet(string reply, ReplyTone tone) => Assert.Equal(tone, ReplyToneGuess.Guess(reply));

    [Fact]
    public void A_missed_invite_is_offered_again()
    {
        Opened("A A");
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        history.RecordReply("A A@Odin", "oh i missed it", Now);
        Assert.Equal(NextAction.Recruit, Next(Player("A A"))!.Action);
    }

    [Fact]
    public void Upgrading_answers_keeps_written_text()
    {
        System.Collections.Generic.List<QuickAnswer> answers = [new() { Title = "House", Keywords = "house, pool", Text = "Yes, in Mist!" }];
        QuickAnswer.Upgrade(answers);
        QuickAnswer.Upgrade(answers);
        Assert.Equal(QuickAnswer.Defaults().Count, answers.Count);
        Assert.Equal("Yes, in Mist!", answers[0].Text);
        Assert.StartsWith("house, pool, housing", answers[0].Keywords);
    }

    [Fact]
    public void Default_answers_fit_in_one_tell()
    {
        foreach (var answer in QuickAnswer.Defaults().Where(a => a.Text.Length > 0))
            Assert.True(TellBuilder.TryBuild(answer.Text, "Abcdefghijklmn Opqrs", "Zalera Longname", out _, out var error), error);
    }

    [Fact]
    public void An_ai_draft_is_offered_until_something_newer_arrives()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "hmm tell me about the house", Now);
        var record = history.Find("A A@Odin")!;
        (record.Draft, record.Meaning) = ("Come see it!", ReplyTone.Question);
        Assert.Equal((SpecialScripts.AiReply, "Come see it!"), (Next(Player("A A"))!.Script!.Title, Next(Player("A A"))!.Script!.Text));

        // The AI understands what the word lists do not.
        record.Meaning = ReplyTone.Yes;
        Assert.Equal(NextAction.Recruit, Next(Player("A A"))!.Action);

        history.RecordReply("A A@Odin", "banana", Now);
        Assert.Equal((string.Empty, (ReplyTone?)null), (record.Draft, record.Meaning));
    }

    [Fact]
    public void The_ai_never_sees_player_names()
    {
        history.Record("Will Smithy@Odin", ContactStatus.Contacted, "", Now, "Message 1");
        history.RecordSent("Will Smithy@Odin", "Hi Will! Will you join us, Will Smithy?", Now);
        history.RecordReply("Will Smithy@Odin", "Smithy here, sure", Now);
        var text = AiPrompt.Conversation("Will Smithy", history.Find("Will Smithy@Odin")!);
        Assert.DoesNotContain("Will", text);
        Assert.DoesNotContain("Smithy", text);
        Assert.Contains("{first} here, sure", text);
    }

    [Fact]
    public void Ai_drafts_become_one_line_that_fits_in_a_tell()
    {
        Assert.Equal("Hey {first}! Join us :)", AiPrompt.Clean("\"Hey {first}! \U0001F389\n\nJoin us :)\""));
        var text = AiPrompt.Clean(string.Join(' ', Enumerable.Repeat("wonderful", 200)));
        Assert.True(TellBuilder.TryBuild(text, "Abcdefghijklmn Opqrs", "Zalera Longname", out _, out var error), error);
    }

    [Fact]
    public void Ai_instructions_hold_the_style_and_only_written_facts()
    {
        var text = AiPrompt.Instructions("Like a pirate", "We have a mansion", QuickAnswer.Defaults(), [("hi", "ahoy")]);
        Assert.Contains("Like a pirate", text);
        Assert.Contains("We have a mansion", text);
        Assert.Contains("When something is planned", text);
        Assert.Contains("only link you may ever share is a Discord invite", text);
        Assert.Equal("Here you go: discord.gg/AbC123 :)", AiPrompt.Clean("Here you go: discord.gg/AbC123 :)"));
        Assert.Contains("Recruiter: ahoy", text);
        Assert.Contains("Write {first} where", text);
        Assert.DoesNotContain("- Discord:", text);
    }

    [Fact]
    public void Unanswered_faq_questions_are_left_out()
    {
        Assert.Equal(string.Empty, AiPrompt.Facts(AiPrompt.StarterFaq));
        var faq = AiPrompt.StarterFaq.Replace("and what is in it?\nA:", "and what is in it?\nA: A mansion in Mist\nwith a hot tub") + "\n\nQ: Pets?\nYes, all of them";
        Assert.Equal("Q: Do we have a house? Where is it, and what is in it?\nA: A mansion in Mist\nwith a hot tub\n\nQ: Pets?\nYes, all of them", AiPrompt.Facts(faq));
        Assert.Equal("We love cats", AiPrompt.Facts("We love cats\n"));
    }

    private static System.Collections.Generic.List<MessageTemplate> FourSteps()
    {
        var scripts = DefaultScripts.Create();
        scripts.Add(new MessageTemplate { Title = "C", Text = "c", Step = 3 });
        scripts.Add(new MessageTemplate { Title = "D", Text = "d", Step = 4 });
        scripts.Add(new MessageTemplate { Title = "Extra", Text = "e" });
        scripts.ForEach(x => x.Id = x.Title);
        return scripts;
    }

    private static string Show(System.Collections.Generic.List<MessageTemplate> scripts) =>
        string.Join(" ", scripts.Select(x => $"{x.Title.Replace("Message ", "M").Replace("More ", "")}{x.Step}{(x.OnlyNew ? "!" : "")}"));

    [Fact]
    public void Steps_can_be_dragged_anywhere()
    {
        var scripts = FourSteps();
        MessageTemplate Get(string title) => scripts.Find(x => x.Title == title)!;
        Workflow.Move(scripts, Get("D"), 2);
        Assert.Equal("M11! M21! D2 Info3 C4 Extra0", Show(scripts));
        Workflow.Move(scripts, Get("Message 2"), 3);
        Assert.Equal("D1! Info2 M13 M23 C4 Extra0", Show(scripts));
        Workflow.Move(scripts, Get("Extra"), int.MaxValue);
        Assert.Equal("D1! Info2 M13 M23 C4 Extra5", Show(scripts));
        Workflow.Remove(scripts, Get("D"));
        Assert.Equal("Info1! M12 M22 C3 Extra4 D0", Show(scripts));
        Workflow.Split(scripts, Get("Message 1"));
        Assert.Equal("Info1! M22 M13 C4 Extra5 D0", Show(scripts));
        Workflow.Join(scripts, Get("C"), 2);
        Assert.Equal("Info1! M22 C2 M13 Extra4 D0", Show(scripts));
    }

    [Fact]
    public void Moving_steps_never_repeats_a_message()
    {
        var scripts = FourSteps();
        Opened("A A");
        history.RecordAttempt("A A@Odin", "More Info", "More Info");
        var record = history.Find("A A@Odin")!;
        Assert.Equal(3, Workflow.Next(record, scripts));

        // More Info is now the last step, and they already got it.
        Workflow.Move(scripts, scripts.Find(x => x.Title == "More Info")!, int.MaxValue);
        Assert.Equal(Workflow.Recruit, Workflow.Next(record, scripts));
    }

    [Fact]
    public void Renaming_keeps_history_and_scores()
    {
        Opened("A A");
        history.RenameScript("Message 1", "Hello");
        Assert.Equal(1, board.Scripts["Hello"].Sent);
        Assert.Equal(["Hello"], history.Find("A A@Odin")!.SentScripts);
        Assert.Equal("Hello 2", Workflow.UniqueTitle([new() { Title = "Hello" }], " Hello "));
    }

    [Fact]
    public void Old_step_numbers_become_sent_scripts()
    {
        var scripts = FourSteps();
        history.Record("A A@Odin", ContactStatus.Contacted, "", Now);
        var record = history.Find("A A@Odin")!;
        record.Step = 3;
        history.UpgradeSent(scripts);
        Assert.Equal(["C"], record.SentIds);
        Assert.Equal(4, Workflow.Next(record, scripts));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(12)]
    public void Search_progress_only_goes_up_and_ends_full(int fullSearches)
    {
        var plan = new SearchPlan();
        var last = 0.0;
        for (var i = 0; plan.Current != null; i++)
        {
            var promised = plan.Progress + plan.CurrentShare;
            plan.Complete(i < fullSearches ? SearchPlan.GameLimit : 5);
            Assert.True(plan.Progress > last && plan.Progress >= promised - 1e-9);
            last = plan.Progress;
        }

        Assert.Equal(1, last, 6);
    }
}

public class SoftWrapTests
{
    private static string Wrap(string text, int width = 10) => SoftWrap.Wrap(text, width, _ => 1);

    [Theory]
    [InlineData("short", "short")]
    [InlineData("one two three four", "one two \r\nthree four")]
    [InlineData("one\ntwo three four", "one\ntwo three \r\nfour")]
    [InlineData("abcdefghijklmno", "abcdefghij\r\nklmno")]
    [InlineData("a abcdefghijklmno b", "a \r\nabcdefghij\r\nklmno b")]
    [InlineData("0123456789 next", "0123456789 \r\nnext")]
    public void Wraps_at_spaces_and_cuts_long_words(string text, string shown)
    {
        Assert.Equal(shown, Wrap(text));
        Assert.Equal(text, SoftWrap.Unwrap(shown).Text);
    }

    [Fact]
    public void Any_text_survives_wrapping_and_every_line_fits()
    {
        var random = new Random(1);
        for (var n = 0; n < 3000; n++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(60)).Select(_ => new[] { "a", "b", " ", "\n", "\u00e9", "\U0001F389" }[random.Next(6)]));
            var width = random.Next(2, 12);
            var shown = Wrap(text, width);
            Assert.Equal(text, SoftWrap.Unwrap(shown).Text);
            Assert.All(shown.Split('\n'), line => Assert.True(line.TrimEnd('\r').TrimEnd(' ').Length <= width));
            for (var cursor = 0; cursor <= text.Length; cursor++)
            {
                var at = SoftWrap.ToShown(shown, cursor);
                Assert.Equal(cursor, SoftWrap.Unwrap(shown, at).Cursor);
                Assert.Equal(at, SoftWrap.Snap(shown, at));
            }
        }
    }

    [Fact]
    public void Keys_pass_over_a_break_as_if_it_was_not_there()
    {
        const string shown = "one two \r\nthree";
        Assert.Equal(10, SoftWrap.Snap(shown, 8)); // Right
        Assert.Equal(7, SoftWrap.Snap(shown, 9)); // Left or End
        Assert.Equal(("one twothree", 7), SoftWrap.Unwrap("one two \rthree", 9)); // Backspace at the start of the line
        Assert.Equal(("one twothree", 7), SoftWrap.Unwrap("one two\r\nthree", 7)); // Delete before the space
    }
}

public class AiExampleTests
{
    [Fact]
    public void Taught_answers_stay_and_edited_drafts_make_room()
    {
        System.Collections.Generic.List<AiExample> examples = [];
        AiExample.Add(examples, new() { Theirs = "House?", Yours = "Soon!", Taught = true });
        for (var i = 0; i < 20; i++)
            AiExample.Add(examples, new() { Theirs = $"q{i}", Yours = "a" });
        Assert.Equal(9, examples.Count);
        Assert.True(examples[0].Taught);

        // An edited draft does not replace a taught answer, but teaching again does.
        AiExample.Add(examples, new() { Theirs = "house?", Yours = "other" });
        Assert.Equal("Soon!", examples.Single(e => e.Theirs == "House?").Yours);
        AiExample.Add(examples, new() { Theirs = "house? ", Yours = "Mid January!", Taught = true });
        Assert.Equal(["Mid January!"], examples.Where(e => e.Taught).Select(e => e.Yours));
    }

    [Fact]
    public void Saved_types_keep_their_names()
    {
        Assert.Equal("Recruiter.AiExample", typeof(AiExample).FullName);
        Type[] others = [typeof(MessageTemplate), typeof(ContactRecord), typeof(ChatLine), typeof(QuickAnswer), typeof(Scoreboard)];
        Assert.All(others, t => Assert.Equal("Recruiter.Core", t.Namespace));
    }
}

public class WelcomeTests
{
    [Fact]
    public void Goes_to_company_chat_with_the_discord_from_the_faq()
    {
        var text = WelcomePost.Create("Q: Discord?\nA: Yes! https://discord.gg/AbC123x is ours.");
        Assert.EndsWith(": discord.gg/AbC123x", text);
        Assert.True(TellBuilder.TryBuild(text, "Tataru Taru", "Odin", out var line, out _, true));
        Assert.StartsWith("/fc Everyone say hi to Tataru!", line);
        Assert.DoesNotContain("Discord", WelcomePost.Create("no link"));
    }

    [Fact]
    public void A_script_with_the_same_name_stays_private()
    {
        Assert.False(WelcomePost.Is(new() { Id = "x", Title = SpecialScripts.Welcome }));
        Assert.Equal("Welcome 2", Workflow.UniqueTitle([], "Welcome"));
    }
}

public class DefaultOrderTests
{
    [Fact]
    public void Best_fit_comes_first_then_names_and_free_trials_last()
    {
        static Prospect P(string name, ProspectKind kind, PlayerActivity activity = PlayerActivity.Online, bool trial = false) =>
            new(name, "Odin", kind, "", "", "", activity) { IsTrial = trial, SharesLanguage = true };
        Prospect[] found =
        [
            P("Trial A", ProspectKind.NewAdventurer, trial: true), P("Afk B", ProspectKind.NewAdventurer, PlayerActivity.Afk),
            P("Returner C", ProspectKind.Returner), P("New D", ProspectKind.NewAdventurer), P("Busy E", ProspectKind.NewAdventurer, PlayerActivity.Busy),
            P("New B", ProspectKind.NewAdventurer),
        ];
        var sorted = ProspectSort.Sort(found, ProspectColumn.Score, true, _ => "", _ => "", p => ProspectScore.Of(p, "Odin"));
        Assert.Equal(["New B", "New D", "Returner C", "Busy E", "Afk B", "Trial A"], ProspectList.Prioritize(sorted, new ContactHistory([], new Scoreboard())).Select(p => p.Name));
    }
}

public class TalkingTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly ContactHistory history = new([], new Scoreboard());

    private bool Talking(string key, int days = 0) => history.IsTalking(key, Now.AddDays(days));

    [Fact]
    public void Starts_with_a_reply_or_an_invite_and_ends_by_itself()
    {
        foreach (var key in new[] { "A A@Odin", "B B@Odin", "C C@Odin" })
            history.Record(key, ContactStatus.Contacted, "hi", Now, "Short");
        Assert.Empty(history.Talking(Now));

        history.RecordReply("A A@Odin", "hi", Now);
        history.Record("B B@Odin", ContactStatus.Invited, "", Now);
        Assert.Equal(["A A@Odin", "B B@Odin"], history.Talking(Now).Order());

        // Someone who waits for an answer never disappears.
        Assert.True(Talking("A A@Odin", 30));
        history.RecordSent("A A@Odin", "hello", Now);
        Assert.True(Talking("A A@Odin", 6));
        Assert.False(Talking("A A@Odin", 8));
    }

    [Fact]
    public void Done_talking_lasts_until_they_write_again()
    {
        history.Record("A A@Odin", ContactStatus.Contacted, "hi", Now, "Short");
        history.RecordReply("A A@Odin", "hm", Now);
        history.CloseTalk("A A@Odin");
        Assert.False(Talking("A A@Odin"));
        Assert.Equal(0, history.WaitingCount);
        history.RecordReply("A A@Odin", "ok invite me", Now);
        Assert.True(Talking("A A@Odin"));
    }

    [Fact]
    public void An_invite_marks_them_and_keeps_them_in_the_conversations_until_they_join()
    {
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        history.CloseTalk("A A@Odin");
        Assert.True(history.MarkJoined("A A@Odin", Now));
        Assert.True(Talking("A A@Odin"));
        Assert.True(history.NeedsWelcome("A A@Odin", Now));
        history.SetDoNotContact("A A@Odin", true, Now);
        Assert.False(Talking("A A@Odin"));
    }

    [Fact]
    public void New_members_never_go_back_to_the_players()
    {
        Prospect[] results = [Prospect.FromKey("A A@Odin"), Prospect.FromKey("B B@Odin")];
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        history.MarkJoined("A A@Odin", Now);
        string Shown(int days) => string.Join(",", ProspectList.Build(results, _ => true, history, Now.AddDays(days)).Select(p => p.Name));

        Assert.Equal("A A,B B", Shown(0));
        Assert.Equal("B B", Shown(8));
        history.CloseTalk("A A@Odin");
        Assert.Equal("B B", Shown(0));
        history.RecordReply("A A@Odin", "where is the house?", Now);
        Assert.Equal("A A,B B", Shown(0));
    }

    [Fact]
    public void Longest_wait_comes_first_then_the_newest_conversation()
    {
        void Reply(string key, int hour, bool answered)
        {
            history.Record(key, ContactStatus.Contacted, "hi", Now, "Short");
            history.RecordReply(key, "hi", Now.AddHours(hour));
            if (answered)
                history.MarkAnswered(key);
        }

        Reply("Old Done@Odin", 1, true);
        Reply("New Done@Odin", 4, true);
        Reply("New Wait@Odin", 3, false);
        Reply("Old Wait@Odin", 2, false);
        var shown = ProspectList.ByConversation(ProspectList.Build([], _ => false, history, Now), history);
        Assert.Equal(["Old Wait", "New Wait", "New Done", "Old Done"], shown.Select(p => p.Name));
    }
}

public class InviteByHandTests
{
    [Theory]
    [InlineData("You invite Alex Sample to your free company.", "Alex Sample")]
    [InlineData("You invite Alex Sample to join your party.", null)]
    [InlineData("Cat Dee: You invite Alex Sample to your free company.", null)]
    [InlineData("Alex Sample invites you to a free company.", null)]
    public void Reads_who_was_invited(string line, string? expected) => Assert.Equal(expected, InvitePrompt.InvitedName(line));

    [Theory]
    [InlineData("Invite to Company", true)]
    [InlineData("\u0002 Invite to Company\u0003", true)]
    [InlineData("Invite to New Company", false)]
    [InlineData("View Company Profile", false)]
    [InlineData("", false)]
    public void Finds_the_menu_entry(string entry, bool expected) => Assert.Equal(expected, InvitePrompt.IsLabel(entry, "Invite to Company"));

    [Fact]
    public void Someone_who_was_contacted_can_join_without_a_known_invite()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var history = new ContactHistory([], new Scoreboard());
        history.Record("A A@Odin", ContactStatus.Contacted, "hi", now, "Short");
        history.Import([new SharedContact("B B@Odin", now, false)], now);
        Assert.Equal(["A A@Odin"], history.MayJoin);
        Assert.True(history.MarkJoined("A A@Odin", now));
        Assert.Empty(history.MayJoin);
    }

    [Fact]
    public void How_to_accept_fits_in_one_tell_for_any_name() => Assert.True(
        TellBuilder.TryBuild(SpecialScripts.HowToAcceptText, "Abcdefghijklmn Opqrs", "Zalera Longname", out _, out var error), error);
}
