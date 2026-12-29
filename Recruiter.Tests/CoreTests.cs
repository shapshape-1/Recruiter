using System;
using System.Collections.Generic;
using System.Linq;
using Recruiter.Core;
using Xunit;

namespace Recruiter.Tests;

public class SelectionTests
{
    private static readonly string[] Rows = Enumerable.Range(0, 30).Select(i => $"P{i}").ToArray();
    private readonly Selection selection = new();

    private void Click(int row, bool shift = false, bool ctrl = false) =>
        selection.Click(Rows, Rows[row], shift, ctrl);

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
    public void Selected_rows_that_disappear_are_dropped()
    {
        Click(2);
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
    public void Refresh_adds_players_and_never_removes_any()
    {
        Prospect[] before =
        [
            Prospect.FromKey("A A@Odin") with { Activity = PlayerActivity.Online, LastSeenUtc = Now.AddHours(-2) },
            Prospect.FromKey("B B@Odin") with { Activity = PlayerActivity.Online, LastSeenUtc = Now.AddHours(-2) },
        ];
        var found = new[] { before[1] with { Activity = PlayerActivity.Afk, LastSeenUtc = Now }, Prospect.FromKey("C C@Odin") }.ToDictionary(p => p.Key);

        var list = ProspectList.Merge(before, found, Now);
        Assert.Equal(["A A", "B B", "C C"], list.Select(p => p.Name));
        Assert.Equal([PlayerActivity.Unknown, PlayerActivity.Afk], list.Take(2).Select(p => p.Activity));
        Assert.Equal("Seen 2h ago", list[0].StatusText(Now));

        // A search that was cut short does not show who is offline.
        Assert.Equal(PlayerActivity.Online, ProspectList.Merge(before, found, Now.AddHours(-3))[0].Activity);
    }

    [Fact]
    public void The_saved_list_comes_back_without_old_players()
    {
        var recent = new Prospect("A A", "Odin", ProspectKind.NewAdventurer, "CNJ", "Old Gridania", "NOIR", PlayerActivity.Online)
            { SharesLanguage = true, LastSeenUtc = Now.AddDays(-13) };
        var old = Prospect.FromKey("B B@Odin") with { LastSeenUtc = Now.AddDays(-15) };
        Assert.Equal([recent with { Activity = PlayerActivity.Unknown }], SavedPlayers.Read(SavedPlayers.Write([recent, recent, old]), Now));
        Assert.Empty(SavedPlayers.Read("[null, {}]", Now));
    }

    [Fact]
    public void The_database_never_loses_anyone_and_keeps_the_latest_details()
    {
        var old = Prospect.FromKey("A A@Odin") with { Job = "CNJ", LastSeenUtc = Now.AddDays(-100) };
        var database = new PlayerDatabase([old]);
        Assert.True(database.Add([old with { Job = "WHM", LastSeenUtc = Now, Activity = PlayerActivity.Online }]));
        Assert.False(database.Add([old]));
        database.Add([Prospect.FromKey("B B@Odin") with { LastSeenUtc = Now.AddDays(-50) }]);

        var loaded = new PlayerDatabase(SavedPlayers.ReadAll(SavedPlayers.Write(database.Players)));
        Assert.Equal(["A A", "B B"], loaded.Players.Select(p => p.Name));
        var player = loaded.Players.First();
        Assert.Equal(("WHM", Now, Now.AddDays(-100), PlayerActivity.Unknown), (player.Job, player.LastSeenUtc, player.FirstSeenUtc, player.Activity));
    }

    [Fact]
    public void Someone_in_a_conversation_keeps_their_saved_free_trial()
    {
        var history = new ContactHistory([], new Scoreboard());
        foreach (var key in new[] { "Trial T@Odin", "Unknown U@Odin", "Paid P@Odin" })
        {
            history.Record(key, ContactStatus.Contacted, "hello", Now, "Short");
            history.RecordReply(key, "hi", Now);
        }

        Prospect Seen(string key, bool trial) => Prospect.FromKey(key) with { Kind = ProspectKind.NewAdventurer, IsTrial = trial, LastSeenUtc = Now };
        var saved = SavedPlayers.Write([Seen("Trial T@Odin", true), Seen("Paid P@Odin", false)]);
        var database = new PlayerDatabase(SavedPlayers.ReadAll(saved));

        string Shown(IEnumerable<Prospect> players) => string.Join(",", players.OrderBy(p => p.Name).Select(p => $"{p.Name}:{p.TrialText}"));
        const string expected = "Paid P:No,Trial T:Yes,Unknown U:?";
        Assert.Equal(expected, Shown(ProspectList.Build([], _ => true, history, Now, database.Get)));
        Assert.Equal(expected, Shown(ProspectList.Find([], history, " ", database.Get)));
    }

    [Fact]
    public void A_message_to_one_person_goes_before_the_rest_of_a_batch()
    {
        var history = Contacted("Bye A@Odin");
        var queue = new SendQueue();
        Tell To(string name, string script, bool first = false, bool onlyNew = false) =>
            new(Prospect.FromKey($"{name}@Odin"), "", script, "") { First = first, OnlyNew = onlyNew };
        foreach (var name in new[] { "A A", "Bye A", "B B", "C C", "D D" })
            queue.Add(To(name, "Intro"));
        queue.Add(To("A A", "Other intro", onlyNew: true));
        Assert.True(queue.Has("B B@Odin", "Intro"));
        queue.Add(To("X X", "", first: true));
        queue.Add(To("Bye A", SpecialScripts.Goodbye, first: true));
        queue.AddInvite(To("C C", SpecialScripts.Recruit, first: true));

        // Marked right after the goodbye was chosen, which must still go out. Others who are marked get nothing.
        history.SetDoNotContact("Bye A@Odin", true, Now);
        history.SetDoNotContact("D D@Odin", true, Now);
        history.Record("A A@Odin", ContactStatus.Contacted, "", Now);
        var sent = new List<string>();
        while (queue.Next(history) is { } next)
            sent.Add($"{next.Player.Name}: {next.Script}");
        Assert.Equal([$"C C: {SpecialScripts.Recruit}", "X X: ", $"Bye A: {SpecialScripts.Goodbye}", "A A: Intro", "B B: Intro"], sent);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void People_who_cannot_join_are_blocked_without_counting_as_contacted()
    {
        var blocks = new Dictionary<string, bool>();
        var history = new ContactHistory([], new Scoreboard(), blocks);
        history.Record("Member A@Odin", ContactStatus.Invited, "", Now);
        Prospect[] found =
        [
            Prospect.FromKey("Free A@Odin"), Prospect.FromKey("Far A@Shiva"),
            Prospect.FromKey("Taken A@Odin") with { CompanyTag = "FC" }, Prospect.FromKey("Member A@Odin") with { CompanyTag = "NOIR" },
        ];
        Assert.Equal(0, history.BlockUnavailable(found, string.Empty));
        Assert.Equal(2, history.BlockUnavailable(found, "Odin"));
        Assert.Equal([false, true, true, false], found.Select(p => history.IsDoNotContact(p.Key)));
        Assert.False(history.WasContacted("Taken A@Odin"));
        Assert.Equal((1, 0), (history.Totals().Contacted, history.Totals().DoNotContact));

        // On a free trial, until they buy the game.
        var trial = Prospect.FromKey("Trial A@Odin") with { IsTrial = true };
        Assert.Equal(1, history.BlockUnavailable([trial], "Odin"));
        Assert.True(history.IsDoNotContact(trial.Key));
        Assert.Equal(1, history.BlockUnavailable([trial with { IsTrial = false }], "Odin"));
        Assert.False(history.IsDoNotContact(trial.Key));

        // They left their Free Company, and later joined another one.
        history.SetDoNotContact("Said No@Odin", true, Now);
        Assert.Equal(1, history.BlockUnavailable([Prospect.FromKey("Taken A@Odin"), Prospect.FromKey("Said No@Odin")], "Odin"));
        Assert.False(history.IsDoNotContact("Taken A@Odin"));
        Assert.True(history.IsDoNotContact("Said No@Odin"));
        Assert.Equal(1, history.BlockUnavailable(found, "Odin"));

        // Allowed by hand: new again, and the next search leaves them alone.
        history.SetDoNotContact("Taken A@Odin", false, Now);
        Assert.Equal(0, history.BlockUnavailable(found, "Odin"));
        Assert.False(history.IsDoNotContact("Taken A@Odin"));
        Assert.False(history.WasContacted("Taken A@Odin"));
        Assert.Equal(1, history.BlockedAutomatically);
        Assert.True(new ContactHistory([], new Scoreboard(), blocks).IsDoNotContact("Far A@Shiva"));
    }

    [Fact]
    public void The_database_shows_contacted_players_too_and_finds_words_in_chats()
    {
        var history = Contacted("A A@Odin", "C C@Odin");
        history.RecordReply("C C@Odin", "Maybe next Tuesday", Now);
        var found = Prospect.FromKey("A A@Odin") with { LastSeenUtc = Now };
        var database = new PlayerDatabase([found]);
        var all = database.All([found with { Activity = PlayerActivity.Afk }], history);
        Assert.Equal(["A A", "C C"], all.Select(p => p.Name));
        Assert.Equal(PlayerActivity.Afk, all[0].Activity);
        Assert.Equal(2, database.Count(history));

        Assert.Equal(["C C"], all.Where(p => PlayerDatabase.Matches(p, history.Find(p.Key), " tuesday ")).Select(p => p.Name));
        Assert.Equal(["C C", "A A"], PlayerDatabase.Sort(all, DatabaseColumn.Lines, true, history, _ => "").Select(p => p.Name));
        Assert.Equal(["A A", "C C"], PlayerDatabase.Sort(all, DatabaseColumn.LastSeen, true, history, _ => "").Select(p => p.Name));

        // Forgetting someone no search ever found keeps their name.
        database.Add([all[1]]);
        history.Forget("C C@Odin");
        Assert.Equal(2, database.All([], history).Count);
    }

    [Fact]
    public void Players_who_may_be_offline_are_below_those_who_are_around()
    {
        Prospect[] players = [Prospect.FromKey("A A@Odin"), Prospect.FromKey("B B@Odin") with { Activity = PlayerActivity.Online }];
        Assert.Equal(["B B", "A A"], ProspectList.Prioritize(players, Contacted()).Select(p => p.Name));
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
    public void Quiet_world_needs_one_search()
    {
        Assert.Equal(["every zone Both 1-100"], Run(new SearchPlan(), (plan, _) => plan.Complete(120)));
    }

    [Fact]
    public void Looks_for_a_missing_kind_alone()
    {
        var steps = Run(new SearchPlan(), (plan, step) => plan.Complete(7, kinds: step.Kind == ProspectKind.Both ? ProspectKind.NewAdventurer : step.Kind));
        Assert.Equal(["every zone Both 1-100", "every zone Returner 1-100"], steps);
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
            var hits = world.Where(p => step.Kind.HasFlag(p.Kind) && p.Level >= step.MinLevel && p.Level <= step.MaxLevel
                && (step.Jobs & (1ul << p.Job)) != 0).Take(SearchPlan.GameLimit).ToList();
            found.UnionWith(hits.Select(h => h.Id));
            plan.Complete(hits.Count, kinds: hits.Aggregate(ProspectKind.None, (kinds, p) => kinds | p.Kind));
        }

        Assert.Equal(world.Count, found.Count);
        Assert.False(plan.Incomplete);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(40, true)]
    [InlineData(47, false)]
    [InlineData(200, false)]
    public void Waits_longer_after_a_full_page(int returned, bool expected) => Assert.Equal(expected, SearchPlan.MayHaveMore(returned));

    private static System.Collections.Generic.List<string> Run(SearchPlan plan, Action<SearchPlan, SearchStep> complete)
    {
        var steps = new System.Collections.Generic.List<string>();
        for (var last = 0.0; plan.Current is { } step; last = plan.Progress)
        {
            steps.Add($"{step.Place} {step.Kind} {step.MinLevel}-{step.MaxLevel}");
            complete(plan, step);
            Assert.True(plan.Progress > last);
        }

        Assert.Equal(1, plan.Progress, 5);
        Assert.False(plan.Incomplete);
        return steps;
    }

    private static readonly SearchArea[] TwoAreas =
    [
        new("La Noscea", [new("Limsa Lominsa", 500), new("La Noscea", 502), new("The Wolves' Den", 501)]),
        new("The Northern Empty", [new("Old Sharlayan", 3744)]),
    ];

    private static bool HasOthers(SearchStep step) => step.Area?.Zones.Count > 1;

    [Fact]
    public void Looks_everywhere_first_and_then_in_each_area()
    {
        var steps = Run(new SearchPlan(TwoAreas), (plan, step) => plan.Complete(5, othersSeen: HasOthers(step)));
        Assert.Equal(
        [
            "every zone Both 1-100", "La Noscea Both 1-100", "Old Sharlayan Both 1-100",
        ], steps);
    }

    [Fact]
    public void Splits_a_full_area_into_zones_before_levels()
    {
        var steps = Run(new SearchPlan(TwoAreas), (plan, step) => plan.Complete(
            step.Area?.Zones.Count == 3 || (step.Place == "Limsa Lominsa" && step.MaxLevel - step.MinLevel == 99) ? SearchPlan.GameLimit : 5,
            othersSeen: HasOthers(step)));
        Assert.Equal(
        [
            "La Noscea Both 1-100", "Limsa Lominsa Both 1-100", "Limsa Lominsa Both 1-50", "Limsa Lominsa Both 51-100",
            "La Noscea Both 1-100", "Old Sharlayan Both 1-100",
        ], steps.Skip(1));
    }

    [Fact]
    public void Searches_the_other_zones_alone_when_nobody_was_seen_in_one()
    {
        var steps = Run(new SearchPlan(TwoAreas), (plan, _) => plan.Complete(5));
        Assert.Equal(["La Noscea Both 1-100", "Old Sharlayan Both 1-100", "The Wolves' Den Both 1-100", "La Noscea Both 1-100"], steps.Skip(1));
    }

    [Fact]
    public void Searches_each_kind_alone_when_the_game_does_not_look_for_both()
    {
        // The game only answers searches for one kind.
        var steps = Run(new SearchPlan(TwoAreas), (plan, step) =>
            plan.Complete(step.Kind == ProspectKind.Both ? 0 : 5, kinds: step.Kind, othersSeen: HasOthers(step)));
        Assert.Equal(
        [
            "every zone NewAdventurer 1-100", "every zone Returner 1-100",
            "La Noscea NewAdventurer 1-100", "La Noscea Returner 1-100", "Old Sharlayan NewAdventurer 1-100", "Old Sharlayan Returner 1-100",
        ], steps.Skip(1));
    }

    [Fact]
    public void Keeps_looking_for_both_when_a_kind_is_just_not_online()
    {
        var steps = Run(new SearchPlan(TwoAreas), (plan, step) =>
            plan.Complete(step.Kind == ProspectKind.Returner ? 0 : 5, kinds: ProspectKind.NewAdventurer, othersSeen: HasOthers(step)));
        Assert.Equal(["every zone Returner 1-100", "La Noscea Both 1-100", "Old Sharlayan Both 1-100"], steps.Skip(1));
    }

    [Fact]
    public void Skips_the_areas_when_nobody_is_found_anywhere()
    {
        var plan = new SearchPlan(TwoAreas);

        // Both kinds together, and then each alone.
        for (var i = 0; i < 3; i++)
            plan.Complete(0);
        Assert.Null(plan.Current);
        Assert.Equal(1, plan.Progress);
    }

    [Fact]
    public void Remembers_the_latest_deep_searches()
    {
        var results = new System.Collections.Generic.List<DeepSearchResult>();
        Assert.Equal("", DeepSearchResult.Describe(results));
        for (var i = 1; i <= 7; i++)
            DeepSearchResult.Add(results, new DeepSearchResult { Utc = new DateTime(2026, 1, i, 0, 0, 0, DateTimeKind.Utc), Found = 100, Missed = i });
        Assert.Contains("7 deep searches so far. The quick search missed 28 people in total, or about 4 each time.", DeepSearchResult.Total(results));
        var lines = DeepSearchResult.Describe(results).Split('\n');
        Assert.Equal(6, lines.Length);
        Assert.EndsWith(": 7 of 100", lines[1]);
        for (var i = 0; i < DeepSearchResult.Keep; i++)
            DeepSearchResult.Add(results, new DeepSearchResult());
        Assert.Equal(DeepSearchResult.Keep, results.Count);
        Assert.Contains("not been worth", DeepSearchResult.Total(results));
    }

    [Fact]
    public void Waits_less_for_empty_searches_when_the_game_answers_fast()
    {
        var pace = new SearchPace();
        Assert.Equal(SearchPace.Longest, pace.EmptyAfter);
        pace.Answered(TimeSpan.FromSeconds(0.3));
        Assert.Equal(SearchPace.Shortest, pace.EmptyAfter);
        pace.Answered(TimeSpan.FromSeconds(1.5));
        pace.Answered(TimeSpan.FromSeconds(0.3));
        Assert.Equal(TimeSpan.FromSeconds(4.5), pace.EmptyAfter);
        pace.Answered(TimeSpan.FromSeconds(4));
        Assert.Equal(SearchPace.Longest, pace.EmptyAfter);
    }

    [Fact]
    public void Ends_a_search_when_the_game_says_so()
    {
        static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
        var pace = new SearchPace();

        // Without a signal it waits, longest after a full page.
        Assert.False(pace.IsDone(7, S(2), S(1), null));
        Assert.True(pace.IsDone(7, S(3), S(1.5), null));
        Assert.False(pace.IsDone(20, S(3), S(1.5), null));
        Assert.True(pace.IsDone(20, S(1), S(0.3), S(0.3)));
        Assert.True(pace.IsDone(0, S(0.5), S(0.5), S(0.3)));

        Assert.False(pace.ShouldRetry(0, true));
        Assert.Equal(S(0.4), pace.Pause);

        // The game skipped one, so it is done again once, and the pauses stay longer.
        Assert.True(pace.ShouldRetry(0, false));
        Assert.Equal(S(2), pace.Pause);
        Assert.True(pace.EmptyAfter * 2 + pace.Pause <= S(10));

        // This signal may be from the search before.
        Assert.False(pace.IsDone(0, S(0.5), S(0.5), S(0.3)));
        Assert.True(pace.IsDone(3, S(0.5), S(0.3), S(0.3)));
        Assert.False(pace.ShouldRetry(0, false));
        Assert.False(pace.ShouldRetry(3, true));
        Assert.Equal(S(1.5), pace.Pause);
    }

    [Fact]
    public void Never_repeats_empty_searches_when_the_game_only_signals_players()
    {
        var pace = new SearchPace();
        Assert.False(pace.ShouldRetry(5, true));
        Assert.False(pace.ShouldRetry(0, false));
        Assert.False(pace.ShouldRetry(0, false));
    }

    [Fact]
    public void Says_when_a_search_was_cut_off()
    {
        var plan = new SearchPlan();
        plan.Complete(40, true);
        Assert.Null(plan.Current);
        Assert.True(plan.Incomplete);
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

    public WorkflowTests()
    {
        history = new ContactHistory([], board);
    }

    private static Prospect Player(string name) =>
        new(name, "Odin", ProspectKind.NewAdventurer, "WHM", "Gridania", "", PlayerActivity.Online) { SharesLanguage = true };

    private void Opened(string name, double hoursAgo = 1)
    {
        history.Record($"{name}@Odin", ContactStatus.Contacted, "", Now.AddHours(-hoursAgo), "Message 1");
        history.RecordAttempt($"{name}@Odin", "Message 1", "Message 1");
    }

    [Fact]
    public void Nudges_once_after_a_day_of_silence()
    {
        Opened("Early E", 23);
        Opened("Quiet Q", 25);
        Assert.False(history.IsFollowUpDue("Early E@Odin", Now));
        Assert.True(history.IsFollowUpDue("Quiet Q@Odin", Now));
        history.RecordAttempt("Quiet Q@Odin", SpecialScripts.FollowUp);
        Assert.False(history.IsFollowUpDue("Quiet Q@Odin", Now));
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

        Assert.Single(ProspectList.Build([], _ => false, history, Now));
        Assert.True(history.NeedsWelcome("A A@Odin", Now));
        history.RecordAttempt("A A@Odin", SpecialScripts.Welcome);
        Assert.False(history.NeedsWelcome("A A@Odin", Now));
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
    public void The_scoreboard_shows_only_opening_messages()
    {
        board.CountSent("Message 1", 5);
        board.CountSent("More Info", 5);
        board.CountSent(SpecialScripts.Recruit, 5);
        Assert.Equal([("Message 1", 1), ("Message 2", 0)], board.Openings(DefaultScripts.Create()).Select(o => (o.Title, o.Stats.Sent)));
    }

    [Fact]
    public void The_total_adds_up_the_opening_messages_only()
    {
        board.CountSent("Message 1", 5);
        board.CountSent("Message 2", 5);
        board.CountSent("More Info", 5);
        board.CountReply("Message 1", 5);
        board.CountJoin("Message 2");
        var total = board.OpeningTotal(DefaultScripts.Create());
        Assert.Equal((2, 1, 1), (total.Sent, total.Replies, total.Joins));
    }

    [Fact]
    public void The_forecast_follows_the_join_rate_and_waits_for_enough_messages()
    {
        var soFar = new ScriptStats { Sent = 410, Joins = 21 };
        Assert.Equal((5, 2, 8), JoinForecast.For(soFar, 100));
        Assert.Equal((20, 13, 28), JoinForecast.For(soFar, 400));
        Assert.Contains("1 in every 20 people", JoinForecast.Describe(soFar));

        Assert.Null(JoinForecast.For(new ScriptStats { Sent = JoinForecast.MinimumSent - 1, Joins = 5 }, 100));
        Assert.Null(JoinForecast.For(new ScriptStats { Sent = 100 }, 100));
        Assert.Contains("once someone joins", JoinForecast.Describe(new ScriptStats { Sent = 100 }));
        Assert.Equal((100, 100, 100), JoinForecast.For(new ScriptStats { Sent = 60, Joins = 60 }, 100));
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
    public void The_ai_gets_the_next_message()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "do you have a house?", Now);
        var record = history.Find("A A@Odin")!;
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

    [Theory]
    [InlineData("whats an fc?", "What is an FC?")]
    [InlineData("no notification here", "How to accept")]
    [InlineData("lol my cat is on the keyboard", "Anything else")]
    [InlineData("do you have a house?", "Anything else")] // The house answer has no text yet.
    public void Recommends_a_saved_answer_without_the_ai(string reply, string expected)
    {
        Opened("A A");
        history.RecordReply("A A@Odin", reply, Now);
        Assert.Equal(expected, Recommended.For(history.Find("A A@Odin")!, QuickAnswer.Defaults())!.Answer!.Title);
        Assert.Null(Recommended.For(history.Find("A A@Odin")!, []));
    }

    [Fact]
    public void An_ai_draft_is_offered_until_something_newer_arrives()
    {
        Opened("A A");
        history.RecordReply("A A@Odin", "hmm tell me about the house", Now);
        var record = history.Find("A A@Odin")!;
        (record.Draft, record.Meaning) = ("Come see it!", ReplyTone.Question);
        Assert.Equal(new Recommended("Come see it!", null), Recommended.For(record, QuickAnswer.Defaults()));

        // The AI understands what the word lists do not.
        record.Meaning = ReplyTone.Yes;
        Assert.Equal(ReplyTone.Yes, record.Tone);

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

    [Fact]
    public void Moving_steps_never_repeats_a_message()
    {
        var scripts = FourSteps();
        Opened("A A");
        history.RecordAttempt("A A@Odin", "More Info", "More Info");
        var record = history.Find("A A@Odin")!;
        Assert.Equal(3, Workflow.Next(record, scripts));

        // More Info is now the last step, and they already got it.
        scripts.Find(x => x.Title == "More Info")!.Step = 9;
        Workflow.Tidy(scripts);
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
    public void Do_not_contact_players_stay_off_the_conversations()
    {
        System.Collections.Generic.Dictionary<string, ContactRecord> saved = [];
        var own = new ContactHistory(saved, new Scoreboard());
        own.Record("A A@Odin", ContactStatus.Contacted, "hi", Now, "Short");
        own.RecordReply("A A@Odin", "no", Now);
        own.SetDoNotContact("A A@Odin", true, Now);
        own.RecordReply("A A@Odin", "thanks", Now);
        Assert.False(own.IsTalking("A A@Odin", Now));
        Assert.Equal(0, own.WaitingCount);
        Assert.Equal("thanks", own.Find("A A@Odin")!.LastReply);

        // Saved by an older version while it still waited for an answer.
        saved["A A@Odin"].Waiting = true;
        own = new ContactHistory(saved, new Scoreboard());
        Assert.False(own.IsTalking("A A@Odin", Now));

        own.SetDoNotContact("A A@Odin", false, Now);
        Assert.True(own.IsTalking("A A@Odin", Now));
    }

    [Fact]
    public void The_welcome_ends_the_conversation_until_they_write_again()
    {
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        Assert.True(Talking("A A@Odin"));
        history.RecordReply("A A@Odin", "how do I accept?", Now);
        history.Record("A A@Odin", ContactStatus.Invited, "", Now);
        Assert.True(Talking("A A@Odin"));
        Assert.Equal(0, history.WaitingCount);

        Assert.True(history.MarkJoined("A A@Odin", Now));
        Assert.True(Talking("A A@Odin"));
        Assert.Equal(["A A@Odin"], history.ToWelcome(Now));
        history.RecordAttempt("A A@Odin", SpecialScripts.Welcome);
        Assert.False(Talking("A A@Odin"));
        Assert.Empty(history.ToWelcome(Now));
        history.RecordReply("A A@Odin", "thanks!", Now);
        Assert.True(Talking("A A@Odin"));
        history.MarkAnswered("A A@Odin");
        Assert.False(Talking("A A@Odin"));
    }

    [Fact]
    public void Totals_say_where_everyone_is_now()
    {
        history.Record("A A@Odin", ContactStatus.Contacted, "hi", Now);
        history.Record("B B@Odin", ContactStatus.Invited, "", Now);
        history.MarkRecruited("C C@Odin", Now);
        history.SetDoNotContact("D D@Odin", true, Now);
        history.Import([new SharedContact("E E@Odin", Now, false)], Now);
        Assert.Equal((4, 1, 1, 1), history.Totals());
        Assert.True(history.IsSettled("B B@Odin") && history.IsSettled("C C@Odin"));
        Assert.False(history.IsSettled("A A@Odin") || history.IsSettled("X X@Odin"));
    }

    [Fact]
    public void Recruited_players_are_done_until_they_write()
    {
        history.Record("A A@Odin", ContactStatus.Contacted, "hi", Now, "Short");
        history.RecordReply("A A@Odin", "sure", Now);
        history.SetDoNotContact("A A@Odin", true, Now);
        history.MarkRecruited("A A@Odin", Now);
        Assert.True(history.IsRecruited("A A@Odin"));
        Assert.False(history.IsDoNotContact("A A@Odin"));
        Assert.False(history.NeedsWelcome("A A@Odin", Now));
        Assert.False(Talking("A A@Odin"));
        history.RecordReply("A A@Odin", "where is the house?", Now);
        Assert.True(Talking("A A@Odin"));

        // Someone who was never contacted, and a member noticed by the game who then gets a welcome.
        history.MarkRecruited("B B@Odin", Now);
        Assert.True(history.IsRecruited("B B@Odin"));
        history.Record("C C@Odin", ContactStatus.Invited, "", Now);
        history.MarkJoined("C C@Odin", Now);
        Assert.Equal(["C C@Odin"], history.ToWelcome(Now));
        history.RecordAttempt("C C@Odin", SpecialScripts.Welcome);
        Assert.Empty(history.ToWelcome(Now));
    }

    [Fact]
    public void Finds_anyone_by_part_of_their_name()
    {
        Prospect[] results = [Prospect.FromKey("Lulu Moon@Odin"), Prospect.FromKey("Ann Bee@Odin")];
        history.Record("Lulu Moon@Odin", ContactStatus.Contacted, "hi", Now);
        history.Record("Big Lulu@Odin", ContactStatus.Contacted, "hi", Now);
        history.SetDoNotContact("Big Lulu@Odin", true, Now);
        Assert.Equal(["Lulu Moon", "Big Lulu"], ProspectList.Find(results, history, " lULU ").Select(p => p.Name));
        Assert.Empty(ProspectList.Find(results, history, "odin"));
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
        history.SkipWelcome("A A@Odin");
        Assert.Equal("B B", Shown(0));
        history.RecordReply("A A@Odin", "where is the house?", Now);
        Assert.Equal("A A,B B", Shown(0));
    }

    [Fact]
    public void Quiet_players_who_can_still_join_are_followed_up_with_last()
    {
        foreach (var key in new[] { "Quiet Q@Odin", "Closed C@Odin", "Talk T@Odin" })
            history.Record(key, ContactStatus.Contacted, "hi", Now.AddDays(-2), "Short");
        history.CloseTalk("Closed C@Odin");
        history.RecordReply("Talk T@Odin", "hi", Now.AddDays(-1));
        history.MarkAnswered("Talk T@Odin");
        var quiet = Prospect.FromKey("Quiet Q@Odin") with { Activity = PlayerActivity.Online };
        bool Due(Prospect p) => ProspectList.IsFollowUp(p, history, Now);

        Assert.True(Due(quiet));
        Assert.False(Due(quiet with { CompanyTag = "ABC" }));
        Assert.False(Due(quiet with { IsTrial = true }));
        Assert.False(Due(quiet with { Activity = PlayerActivity.Unknown }));
        Assert.False(Due(Prospect.FromKey("Closed C@Odin") with { Activity = PlayerActivity.Online }));
        Assert.False(Due(Prospect.FromKey("Talk T@Odin") with { Activity = PlayerActivity.Online }));
        Assert.Equal(["Talk T", "Quiet Q"], ProspectList.ByConversation([quiet, Prospect.FromKey("Talk T@Odin")], history, Now).Select(p => p.Name));

        // Someone who is not online is not listed for this.
        Assert.Equal(["Talk T"], ProspectList.Build([], _ => true, history, Now).Select(p => p.Name));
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
        var shown = ProspectList.ByConversation(ProspectList.Build([], _ => false, history, Now), history, Now);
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

public class GuideTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, 0, 0, 0, 0, 0, "Searching")]
    [InlineData(false, 0, 0, 0, 0, 0, "Press Find players")]
    [InlineData(false, 9, 5, 0, 0, 0, "Click a player")]
    [InlineData(false, 9, 0, 0, 0, 0, "Nobody new")]
    [InlineData(false, 9, 5, 1, 0, 0, "1 person is waiting")]
    [InlineData(false, 9, 5, 2, 0, 0, "2 people are waiting")]
    [InlineData(false, 9, 5, 2, 1, 1, "Right-click them and choose Send Short Intro")]
    [InlineData(false, 9, 5, 0, 3, 2, "Right-click any of them and choose Send Short Intro")]
    [InlineData(false, 9, 5, 0, 3, 0, "You already contacted them")]
    public void Players_tab_says_what_to_do_next(bool searching, int found, int fresh, int waiting, int picked, int pickedFresh, string start) =>
        Assert.StartsWith(start, Guide.Players("Short Intro", searching, found, fresh, waiting, (picked, pickedFresh)));

    [Fact]
    public void A_conversation_says_what_to_do_next()
    {
        const string key = "Cat Dee@Odin";
        var history = new ContactHistory([], new Scoreboard());
        string Next(bool followUp = false) =>
            Guide.Conversation("Cat Dee", history.Find(key), history.NeedsWelcome(key, Now), followUp);

        history.Record(key, ContactStatus.Contacted, "hi", Now, "Short");
        Assert.StartsWith("Nothing to do", Next());
        Assert.Contains("Follow-up", Next(true));
        history.RecordReply(key, "no thanks", Now);
        Assert.Contains("Polite goodbye", Next());
        history.RecordReply(key, "what level do I need?", Now);
        Assert.Contains("Recommended response", Next());
        history.RecordReply(key, "yes please", Now);
        Assert.Contains("Invite to FC", Next());
        history.Record(key, ContactStatus.Invited, "sent", Now, "Recruit");
        Assert.Contains("How to accept", Next());
        Assert.True(history.MarkJoined(key, Now));
        Assert.Contains("Welcome in FC chat", Next());
    }

    [Fact]
    public void Talking_says_what_to_do_when_no_conversation_is_open()
    {
        Assert.StartsWith("Nobody here yet", Guide.Talking(0, 0));
        Assert.StartsWith("Click a name", Guide.Talking(3, 0));
        Assert.StartsWith("Right-click any", Guide.Talking(3, 2));
    }
}

public class AiQuizTests
{
    [Fact]
    public void Leaves_the_answer_empty_when_the_facts_do_not_cover_it()
    {
        const string json = """
            {"questions":[
            {"question":"do you have a house?","known":true,"reply":"We do {first}!\nCome see it :)"},
            {"question":"any savage statics?","known":false,"reply":"Sure, lots!"},
            {"question":" ","known":true,"reply":"x"}]}
            """;
        Assert.Equal([new QuizCard("do you have a house?", "We do {first}! Come see it :)"), new QuizCard("any savage statics?", "")], AiQuiz.Parse(json));
    }

    [Fact]
    public void Asks_for_new_questions_only()
    {
        Assert.DoesNotContain("Do not ask these again", AiQuiz.Request([]));
        var text = AiQuiz.Request(["House?", "house? ", "Discord?"]);
        Assert.EndsWith("- House?\n- Discord?", text);
        Assert.Contains($"Write {AiQuiz.Count} different questions", text);
    }
}
