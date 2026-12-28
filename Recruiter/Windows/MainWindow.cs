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
    private static readonly Vector4 Green = new(0.35f, 0.85f, 0.40f, 1f);
    private static readonly Vector4 Red = new(0.95f, 0.35f, 0.35f, 1f);
    private static readonly Vector4 Amber = new(1f, 0.55f, 0.15f, 1f);
    private static readonly Vector4 Blue = new(0.40f, 0.70f, 1f, 1f);
    private static readonly Vector4 Lavender = new(0.72f, 0.64f, 1f, 1f);
    private static readonly Vector4 Yellow = new(1f, 0.90f, 0.20f, 1f);
    private const int ReplyPreviewLength = 45;

    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly PlayerSearch search;
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly Selection selection = new();
    private ProspectColumn sortColumn = ProspectColumn.Name;
    private bool sortDescending;
    private bool hideInCompany;
    private bool homeWorldOnly;
    private bool editorOpen;
    private int selectTab = -1;
    private bool limitHit;
    private bool saveNeeded;
    private (string Key, DateTime Utc) shownChat;

    public MainWindow(Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender,
        CompanyInviter inviter)
        : base("Recruiter###RecruiterMain")
    {
        this.config = config;
        this.history = history;
        this.search = search;
        this.sender = sender;
        this.inviter = inviter;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(760, 600),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    private bool IsBusy => search.IsRunning || sender.IsSending || inviter.IsRunning;

    // These two start switched on every time the window opens, so they are not saved.
    public override void OnOpen() => hideInCompany = homeWorldOnly = true;

    public override void Draw()
    {
        if (!Plugin.PlayerState.IsLoaded)
        {
            ImGui.TextUnformatted("Log in to a character first.");
            return;
        }

        DrawSearchBar();
        ImGui.Separator();

        var players = ProspectList.Build(search.Results, IsVisible, history, DateTime.UtcNow);
        var sorted = ProspectSort.Sort(players, sortColumn, sortDescending,
            p => Describe(p).Label, p => history.Find(p.Key)?.LastReply ?? string.Empty);
        var visible = ProspectList.Prioritize(sorted, history);
        var keys = visible.Select(p => p.Key).ToList();
        selection.Prune(keys);

        var chosen = selection.Count == 1 ? visible.Find(p => selection.Contains(p.Key)) : null;
        var chat = chosen == null ? null : history.Find(chosen.Key)?.Chat;
        if (chat?.Count == 0)
            chat = null;
        var frame = ImGui.GetFrameHeightWithSpacing();
        var line = ImGui.GetTextLineHeightWithSpacing();
        var buttonRows = (config.Messages.Count + ButtonsPerRow()) / ButtonsPerRow();
        var footerHeight = (buttonRows * (ScriptButtonHeight + ImGui.GetStyle().ItemSpacing.Y)) + (frame * 2)
                           + (chat == null ? 0 : ChatHeight + ImGui.GetStyle().ItemSpacing.Y)
                           + (editorOpen ? (frame * 4) + (line * 6) : 0);
        DrawTable(visible, keys, footerHeight);
        if (chosen != null && chat != null)
            DrawChat(chosen, chat);
        DrawFooter(visible);
    }

    private bool IsNew(string key) => !history.WasContacted(key);

    private bool IsVisible(Prospect p) =>
        !(config.HideContacted && history.WasContacted(p.Key))
        && !(hideInCompany && p.CompanyTag.Length > 0)
        && !(homeWorldOnly && p.World != Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText());

    private (string Label, Vector4 Color) Describe(Prospect player)
    {
        var record = history.Find(player.Key);
        return record?.Status switch
        {
            null => ("No", Green),
            ContactStatus.Contacted => (record.Script.Length > 0 ? $"Yes ({record.Script})" : "Yes", Red),
            ContactStatus.Invited => ("Invited", Blue),
            _ => ("Unconfirmed", Amber),
        };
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

            ImGui.SameLine();
            if (ImGui.Button("Import"))
            {
                selection.Clear();
                search.ImportCurrent();
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Copy the results already showing in the game's Player Search window.");

        ImGui.SameLine();
        if (search.IsRunning)
        {
            if (ImGui.Button("Stop search"))
                search.Cancel($"Search stopped. Showing the {search.Results.Count} players found so far.");
            ImGui.SameLine();
        }

        ImGui.TextUnformatted(search.Status);

        var waiting = history.WaitingCount;
        if (waiting > 0)
        {
            ImGui.SameLine();
            ImGui.TextColored(Lavender, waiting == 1 ? "1 reply to answer" : $"{waiting} replies to answer");
        }

        var hideContacted = config.HideContacted;
        if (ImGui.Checkbox("Hide contacted", ref hideContacted))
        {
            config.HideContacted = hideContacted;
            config.Save();
        }

        ImGui.SameLine();
        ImGui.Checkbox("Hide players already in a Free Company", ref hideInCompany);
        ImGui.SameLine();
        ImGui.Checkbox("My home world only", ref homeWorldOnly);
        ImGui.SameLine();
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
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner
                                      | ImGuiTableFlags.Sortable | ImGuiTableFlags.SizingFixedFit;
        using var table = ImRaii.Table("prospectsWithActivity", 10, flags, new Vector2(0, -footerHeight));
        if (!table)
            return;

        // The order must match ProspectColumn, which is how a clicked header is recognised.
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.NoSort);
        ImGui.TableSetupColumn("Reached out");
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.DefaultSort);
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
            var isAfk = player.Activity == PlayerActivity.Afk;

            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(
                record?.Waiting == true ? Lavender with { W = ReplyAlpha() } : isAfk ? Yellow with { W = 0.25f } : color with { W = 0.18f }));

            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{i + 1}", selection.Contains(player.Key), ImGuiSelectableFlags.SpanAllColumns))
            {
                var io = ImGui.GetIO();
                limitHit = !selection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl, IsNew);
            }

            if (record != null && ImGui.IsItemHovered())
                DrawContactTooltip(record);
            DrawRowMenu(player, record);

            ImGui.TableNextColumn();
            ImGui.TextColored(color, label);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Name);
            ImGui.TableNextColumn();
            DrawReply(record);
            ImGui.TableNextColumn();
            ImGui.TextColored(player.Activity switch
            {
                PlayerActivity.Afk => Yellow,
                PlayerActivity.Busy => Amber,
                _ => Green,
            }, isAfk ? "** AFK **" : player.ActivityText);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.KindText);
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
        var (hint, color) = ReplyToneGuess.Guess(reply) switch
        {
            ReplyTone.Yes => ("[Yes?] ", Green),
            ReplyTone.No => ("[No?] ", Red),
            ReplyTone.Question => ("[Question] ", Blue),
            _ => (string.Empty, Lavender),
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
            ContactStatus.Invited => $"Invited to your Free Company {when}",
            _ => $"Tried {when}, but the game did not show the message going out.\nThey may be busy, offline or in a duty. Right-click to allow another try.",
        };
    }

    private void DrawRowMenu(Prospect player, ContactRecord? record)
    {
        using var popup = ImRaii.ContextPopupItem("menu");
        if (!popup)
            return;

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

        if (record != null && ImGui.MenuItem("Mark as not contacted"))
        {
            history.Forget(player.Key);
            config.Save();
        }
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
            using var color = ImRaii.PushColor(ImGuiCol.Text, line.FromThem ? Lavender : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            ImGui.TextUnformatted($"[{line.Utc.ToLocalTime():t}] {(line.FromThem ? player.Name : "You")}: {line.Text}");
        }

        // Jump to the newest line when another player is selected or a new tell arrives.
        var newest = (player.Key, chat[^1].Utc);
        if (newest != shownChat)
            ImGui.SetScrollHereY(1f);
        shownChat = newest;
    }

    private static float ScriptButtonHeight => ImGui.GetFrameHeight() * 1.4f;

    private static int ButtonsPerRow() =>
        Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (150 * ImGuiHelpers.GlobalScale)));

    private void DrawFooter(List<Prospect> visible)
    {
        var selected = visible.Where(p => selection.Contains(p.Key)).ToList();
        using (ImRaii.Disabled(IsBusy))
        {
            DrawScriptButtons(selected);
            DrawEditor();
        }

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

    /// <summary>One button for each script, then Recruit, stretched so that every row is full.</summary>
    private void DrawScriptButtons(List<Prospect> selected)
    {
        var total = config.Messages.Count + 1;
        var perRow = ButtonsPerRow();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var rowWidth = ImGui.GetContentRegionAvail().X;

        for (var i = 0; i < total; i++)
        {
            var column = i % perRow;
            if (column > 0)
                ImGui.SameLine();
            var inRow = Math.Min(perRow, total - (i - column));
            var size = new Vector2((rowWidth - (spacing * (inRow - 1))) / inRow, ScriptButtonHeight);

            if (i < config.Messages.Count)
                DrawScriptButton(i, selected, size);
            else
                DrawRecruitButton(i, selected, size);
        }
    }

    private void DrawScriptButton(int index, List<Prospect> selected, Vector2 size)
    {
        var script = config.Messages[index];
        var recipients = script.OnlyNew ? selected.Where(p => IsNew(p.Key)).ToList() : selected;
        var count = recipients.Count > 0 ? $" ({recipients.Count})" : string.Empty;
        using (ImRaii.Disabled(recipients.Count == 0))
        {
            if (ImGui.Button($"{index + 1}) {script.Title}{count}###script{index}", size))
            {
                config.Save();
                inviter.ClearStatus();
                sender.Send(recipients, script);
                if (sender.IsSending)
                    selection.Clear();
            }
        }

        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            return;
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(script.Text);
        if (script.OnlyNew)
            ImGui.TextDisabled("Only goes to players you have not contacted.");
    }

    private void DrawRecruitButton(int index, List<Prospect> selected, Vector2 size)
    {
        using (ImRaii.Disabled(selected.Count != 1))
        using (ImRaii.PushColor(ImGuiCol.Button, Blue with { W = 0.45f }))
        {
            if (ImGui.Button($"{index + 1}) Recruit###recruit", size))
            {
                config.Save();
                inviter.Start(selected[0]);
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("For a player who said yes. Select one player to send them a Free Company invite\nand the message that explains how to accept it.");
    }

    private void DrawEditor()
    {
        editorOpen = ImGui.CollapsingHeader("Edit scripts");
        if (!editorOpen)
            return;

        using var tabs = ImRaii.TabBar("scripts", ImGuiTabBarFlags.FittingPolicyScroll);
        if (!tabs)
            return;

        var delete = -1;
        for (var i = 0; i < config.Messages.Count; i++)
        {
            var script = config.Messages[i];
            var flags = selectTab == i ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            using var tab = ImRaii.TabItem($"{i + 1}) {script.Title}###tab{i}", flags);
            if (!tab)
                continue;

            var title = script.Title;
            ImGui.SetNextItemWidth(250 * ImGuiHelpers.GlobalScale);
            if (ImGui.InputText($"Button name##title{i}", ref title, 40))
                script.Title = title;
            saveNeeded |= ImGui.IsItemDeactivatedAfterEdit();

            script.Text = EditText($"##text{i}", script.Text, 4);

            var onlyNew = script.OnlyNew;
            if (ImGui.Checkbox("Skip players already contacted", ref onlyNew))
            {
                script.OnlyNew = onlyNew;
                saveNeeded = true;
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (ImGui.Button("Delete script"))
                    delete = i;
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Ctrl and click to delete this script.");
            ImGui.TextDisabled("{first} and {name} become the player's name. Saved automatically.");
        }

        selectTab = -1;
        using (var tab = ImRaii.TabItem("Recruit###tabRecruit"))
        {
            if (tab)
            {
                ImGui.TextDisabled("Sent right after the Free Company invite.");
                config.InviteMessage = EditText("##inviteText", config.InviteMessage, 4);
            }
        }

        if (ImGui.TabItemButton("+ Add script", ImGuiTabItemFlags.Trailing))
        {
            selectTab = config.Messages.Count;
            config.Messages.Add(new MessageTemplate { Title = $"Script {selectTab + 1}" });
            saveNeeded = true;
        }

        if (delete >= 0)
        {
            config.Messages.RemoveAt(delete);
            saveNeeded = true;
        }
    }

    private string EditText(string id, string text, int lines)
    {
        var size = new Vector2(-1, ImGui.GetTextLineHeight() * lines);
        ImGui.InputTextMultiline(id, ref text, TellBuilder.MaxBytes, size);
        if (ImGui.IsItemDeactivatedAfterEdit())
            saveNeeded = true;
        return text;
    }

    private void DrawStatus()
    {
        if (saveNeeded)
        {
            config.Save();
            saveNeeded = false;
        }

        if (limitHit)
            ImGui.TextColored(Amber, $"You can select up to {Selection.Max} players.");
        else if (sender.IsSending)
            ImGui.TextUnformatted(sender.Status);
        else if (inviter.Status.Length > 0)
            ImGui.TextUnformatted(inviter.Status);
        else if (sender.Status.Length > 0)
            ImGui.TextUnformatted(sender.Status);
        else
            ImGui.TextDisabled("Click, Shift+click or Ctrl+click to select players.");
    }
}
