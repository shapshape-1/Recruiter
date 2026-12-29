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

public sealed partial class MainWindow : Window
{
    private enum ListTab
    {
        Players,
        Talking,
        Database,
    }

    private const int ReplyPreviewLength = 45;
    private const string ResetPopup = "Reset your list?###resetList";

    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly PlayerSearch search;
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly AiDrafter ai;
    private readonly MessagePanel messages;
    private readonly ToolsWindow toolsWindow;
    private readonly Selection playerSelection = new();
    private readonly Selection talkSelection = new();
    private ListTab shownTab;
    private ListTab? openTab;

    // Text typed to each player but not sent yet, so it can never go to someone else.
    private readonly Dictionary<string, string> typed = [];

    // What was put in the box for each player, and the reply it is for, to learn from what the user makes of it.
    private readonly Dictionary<string, (Recommended Offer, string Shown, string Theirs, bool Picked)> offered = [];

    // The player whose box gets the AI's reply as soon as it is written.
    private string? wanted;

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

    // A new number makes a new table, which starts sorted by Fit again.
    private int tableNumber;
    private Prospect? following;
    private bool hideContacted;
    private string find = string.Empty;
    private bool hideInCompany;
    private bool homeWorldOnly;
    private (string Key, DateTime Utc) shownChat;

    public MainWindow(Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender,
        CompanyInviter inviter, AiDrafter ai, MessagePanel messages, ToolsWindow toolsWindow, GuideWindow guide)
        : base("Recruiter###RecruiterMain")
    {
        this.config = config;
        this.history = history;
        this.search = search;
        this.sender = sender;
        this.inviter = inviter;
        this.ai = ai;
        this.messages = messages;
        messages.Sent += players => Follow(players.Count == 1 ? players[0] : null);
        this.toolsWindow = toolsWindow;
        this.guide = guide;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(860, 760),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    private readonly GuideWindow guide;

    private bool talking => shownTab == ListTab.Talking;

    private bool browsing => shownTab == ListTab.Database;

    private Selection selection => shownTab switch
    {
        ListTab.Talking => talkSelection,
        ListTab.Database => databaseSelection,
        _ => playerSelection,
    };

    private bool IsBusy => messages.IsBusy;

    private static string HomeWorld => Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty;

    // These start switched on every time the window opens, so they are not saved.
    public override void OnOpen()
    {
        hideContacted = hideInCompany = homeWorldOnly = true;
        find = string.Empty;
        SortByFit();
        search.BlockUnavailable();
        if (history.WaitingCount > 0)
            openTab = ListTab.Talking;

        // Once, so nobody has to find the button first.
        if (config.GuideShown)
            return;
        guide.IsOpen = config.GuideShown = true;
        config.Save();
    }

    private void SortByFit()
    {
        tableNumber++;
        (sortColumn, sortDescending) = (ProspectColumn.Score, true);
    }

    private void ShowPlayer(string key)
    {
        IsOpen = true;

        // Everyone is here, so there is no need to go anywhere else.
        if (browsing)
        {
            databaseSelection.SelectOnly(key);
            return;
        }

        var isTalking = history.IsTalking(key, DateTime.UtcNow) || search.Results.Exists(p => p.Key == key && IsFollowUp(p));
        openTab = isTalking ? ListTab.Talking : ListTab.Players;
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
        var everyone = ProspectList.Build(search.Results, p => IsVisible(p) || IsFollowUp(p), history, now);
        var talks = everyone.FindAll(p => history.IsTalking(p.Key, now) || IsFollowUp(p));

        // Someone who answers while the user types changes tabs, so go along with them.
        if (typingTo != null && shownTab == ListTab.Players && talks.Exists(p => p.Key == typingTo))
        {
            ShowPlayer(typingTo);
            focusBox = true;
        }

        typingTo = null;
        DrawTabs(everyone.Count - talks.Count, talks.Count, talks.Count(IsFollowUp));
        if (browsing)
            DrawDatabaseFilters();
        else
            DrawFilters();
        ImGui.Separator();

        // Someone who just replied or was invited is on the other tab now.
        if (following != null && talks.Exists(p => p.Key == following.Key) != talking)
            following = null;

        var visible = shownTab switch
        {
            ListTab.Talking => ProspectList.ByConversation(talks, history, now),
            ListTab.Database => Database(now),
            _ => SortedPlayers(everyone.Except(talks)),
        };
        var keys = visible.Select(p => p.Key).ToList();
        selection.Prune(keys);

        var chosen = selection.Count == 1 ? visible.Find(p => selection.Contains(p.Key)) : null;
        selectedPlayers = visible.FindAll(p => selection.Contains(p.Key));
        messages.Draw();

        // Stay with the player who was just messaged, until someone needs an answer.
        var next = talking ? visible.Find(p => history.IsWaiting(p.Key)) : null;
        var player = chosen ?? (selection.Count == 0 ? next ?? following : null);

        // While talking, the conversation shows without selecting anyone.
        var reading = talking ? player : chosen;
        DrawWelcome(now);
        DrawNext(visible, reading);
        var chat = reading == null ? null : history.Find(reading.Key)?.Chat;
        if (chat?.Count == 0)
            chat = null;
        var showDetails = browsing && reading != null;
        var footerHeight = ImGui.GetFrameHeightWithSpacing() + (showDetails ? DetailsHeight + ImGui.GetStyle().ItemSpacing.Y : 0) + (chat == null ? 0 : ChatHeight + ImGui.GetStyle().ItemSpacing.Y)
                           + (reading == null ? 0 : BoxHeight + ImGui.GetTextLineHeight() + (ImGui.GetStyle().ItemSpacing.Y * 2));
        if (browsing)
            DrawDatabaseTable(visible, keys, footerHeight);
        else
            DrawTable(visible, keys, footerHeight);
        if (showDetails)
            DrawDetails(reading!);
        if (reading != null && chat != null)
            DrawChat(reading, chat);
        if (reading != null)
            DrawBox(reading);
        DrawFooter();
    }

    private List<Prospect> SortedPlayers(IEnumerable<Prospect> shown)
    {
        var players = find.Trim().Length > 0 ? ProspectList.Find(search.Results, history, find) : shown;
        var sorted = ProspectSort.Sort(players, sortColumn, sortDescending,
            p => Describe(p).Label, p => history.Find(p.Key)?.LastReply ?? string.Empty,
            p => ProspectScore.Of(p, HomeWorld));
        return ProspectList.Prioritize(sorted, history);
    }

    /// <summary>Always says what to do now, so nobody has to know the steps.</summary>
    private void DrawNext(List<Prospect> visible, Prospect? reading)
    {
        bool IsFresh(Prospect p) => !p.IsTrial && !history.WasContacted(p.Key) && !history.IsDoNotContact(p.Key);
        var text = browsing ? Guide.Database(visible.Count, selectedPlayers.Count)
            : !talking && find.Trim().Length > 0 && !selectedPlayers.Exists(IsFresh) ? Guide.Finding(find, visible.Count)
            : !talking
            ? Guide.Players(config.Messages.Find(m => m.OnlyNew && m.Text.Trim().Length > 0)?.Title ?? string.Empty, search.IsRunning,
                search.Results.Count, visible.Count(IsFresh), history.WaitingCount, (selectedPlayers.Count, selectedPlayers.Count(IsFresh)))
            : reading != null
                ? Guide.Conversation(reading.Name, history.Find(reading.Key), history.NeedsWelcome(reading.Key, DateTime.UtcNow), IsFollowUp(reading))
                : Guide.Talking(visible.Count, selectedPlayers.Count);
        ImGui.TextColored(Theme.Blue, "Next:");
        ImGui.SameLine();
        ImGui.TextWrapped(text);
    }

    /// <summary>The last step for a new member, on both tabs. Only shown when there is one.</summary>
    private void DrawWelcome(DateTime now)
    {
        if (config.WelcomeText.Trim().Length == 0 || history.ToWelcome(now).FirstOrDefault() is not { } key)
            return;
        var player = Prospect.FromKey(key);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Blue, $"{player.Name} joined your FC!");
        ImGui.SameLine();
        using (ImRaii.Disabled(messages.IsSending))
        {
            if (ImGui.Button("Welcome in FC chat"))
                Welcome(player);
            Explain(Guide.Welcome);
        }

        ImGui.SameLine();
        if (ImGui.Button("Skip"))
            Change([player], p => history.SkipWelcome(p.Key));
        Explain("Takes them off this line without posting anything.");
    }

    private void Welcome(Prospect player)
    {
        // Welcoming someone means they are in, even when the game's announcement was missed.
        history.MarkJoined(player.Key, DateTime.UtcNow);
        config.Save();
        inviter.ClearStatus();
        sender.Send([player], new MessageTemplate { Title = SpecialScripts.Welcome, Text = config.WelcomeText });
        Follow(player);
    }

    /// <summary>Says what the menu item above does, also while it is greyed out.</summary>
    private static void Explain(string text)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(text);
    }

    /// <summary>A menu item with an explanation.</summary>
    private static bool Item(string label, string help, bool enabled = true)
    {
        var clicked = ImGui.MenuItem(label, string.Empty, false, enabled);
        Explain(help);
        return clicked;
    }

    private void DrawTabs(int playerCount, int talkCount, int followUps)
    {
        using var tabs = ImRaii.TabBar("lists");
        if (!tabs)
            return;

        // Read once, so each request switches the tab only one time.
        var open = openTab;
        openTab = null;
        var clicked = shownTab;
        using (var tab = ImRaii.TabItem($"Players ({playerCount})###players", open == ListTab.Players ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            if (tab)
                clicked = ListTab.Players;
        }

        var waiting = history.WaitingCount;
        var label = $"Talking ({talkCount})";
        if (waiting > 0)
            label += $", {waiting} to answer";
        if (followUps > 0)
            label += $", {followUps} to follow up";
        var flash = Theme.Lavender with { W = TabAlpha() };
        using (ImRaii.PushColor(ImGuiCol.Tab, flash, waiting > 0))
        using (ImRaii.PushColor(ImGuiCol.TabHovered, flash with { W = 0.85f }, waiting > 0))
        using (ImRaii.PushColor(ImGuiCol.TabActive, Theme.Lavender with { W = 0.5f }, waiting > 0))
        using (var tab = ImRaii.TabItem($"{label}###talking", open == ListTab.Talking ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
        {
            if (tab)
                clicked = ListTab.Talking;
        }

        using (var tab = ImRaii.TabItem($"Database ({search.Database.Count(history)})###database"))
        {
            if (tab)
                clicked = ListTab.Database;
        }

        if (clicked != shownTab)
            following = null;
        shownTab = clicked;
    }

    /// <summary>Flashes the tab about once every two seconds, or keeps it lit when the glow is switched off.</summary>
    private float TabAlpha() =>
        config.ReplyGlow ? 0.42f + (0.3f * MathF.Sin((float)(ImGui.GetTime() * 3 % Math.Tau))) : 0.6f;

    private void Follow(Prospect? player)
    {
        following = player;

        // Here the conversation stays open for as long as someone is selected.
        if (browsing && player != null)
            selection.SelectOnly(player.Key);
        else
            selection.Clear();
    }

    private bool IsVisible(Prospect p) =>
        !(hideContacted && p.IsTrial)
        && !(hideContacted && history.WasContacted(p.Key) && !(p.Key == typedTo && playerSelection.Contains(p.Key)))
        && !(hideInCompany && p.CompanyTag.Length > 0)
        && !(homeWorldOnly && p.World != HomeWorld);

    /// <summary>These are on the Talking tab, whatever the filters hide. Emptying the message turns it off.</summary>
    private bool IsFollowUp(Prospect p) =>
        config.FollowUpText.Trim().Length > 0 && ProspectList.IsFollowUp(p, history, DateTime.UtcNow);

    private (string Label, Vector4 Color) Describe(Prospect player)
    {
        var record = history.Find(player.Key);
        if (record is { Waiting: true })
            return ("Your turn", Theme.Lavender);
        if (history.IsBlockedAutomatically(player.Key))
            return (player.World != HomeWorld ? "Do not contact (other world)"
                : player.IsTrial ? "Do not contact (free trial)" : "Do not contact (in an FC)", Theme.Red);
        if (record?.DoNotContact == true)
            return ("Do not contact", Theme.Red);
        if (record?.Shared == true && record.Script.Length == 0 && record.Status == ContactStatus.Contacted)
            return ("Yes (other officer)", Theme.Red);
        if (history.NeedsWelcome(player.Key, DateTime.UtcNow))
            return ("Joined! Welcome them", Theme.Blue);
        if (history.IsFollowUpDue(player.Key, DateTime.UtcNow))
            return (talking ? "Follow up?" : "Yes, follow up?", Theme.Amber);
        if (talking && record is { Status: ContactStatus.Contacted })
            return ("Their turn", ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        return record?.Status switch
        {
            null => ("No", Theme.Green),
            ContactStatus.Joined => ("Recruited", Theme.Blue),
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
            ImGui.TextWrapped(search.Status);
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
                if (search.Results.Count == 0)
                    StartNewList();
                else
                    ImGui.OpenPopup(ResetPopup);
            }

            Explain(Guide.FindPlayers);

            ImGui.SameLine();
            using (ImRaii.Disabled(search.Results.Count == 0))
            {
                if (ImGui.Button("Refresh"))
                {
                    SortByFit();
                    search.Start(SearchMode.Refresh);
                }

                Explain(Guide.Refresh);
                ImGui.SameLine();
                if (ImGui.Button("Deep search"))
                {
                    SortByFit();
                    search.Start(SearchMode.Deep);
                }

                var results = DeepSearchResult.Describe(config.DeepSearches);
                Explain(results.Length > 0 ? $"{Guide.DeepSearch}\n\n{results}" : Guide.DeepSearch);
            }
        }

        DrawResetPopup();
        ImGui.SameLine();
        if (search.IsRunning)
        {
            if (ImGui.Button("Stop search"))
                search.Cancel($"Search stopped. {search.Results.Count} players on your list.");
            Explain(Guide.StopSearch);
            ImGui.SameLine();
        }

        if (ImGui.Button("AI, answers and more"))
            toolsWindow.Toggle();
        Explain(Guide.Tools);
        ImGui.SameLine();
        if (ImGui.Button("How to use"))
            guide.Toggle();
        Explain(Guide.HowToUse);
        DrawSearchStatus();

    }

    private void StartNewList()
    {
        playerSelection.Clear();
        SortByFit();
        search.Start(SearchMode.NewList);
    }

    /// <summary>Asks before a new list replaces the saved one.</summary>
    private void DrawResetPopup()
    {
        using var popup = ImRaii.PopupModal(ResetPopup, ImGuiWindowFlags.AlwaysAutoResize);
        if (!popup)
            return;
        ImGui.TextUnformatted($"You have {search.Results.Count} players on your list. This removes them and starts a new list.\n"
            + "Your messages, conversations and who you contacted are kept, and everyone stays on the Database tab.\n\nTo keep this list and add more people to it, press Cancel and then Refresh.");
        ImGui.Spacing();
        using (ImRaii.Disabled(IsBusy))
        {
            if (ImGui.Button("Reset list"))
            {
                StartNewList();
                ImGui.CloseCurrentPopup();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            ImGui.CloseCurrentPopup();
    }

    private void DrawFilters()
    {
        if (talking)
        {
            DrawGlowBox();
            return;
        }

        ImGui.SetNextItemWidth(260 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##find", "Find someone by name", ref find, 40);
        Explain(Guide.FindByName);
        if (find.Length > 0)
        {
            ImGui.SameLine();
            if (ImGui.Button("Clear"))
                find = string.Empty;
        }

        ImGui.Checkbox("Hide contacted and free trial", ref hideContacted);
        Explain(Guide.HideContacted);
        ImGui.SameLine();
        ImGui.Checkbox("Hide players already in a Free Company", ref hideInCompany);
        Explain(Guide.HideInCompany);
        ImGui.SameLine();
        ImGui.Checkbox("My home world only", ref homeWorldOnly);
        Explain(Guide.HomeWorldOnly);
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

        Explain(Guide.Glow);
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
        using var table = ImRaii.Table(talking ? "conversations" : $"players{tableNumber}", 11, flags, new Vector2(0, height));
        if (!table)
            return;

        // The order must match ProspectColumn, which is how a clicked header is recognised.
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.NoSort);
        ImGui.TableSetupColumn("Fit", ImGuiTableColumnFlags.PreferSortDescending | ImGuiTableColumnFlags.DefaultSort);
        ImGui.TableSetupColumn(talking ? "Conversation" : "Reached out");
        ImGui.TableSetupColumn("Name");
        // Switched off instead of left out on Players, so the order stays the same on both tabs.
        ImGui.TableSetupColumn("Reply", talking ? ImGuiTableColumnFlags.None : ImGuiTableColumnFlags.Disabled);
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
                selection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl);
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
                PlayerActivity.Unknown => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled],
                _ => Theme.Green,
            }, isAfk ? "** AFK **" : player.StatusText(DateTime.UtcNow));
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
            _ => $"You tried to message them {when}, but it may not have arrived.\nThey could be offline, busy or in a duty.\n\nTo try again, right-click them, choose More, then Mark as not contacted.",
        };
    }

    private void DrawRowMenu(Prospect player, ContactRecord? record)
    {
        using var popup = ImRaii.ContextPopupItem("menu");
        if (!popup)
            return;

        // Like in other lists: a right-click outside the selection is about that player alone.
        if (!selection.Contains(player.Key))
            selection.SelectOnly(player.Key);
        if (selection.Count > 1)
        {
            DrawGroupMenu(selectedPlayers);
            return;
        }

        DrawInviteItems(player, record);
        ImGui.Separator();
        DrawAnswerItems(player, record);
        messages.DrawItems([player]);
        DrawEditMenu();
        ImGui.Separator();

        // The two ways it can end. Also for members who wrote again or were marked do not contact.
        var blocked = history.IsDoNotContact(player.Key);
        var isTalking = history.IsTalking(player.Key, DateTime.UtcNow);
        if ((!history.IsRecruited(player.Key) || blocked || isTalking) && Item("Mark as recruited", Guide.MarkJoined))
            Change([player], p => history.MarkRecruited(p.Key, DateTime.UtcNow));
        if (Item(blocked ? "Allow contact again" : "Do not contact", blocked ? Guide.AllowContact : Guide.DoNotContact))
            Change([player], p => history.SetDoNotContact(p.Key, !blocked, DateTime.UtcNow));

        using var more = ImRaii.Menu("More");
        if (!more)
            return;
        if ((isTalking || IsFollowUp(player)) && Item("Done talking", Guide.DoneTalking))
            Change([player], p => history.CloseTalk(p.Key));
        if (record?.Waiting == true && Item("Mark reply as answered", Guide.MarkAnswered))
            Change([player], p => history.MarkAnswered(p.Key));
        if ((record == null || record.Status == ContactStatus.Unconfirmed) && Item("Mark as contacted", Guide.MarkContacted))
            Change([player], MarkContacted);
        if (record != null && !blocked && Item("Mark as not contacted", Guide.Forget))
            Change([player], Forget);
    }

    /// <summary>The menu for several selected players. Each item is for all of them.</summary>
    private void DrawGroupMenu(List<Prospect> players)
    {
        if (players.Count == 0)
            return;
        ImGui.TextDisabled($"{players.Count} players selected");
        ImGui.Separator();
        messages.DrawItems(players);
        DrawEditMenu();
        ImGui.Separator();
        var now = DateTime.UtcNow;
        var recruits = players.FindAll(p => !history.IsRecruited(p.Key) || history.IsDoNotContact(p.Key) || history.IsTalking(p.Key, now));
        if (recruits.Count > 0 && Item($"Mark as recruited ({recruits.Count})", Guide.MarkJoined))
            Change(recruits, p => history.MarkRecruited(p.Key, now));
        var allowed = players.FindAll(p => !history.IsDoNotContact(p.Key));
        if (allowed.Count > 0 && Item($"Do not contact ({allowed.Count})", Guide.DoNotContact))
            Change(allowed, p => history.SetDoNotContact(p.Key, true, now));
        var blocked = players.FindAll(p => history.IsDoNotContact(p.Key));
        if (blocked.Count > 0 && Item($"Allow contact again ({blocked.Count})", Guide.AllowContact))
            Change(blocked, p => history.SetDoNotContact(p.Key, false, now));
        using (var more = ImRaii.Menu("More"))
        {
            if (more)
                DrawGroupMore(players, allowed, now);
        }

        ImGui.TextDisabled("To invite someone, select only that person.");
    }

    private void DrawGroupMore(List<Prospect> players, List<Prospect> allowed, DateTime now)
    {
        var open = players.FindAll(p => history.IsTalking(p.Key, now) || IsFollowUp(p));
        if (open.Count > 0 && Item($"Done talking ({open.Count})", Guide.DoneTalking))
            Change(open, p => history.CloseTalk(p.Key));
        var fresh = players.FindAll(p => history.Find(p.Key) is null or { Status: ContactStatus.Unconfirmed });
        if (fresh.Count > 0 && Item($"Mark as contacted ({fresh.Count})", Guide.MarkContacted))
            Change(fresh, MarkContacted);
        var known = allowed.FindAll(p => history.Find(p.Key) != null);
        if (known.Count > 0 && Item($"Mark as not contacted ({known.Count})", Guide.Forget))
            Change(known, Forget);
    }

    private void Change(List<Prospect> players, Action<Prospect> action)
    {
        players.ForEach(action);
        config.Save();
    }

    /// <summary>Someone only known from the history has to be saved first, or they would leave the database too.</summary>
    private void Forget(Prospect player)
    {
        search.Keep(player);
        history.Forget(player.Key);
    }

    private void MarkContacted(Prospect player) =>
        history.Record(player.Key, ContactStatus.Contacted, string.Empty, DateTime.UtcNow);

    /// <summary>Puts a ready answer in the box at the bottom, to edit and send from there.</summary>
    private void DrawAnswerItems(Prospect player, ContactRecord? record)
    {
        var ready = record is { Waiting: true, DoNotContact: false };
        if (ImGui.MenuItem(ready ? "Recommended response" : "Recommended response (nothing to answer)", string.Empty, false, ready))
        {
            if (ai.Failed)
                ai.Retry();
            Want(player);
        }

        if (ready && ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted($"{player.Name} said: {record!.LastReply}");
            if (!ai.IsPending(player.Key) && Recommended.For(record, config.Answers) is { } offer)
                ImGui.TextUnformatted($"\nSuggested: {TellBuilder.Fill(offer.Text, player.Name, player.World)}");
            ImGui.TextDisabled(Guide.Recommended);
        }

        if (ready && record!.Draft.Length > 0 && Item("Write another response", Guide.Rewrite))
        {
            ai.Redo(player.Key);
            Want(player);
        }

        using var saved = ImRaii.Menu("Saved answers");
        if (!saved)
            return;
        foreach (var answer in config.Answers.Where(a => a.Text.Trim().Length > 0 && a.Title != SpecialScripts.GoodbyeAnswer))
        {
            if (ImGui.MenuItem($"{answer.Title}###answer{config.Answers.IndexOf(answer)}"))
                Offer(player, new Recommended(answer.Text.Trim(), answer), ready ? record!.LastReply : string.Empty, true);
        }
    }

    private void Want(Prospect player)
    {
        wanted = player.Key;
        ShowPlayer(player.Key);
    }

    /// <summary>Fills the box of the player the user wants an answer for, once there is one.</summary>
    private void FillWanted(Prospect player)
    {
        if (wanted != player.Key || ai.IsPending(player.Key))
            return;
        wanted = null;
        if (history.Find(player.Key) is { Waiting: true } record && Recommended.For(record, config.Answers) is { } offer)
            Offer(player, offer, record.LastReply, false);
    }

    private void Offer(Prospect player, Recommended offer, string theirs, bool picked)
    {
        wanted = null;
        var text = TellBuilder.Fill(offer.Text, player.Name, player.World);
        typed[player.Key] = text;
        offered[player.Key] = (offer, text, theirs, picked);
        ShowPlayer(player.Key);
        focusBox = true;
    }

    /// <summary>Learns from what the user sent instead of, or made of, what was put in the box.</summary>
    private void Learn(Prospect player, string sent)
    {
        if (!offered.Remove(player.Key, out var from) || from.Theirs.Length == 0)
            return;
        if (from.Offer.Answer is { } answer)
        {
            if (from.Picked)
                QuickAnswer.Learn(from.Theirs, answer, config.Answers);
        }
        else if (sent.Trim() != from.Shown)
        {
            AiExample.Add(config.AiExamples, new AiExample
            {
                Theirs = AiPrompt.HideName(from.Theirs, player.Name),
                Yours = AiPrompt.HideName(sent.Trim(), player.Name),
            });
        }

        config.Save();
    }

    private void DrawInviteItems(Prospect player, ContactRecord? record)
    {
        var problem = search.IsRunning ? "wait for the search, or press Stop search"
            : inviter.IsRunning ? "wait until the current invite is done"
            : history.IsDoNotContact(player.Key) ? "marked do not contact"
            : record?.Status == ContactStatus.Joined ? "already recruited"
            : player.IsTrial ? "free trial players cannot join"
            : player.World != HomeWorld ? $"they are from {player.World}"
            : string.Empty;
        var invite = record?.Status == ContactStatus.Invited ? "Invite to FC again" : "Invite to FC";
        if (Item(problem.Length > 0 ? $"{invite} ({problem})" : invite, Guide.Invite, problem.Length == 0))
        {
            // Marks them as invited by itself, once the game has sent the invite.
            inviter.ClearStatus();
            inviter.Start(player);
            Follow(player);
        }

        var invited = record?.Status is ContactStatus.Invited or ContactStatus.Joined;
        problem = !invited ? "not invited yet"
            : messages.IsSending ? "wait until the current message or invite is done"
            : record!.DoNotContact ? "marked do not contact"
            : config.WelcomeText.Trim().Length == 0 ? "the message is empty"
            : string.Empty;
        var welcome = record?.SentScripts.Contains(SpecialScripts.Welcome) == true ? "Welcome in FC chat again" : "Welcome in FC chat";
        if (Item(problem.Length > 0 ? $"{welcome} ({problem})" : welcome, Guide.Welcome, problem.Length == 0))
        {
            Welcome(player);
        }
    }

    private void DrawEditMenu()
    {
        using var edit = ImRaii.Menu("Edit messages");
        if (!edit)
            return;
        foreach (var script in config.Messages)
        {
            if (ImGui.MenuItem($"{script.Title}###edit{script.Id}"))
                messages.Edit(script.Id);
        }

        if (ImGui.MenuItem("+ New message"))
            messages.Add();
        ImGui.Separator();
        if (ImGui.MenuItem("Invite message"))
            messages.Edit(SpecialScripts.Recruit);
        if (ImGui.MenuItem(SpecialScripts.HowToAccept))
            messages.Edit(SpecialScripts.HowToAccept);
        if (ImGui.MenuItem(SpecialScripts.FollowUp))
            messages.Edit(SpecialScripts.FollowUp);
        if (config.Answers.Exists(a => a.Title == SpecialScripts.GoodbyeAnswer) && ImGui.MenuItem(SpecialScripts.GoodbyeAnswer))
            messages.Edit(SpecialScripts.Goodbye);
        if (ImGui.MenuItem("Welcome message"))
            messages.Edit(SpecialScripts.Welcome);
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
            ImGui.TextUnformatted($"[{LineTime(line.Utc.ToLocalTime())}] {(line.FromThem ? player.Name : "You")}: {line.Text}");
        }

        // Jump to the newest line when another player is selected or a new tell arrives.
        var newest = (player.Key, chat[^1].Utc);
        if (newest != shownChat)
            ImGui.SetScrollHereY(1f);
        shownChat = newest;
    }

    /// <summary>With the date, unless it was today.</summary>
    private static string LineTime(DateTime local) => local.ToString(local.Date == DateTime.Today ? "t" : "g");

    private static float BoxHeight => (ImGui.GetTextLineHeight() * 3) + (ImGui.GetStyle().FramePadding.Y * 2);

    /// <summary>Lets the user type to one player without leaving the window.</summary>
    private void DrawBox(Prospect player)
    {
        FillWanted(player);
        using var id = ImRaii.PushId($"box{player.Key}");
        var record = history.Find(player.Key);
        if (wanted == player.Key)
            ImGui.TextColored(Theme.Blue, "The AI is writing a reply...");
        else if (record?.Waiting == true && ai is { IsOn: true, Failed: true })
            ImGui.TextColored(Theme.Amber, ai.Status);
        else
            ImGui.TextDisabled($"To {player.Name}. Press Enter to send.");

        var text = typed.GetValueOrDefault(player.Key, string.Empty);
        if (focusBox)
            ImGui.SetKeyboardFocusHere();
        focusBox = false;
        WrappedBox.Draw("##typed", ref text, TellBuilder.MaxBytes, new Vector2(-1, BoxHeight), true);
        var enter = WrappedBox.EnterPressed();
        if (ImGui.IsItemActive())
        {
            // Stay with this player while typing, even when someone else replies.
            typingTo = player.Key;
            if (!selection.Contains(player.Key) || selection.Count != 1)
                selection.SelectOnly(player.Key);
        }

        typed[player.Key] = text;
        if (text.Trim().Length == 0)
            offered.Remove(player.Key);
        if (!enter || inviter.IsRunning || text.Trim().Length == 0)
            return;
        inviter.ClearStatus();
        var title = !offered.TryGetValue(player.Key, out var from) ? string.Empty
            : from.Offer.Answer is { } answer ? $"Answer: {answer.Title}" : SpecialScripts.AiReply;
        if (sender.SendTyped(player, text, title))
        {
            Learn(player, text);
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
        if (inviter.IsRunning && sender.IsSending)
            ImGui.TextUnformatted($"{inviter.Status} Your other messages are paused until this is done.");
        else if (sender.IsSending)
            ImGui.TextUnformatted(inviter.Status.Length > 0 ? $"{inviter.Status} {sender.Status}" : sender.Status);
        else if (inviter.Status.Length > 0)
            ImGui.TextUnformatted(inviter.Status);
        else if (sender.Status.Length > 0)
            ImGui.TextUnformatted(sender.Status);
        else
            ImGui.TextDisabled("Nothing is sent until you choose to send it.");
    }
}
