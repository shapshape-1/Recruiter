using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Recruiter.Core;
using Recruiter.Game;

namespace Recruiter.Windows;

public sealed class MainWindow : Window
{
    private const int ReplyPreviewLength = 45;

    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly PlayerSearch search;
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly JoinTracker joins;
    private readonly NextUpPanel nextUp;
    private readonly WorkflowPanel workflow;
    private readonly ToolsWindow toolsWindow;
    private readonly Selection playerSelection = new();
    private readonly Selection talkSelection = new();
    private bool talking;
    private bool? openTab;

    // Text typed to each player but not sent yet, so it can never go to someone else.
    private readonly Dictionary<string, string> typed = [];

    // The player whose reply box has the cursor.
    private string? typingTo;
    private bool focusBox;

    // Stays listed while selected, or typing to a new player would hide them after the first tell.
    private string? typedTo;

    // The selected players on this tab, for the right-click menu.
    private List<Prospect> selectedPlayers = [];
    private ProspectColumn sortColumn = ProspectColumn.Score;
    private bool sortDescending = true;
    private float shownProgress;
    private Prospect? following;
    private bool hideContacted;
    private bool hideInCompany;
    private bool homeWorldOnly;
    private (string Key, DateTime Utc) shownChat;

    public MainWindow(Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender,
        CompanyInviter inviter, JoinTracker joins, NextUpPanel nextUp, WorkflowPanel workflow, ToolsWindow toolsWindow)
        : base("Recruiter###RecruiterMain")
    {
        this.config = config;
        this.history = history;
        this.search = search;
        this.sender = sender;
        this.inviter = inviter;
        this.joins = joins;
        this.nextUp = nextUp;
        this.workflow = workflow;
        workflow.Sent += players => Follow(players.Count == 1 ? players[0] : null);
        workflow.Skipped += () => Follow(null);
        nextUp.Messaged += Follow;
        this.toolsWindow = toolsWindow;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(860, 760),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    private Selection selection => talking ? talkSelection : playerSelection;

    private bool IsBusy => nextUp.IsBusy;

    private static string HomeWorld => Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty;

    // These start switched on every time the window opens, so they are not saved.
    public override void OnOpen()
    {
        hideContacted = hideInCompany = homeWorldOnly = true;
        if (history.WaitingCount > 0)
            openTab = true;
    }

    public void ShowPlayer(string key)
    {
        IsOpen = true;
        var isTalking = history.IsTalking(key, DateTime.UtcNow);
        openTab = isTalking;
        (isTalking ? talkSelection : playerSelection).SelectOnly(key);
    }

    public override void Draw()
    {
        if (!Plugin.PlayerState.IsLoaded)
        {
            ImGui.TextUnformatted("Log in to a character first.");
            return;
        }

        DrawSearchBar();
        var now = DateTime.UtcNow;
        var everyone = ProspectList.Build(search.Results, IsVisible, history, now);
        var talks = everyone.FindAll(p => history.IsTalking(p.Key, now));
        // Someone who answers or is answered while the user types changes tabs, so go along with them.
        if (typingTo != null && history.IsTalking(typingTo, now) != talking)
        {
            ShowPlayer(typingTo);
            focusBox = true;
        }

        typingTo = null;
        DrawTabs(everyone.Count - talks.Count, talks.Count);
        DrawFilters();
        ImGui.Separator();

        // Someone who just replied or was invited is on the other tab now.
        if (following != null && history.IsTalking(following.Key, now) != talking)
            following = null;

        var players = everyone.Except(talks);
        var sorted = ProspectSort.Sort(players, sortColumn, sortDescending,
            p => Describe(p).Label, p => history.Find(p.Key)?.LastReply ?? string.Empty,
            p => ProspectScore.Of(p, HomeWorld));
        var visible = talking ? ProspectList.ByConversation(talks, history) : ProspectList.Prioritize(sorted, history);
        var keys = visible.Select(p => p.Key).ToList();
        selection.Prune(keys);

        var chosen = selection.Count == 1 ? visible.Find(p => selection.Contains(p.Key)) : null;
        nextUp.Focus = chosen?.Key;
        nextUp.Draw();
        ImGui.Separator();
        // Stay with the player who was just messaged, so the conversation stays open, until someone needs an answer.
        var shown = following != null && nextUp.Player is { } next && history.IsWaiting(next.Key) ? next : following ?? nextUp.Player;
        var player = chosen ?? (selection.Count == 0 ? shown : null);
        selectedPlayers = visible.FindAll(p => selection.Contains(p.Key));
        workflow.Draw(player, talking ? null : selectedPlayers);

        // While talking, the conversation shows without selecting anyone.
        var reading = talking ? player : chosen;
        var chat = reading == null ? null : history.Find(reading.Key)?.Chat;
        if (chat?.Count == 0)
            chat = null;
        var footerHeight = ImGui.GetFrameHeightWithSpacing() + (chat == null ? 0 : ChatHeight + ImGui.GetStyle().ItemSpacing.Y)
                           + (reading == null ? 0 : ImGui.GetFrameHeightWithSpacing());
        DrawTable(visible, keys, footerHeight);
        if (reading != null && chat != null)
            DrawChat(reading, chat);
        if (reading != null)
            DrawBox(reading);
        DrawFooter();
    }

    private void DrawTabs(int playerCount, int talkCount)
    {
        using var tabs = ImRaii.TabBar("lists");
        if (!tabs)
            return;

        // Read once, so each request switches the tab only one time.
        var open = openTab;
        openTab = null;
        var clicked = talking;
        using (var tab = ImRaii.TabItem($"Players ({playerCount})###players", open == false ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            if (tab)
                clicked = false;
        }

        var waiting = history.WaitingCount;
        var label = waiting > 0 ? $"Talking ({talkCount}), {waiting} to answer" : $"Talking ({talkCount})";
        var flash = Theme.Lavender with { W = TabAlpha() };
        using (ImRaii.PushColor(ImGuiCol.Tab, flash, waiting > 0))
        using (ImRaii.PushColor(ImGuiCol.TabHovered, flash with { W = 0.85f }, waiting > 0))
        using (ImRaii.PushColor(ImGuiCol.TabActive, Theme.Lavender with { W = 0.5f }, waiting > 0))
        using (var tab = ImRaii.TabItem($"{label}###talking", open == true ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            if (tab)
                clicked = true;
        }

        if (clicked != talking)
            following = null;
        talking = nextUp.Talking = clicked;
    }

    /// <summary>Flashes the tab about once every two seconds, or keeps it lit when the glow is switched off.</summary>
    private float TabAlpha() =>
        config.ReplyGlow ? 0.42f + (0.3f * MathF.Sin((float)(ImGui.GetTime() * 3 % Math.Tau))) : 0.6f;

    private void Follow(Prospect? player)
    {
        following = player;
        selection.Clear();
    }

    private bool IsNew(string key) => !history.WasContacted(key);

    private bool IsVisible(Prospect p) =>
        !(hideContacted && history.WasContacted(p.Key) && !(p.Key == typedTo && playerSelection.Contains(p.Key)))
        && !(hideInCompany && p.CompanyTag.Length > 0)
        && !(homeWorldOnly && p.World != HomeWorld);

    private (string Label, Vector4 Color) Describe(Prospect player)
    {
        var record = history.Find(player.Key);
        if (talking && record is { Waiting: true })
            return ("Your turn", Theme.Lavender);
        if (record?.DoNotContact == true)
            return ("Do not contact", Theme.Red);
        if (record?.Shared == true && record.Script.Length == 0 && record.Status == ContactStatus.Contacted)
            return ("Yes (other officer)", Theme.Red);
        if (history.IsFollowUpDue(player.Key, DateTime.UtcNow))
            return ("Yes, follow up?", Theme.Amber);
        if (talking && record is { Status: ContactStatus.Contacted })
            return ("Their turn", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        return record?.Status switch
        {
            null => ("No", Theme.Green),
            ContactStatus.Joined => ("Joined!", Theme.Blue),
            ContactStatus.Contacted => (record.Script.Length > 0 ? $"Yes ({record.Script})" : "Yes", Theme.Red),
            ContactStatus.Invited => ("Invited", Theme.Blue),
            _ => ("Unconfirmed", Theme.Amber),
        };
    }

    private void DrawSearchStatus()
    {
        if (!search.IsRunning)
        {
            shownProgress = 0;
            ImGui.TextUnformatted(search.Status);
            return;
        }

        // Glides to the real value instead of jumping.
        shownProgress += (search.Progress - shownProgress) * Math.Min(1, ImGui.GetIO().DeltaTime * 4);
        using (ImRaii.PushColor(ImGuiCol.PlotHistogram, Theme.Blue with { W = 0.6f }))
            ImGui.ProgressBar(shownProgress, new Vector2(280 * ImGuiHelpers.GlobalScale, ImGui.GetFrameHeight()), $"{shownProgress * 100:0}%, {search.FoundCount} found so far");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(search.Status);
    }

    private void DrawSearchBar()
    {
        using (ImRaii.Disabled(IsBusy))
        {
            if (ImGui.Button("Find players", ImGuiHelpers.ScaledVector2(120, 0)))
            {
                selection.Clear();
                search.Start(false);
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(search.Results.Count == 0))
            {
                if (ImGui.Button("Refresh"))
                    search.Start(true);
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Search again, update who is online or AFK, and remove players who logged off.\nYour selection stays.");
        }

        ImGui.SameLine();
        if (search.IsRunning)
        {
            if (ImGui.Button("Stop search"))
                search.Cancel($"Search stopped. Showing the {search.Results.Count} players found so far.");
            ImGui.SameLine();
        }

        if (ImGui.Button("AI, answers and more"))
            toolsWindow.Toggle();
        ImGui.SameLine();
        DrawSearchStatus();

    }

    private void DrawFilters()
    {
        if (talking)
        {
            DrawGlowBox();
            ImGui.SameLine();
            ImGui.TextDisabled("Right-click a player to invite them to your FC or welcome them.");
            return;
        }

        ImGui.Checkbox("Hide contacted", ref hideContacted);
        ImGui.SameLine();
        ImGui.Checkbox("Hide players already in a Free Company", ref hideInCompany);
        ImGui.SameLine();
        ImGui.Checkbox("My home world only", ref homeWorldOnly);
        ImGui.SameLine();
        DrawGlowBox();
    }

    private void DrawGlowBox()
    {
        var glow = config.ReplyGlow;
        if (ImGui.Checkbox("Glow on replies", ref glow))
        {
            config.ReplyGlow = glow;
            config.Save();
        }
    }

    private void DrawTable(List<Prospect> visible, List<string> keys, float footerHeight)
    {
        // Fixed fit without Resizable keeps every column exactly as wide as its longest text.
        var flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner | ImGuiTableFlags.SizingFixedFit
                    | ImGuiTableFlags.NoSavedSettings; // Starts with the best Fit on top every time.
        if (!talking)
            flags |= ImGuiTableFlags.Sortable; // Conversations have their own order.
        // An open editor leaves less room, but never hide the list: the window scrolls instead.
        var height = Math.Max(ImGui.GetContentRegionAvail().Y - footerHeight, 140 * ImGuiHelpers.GlobalScale);
        using var table = ImRaii.Table(talking ? "conversations" : "prospectsByFit", 11, flags, new Vector2(0, height));
        if (!table)
            return;

        // The order must match ProspectColumn, which is how a clicked header is recognised.
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.NoSort);
        ImGui.TableSetupColumn("Fit", ImGuiTableColumnFlags.PreferSortDescending | ImGuiTableColumnFlags.DefaultSort);
        ImGui.TableSetupColumn(talking ? "Conversation" : "Reached out");
        ImGui.TableSetupColumn("Name");
        ImGui.TableSetupColumn("Reply");
        ImGui.TableSetupColumn("Status");
        ImGui.TableSetupColumn("Type");
        ImGui.TableSetupColumn("World");
        ImGui.TableSetupColumn("Job");
        ImGui.TableSetupColumn("Location");
        ImGui.TableSetupColumn("FC");
        ImGui.TableHeadersRow();
        ReadSort();

        for (var i = 0; i < visible.Count; i++)
        {
            var player = visible[i];
            using var id = ImRaii.PushId(player.Key);
            var record = history.Find(player.Key);
            var (label, color) = Describe(player);
            var textColor = player.IsTrial ? Theme.Red : ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
            var isAfk = player.Activity == PlayerActivity.Afk;

            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(
                record?.Waiting == true ? Theme.Lavender with { W = ReplyAlpha() } : player.IsTrial ? Theme.Red with { W = 0.22f } : isAfk ? Theme.Yellow with { W = 0.25f } : color with { W = 0.18f }));

            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{i + 1}", selection.Contains(player.Key), ImGuiSelectableFlags.SpanAllColumns))
            {
                var io = ImGui.GetIO();
                selection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl, IsNew);
            }

            if (record != null && ImGui.IsItemHovered())
                DrawContactTooltip(record);
            DrawRowMenu(player, record);

            ImGui.TableNextColumn();
            ImGui.TextColored(textColor, $"{ProspectScore.Of(player, HomeWorld)}");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(ProspectScore.Explain(player, HomeWorld));

            ImGui.TableNextColumn();
            ImGui.TextColored(color, label);
            ImGui.TableNextColumn();
            ImGui.TextColored(textColor, player.Name);
            ImGui.TableNextColumn();
            DrawReply(record);
            ImGui.TableNextColumn();
            ImGui.TextColored(player.Activity switch
            {
                PlayerActivity.Afk => Theme.Yellow,
                PlayerActivity.Busy => Theme.Amber,
                _ => Theme.Green,
            }, isAfk ? "** AFK **" : player.ActivityText);
            ImGui.TableNextColumn();
            ImGui.TextColored(textColor, player.KindText);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.World);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Job);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Location);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.CompanyTag);
        }
    }

    private void ReadSort()
    {
        var specs = ImGui.TableGetSortSpecs();
        if (specs.IsNull || !specs.SpecsDirty || specs.SpecsCount == 0)
            return;
        sortColumn = (ProspectColumn)specs.Specs.ColumnIndex;
        sortDescending = specs.Specs.SortDirection == ImGuiSortDirection.Descending;
        specs.SpecsDirty = false;
    }

    /// <summary>A slow, faint glow of about five seconds, or a steady color when switched off.</summary>
    private float ReplyAlpha() =>
        config.ReplyGlow ? 0.28f + (0.08f * MathF.Sin((float)(ImGui.GetTime() * 1.25 % Math.Tau))) : 0.28f;

    private static void DrawReply(ContactRecord? record)
    {
        if (record == null || record.LastReply.Length == 0)
            return;

        var reply = record.LastReply;
        var preview = reply.Length > ReplyPreviewLength ? $"{reply[..ReplyPreviewLength]}..." : reply;
        var (hint, color) = record.Tone switch
        {
            ReplyTone.Yes => ("[Yes?] ", Theme.Green),
            ReplyTone.No => ("[No?] ", Theme.Red),
            ReplyTone.Interested => ("[Next step] ", Theme.Green),
            ReplyTone.Question => ("[Question] ", Theme.Blue),
            _ => (string.Empty, Theme.Lavender),
        };
        if (record.Waiting)
            ImGui.TextColored(color, hint + preview);
        else
            ImGui.TextDisabled(preview);
    }

    private static void DrawContactTooltip(ContactRecord record)
    {
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(DescribeContact(record));
        if (record.LastReply.Length > 0)
            ImGui.TextUnformatted($"\nReplied {record.LastReplyUtc?.ToLocalTime():g}:\n{record.LastReply}");
    }

    private static string DescribeContact(ContactRecord record)
    {
        var when = record.LastContactUtc.ToLocalTime().ToString("g");
        return record.Status switch
        {
            ContactStatus.Contacted => $"Contacted {when}",
            ContactStatus.Joined => $"Joined your Free Company {record.JoinedUtc?.ToLocalTime():g}",
            ContactStatus.Invited => $"Invited to your Free Company {when}",
            _ => $"Tried {when}, but the game did not show the message going out.\nThey may be busy, offline or in a duty. Right-click to allow another try.",
        };
    }

    private void DrawRowMenu(Prospect player, ContactRecord? record)
    {
        using var popup = ImRaii.ContextPopupItem("menu");
        if (!popup)
            return;

        DrawInviteItems(player, record);
        ImGui.Separator();
        if (workflow.DrawReplyItem(player))
            ShowPlayer(player.Key);
        workflow.DrawPlayerItems(player, selection.Count > 1 && selection.Contains(player.Key) ? selectedPlayers : [player]);
        ImGui.Separator();
        if (record != null && history.IsTalking(player.Key, DateTime.UtcNow) && ImGui.MenuItem("Done talking"))
        {
            history.CloseTalk(player.Key);
            config.Save();
        }

        if ((record == null || record.Status == ContactStatus.Unconfirmed) && ImGui.MenuItem("Mark as contacted"))
        {
            history.Record(player.Key, ContactStatus.Contacted, string.Empty, DateTime.UtcNow);
            config.Save();
        }

        if (record?.Waiting == true && ImGui.MenuItem("Mark reply as answered"))
        {
            history.MarkAnswered(player.Key);
            config.Save();
        }

        if (record is { Status: not ContactStatus.Joined } && ImGui.MenuItem("Mark as joined"))
        {
            // Also for invites the plugin did not see being accepted.
            joins.MarkJoined(player.Key);
        }

        var blocked = record?.DoNotContact == true;
        if (ImGui.MenuItem(blocked ? "Allow contact again" : "Do not contact"))
        {
            history.SetDoNotContact(player.Key, !blocked, DateTime.UtcNow);
            config.Save();
        }

        if (record != null && !blocked && ImGui.MenuItem("Mark as not contacted"))
        {
            history.Forget(player.Key);
            config.Save();
        }
    }

    private void DrawInviteItems(Prospect player, ContactRecord? record)
    {
        var problem = IsBusy ? "wait until the current search or message is done"
            : record?.DoNotContact == true ? "marked do not contact"
            : record?.Status == ContactStatus.Joined ? "already joined"
            : player.IsTrial ? "free trial players cannot join"
            : player.World != HomeWorld ? $"they are from {player.World}"
            : string.Empty;
        var invite = record?.Status == ContactStatus.Invited ? "Invite to FC again" : "Invite to FC";
        if (ImGui.MenuItem(problem.Length > 0 ? $"{invite} ({problem})" : invite, string.Empty, false, problem.Length == 0))
        {
            // Marks them as invited by itself, once the game has sent the invite.
            inviter.ClearStatus();
            inviter.Start(player);
            Follow(player);
        }

        var invited = record?.Status is ContactStatus.Invited or ContactStatus.Joined;
        problem = !invited ? "not invited yet"
            : IsBusy ? "wait until the current search or message is done"
            : record!.DoNotContact ? "marked do not contact"
            : config.WelcomeText.Trim().Length == 0 ? "the message is empty"
            : string.Empty;
        var welcome = record?.SentScripts.Contains(SpecialScripts.Welcome) == true ? "Welcome in FC chat again" : "Welcome in FC chat";
        if (ImGui.MenuItem(problem.Length > 0 ? $"{welcome} ({problem})" : welcome, string.Empty, false, problem.Length == 0))
        {
            // Welcoming someone means they are in, even when the game's announcement was missed.
            history.MarkJoined(player.Key, DateTime.UtcNow);
            config.Save();
            inviter.ClearStatus();
            sender.Send([player], new MessageTemplate { Title = SpecialScripts.Welcome, Text = config.WelcomeText });
            Follow(player);
        }

        using var edit = ImRaii.Menu("Edit messages");
        if (!edit)
            return;
        foreach (var script in config.Messages)
        {
            if (ImGui.MenuItem($"{script.Title}###edit{script.Id}"))
                workflow.Edit(script.Id);
        }

        if (ImGui.MenuItem("+ New message"))
            workflow.Add();
        ImGui.Separator();
        if (ImGui.MenuItem("Invite message"))
            workflow.Edit(SpecialScripts.Recruit);
        if (ImGui.MenuItem(SpecialScripts.HowToAccept))
            workflow.Edit(SpecialScripts.HowToAccept);
        if (ImGui.MenuItem(SpecialScripts.FollowUp))
            workflow.Edit(SpecialScripts.FollowUp);
        if (ImGui.MenuItem("Welcome message"))
            workflow.Edit(SpecialScripts.Welcome);
    }

    private static float ChatHeight => ImGui.GetTextLineHeightWithSpacing() * 7;

    /// <summary>The tells to and from the one selected player.</summary>
    private void DrawChat(Prospect player, List<ChatLine> chat)
    {
        using var child = ImRaii.Child("chat", new Vector2(0, ChatHeight), true);
        if (!child)
            return;

        using var wrap = ImRaii.TextWrapPos(0f);
        foreach (var line in chat)
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, line.FromThem ? Theme.Lavender : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            ImGui.TextUnformatted($"[{line.Utc.ToLocalTime():t}] {(line.FromThem ? player.Name : "You")}: {line.Text}");
        }

        // Jump to the newest line when another player is selected or a new tell arrives.
        var newest = (player.Key, chat[^1].Utc);
        if (newest != shownChat)
            ImGui.SetScrollHereY(1f);
        shownChat = newest;
    }

    /// <summary>Lets the user type to one player without leaving the window.</summary>
    private void DrawBox(Prospect player)
    {
        using var id = ImRaii.PushId($"box{player.Key}");
        var text = typed.GetValueOrDefault(player.Key, string.Empty);
        ImGui.SetNextItemWidth(-(110 * ImGuiHelpers.GlobalScale));
        if (focusBox)
            ImGui.SetKeyboardFocusHere();
        focusBox = false;
        var enter = ImGui.InputTextWithHint("##typed", $"Type to {player.Name} and press Enter", ref text, TellBuilder.MaxBytes, ImGuiInputTextFlags.EnterReturnsTrue);
        if (ImGui.IsItemActive())
        {
            // Stay with this player while typing, even when someone else replies.
            typingTo = player.Key;
            if (!selection.Contains(player.Key) || selection.Count != 1)
                selection.SelectOnly(player.Key);
        }

        typed[player.Key] = text;
        ImGui.SameLine();
        using (ImRaii.Disabled(inviter.IsRunning || text.Trim().Length == 0))
        {
            if (!ImGui.Button("Send", new Vector2(-1, 0)) && !enter)
                return;
        }

        if (inviter.IsRunning || text.Trim().Length == 0)
            return;
        inviter.ClearStatus();
        if (sender.SendTyped(player, text))
        {
            typed.Remove(player.Key);
            typedTo = player.Key;
        }

        selection.SelectOnly(player.Key);
        focusBox = true;
    }

    private void DrawFooter()
    {
        if (sender.IsSending || inviter.IsRunning)
        {
            if (ImGui.Button("Stop"))
            {
                inviter.Stop("Stopped. No invite was sent.");
                sender.Stop("Stopped.");
            }

            ImGui.SameLine();
        }

        DrawStatus();
    }

    private void DrawStatus()
    {
        if (sender.IsSending)
            ImGui.TextUnformatted(sender.Status);
        else if (inviter.Status.Length > 0)
            ImGui.TextUnformatted(inviter.Status);
        else if (sender.Status.Length > 0)
            ImGui.TextUnformatted(sender.Status);
        else
            ImGui.TextDisabled("Right-click a player to message or invite them. Shift+click or Ctrl+click to select several first.");
    }
}
