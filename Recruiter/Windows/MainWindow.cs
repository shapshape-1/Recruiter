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
    private static readonly Vector4 Amber = new(0.95f, 0.70f, 0.25f, 1f);
    private static readonly Vector4 Blue = new(0.40f, 0.70f, 1f, 1f);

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
    private bool inviteMessageOpen;
    private bool limitHit;
    private bool saveNeeded;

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
            MinimumSize = new Vector2(620, 480),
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

        var visible = ProspectSort.Sort(search.Results.Where(IsVisible), sortColumn, sortDescending, p => Describe(p).Label);
        var keys = visible.Select(p => p.Key).ToList();
        selection.Prune(keys);

        var inviteLines = inviteMessageOpen ? 4 : 0;
        var footerHeight = (ImGui.GetFrameHeightWithSpacing() * 4) + (ImGui.GetTextLineHeightWithSpacing() * (6 + inviteLines));
        DrawTable(visible, keys, footerHeight);
        DrawFooter(visible);
    }

    private bool IsNew(string key) => !history.WasContacted(key);

    private bool IsVisible(Prospect p) =>
        !(config.HideContacted && history.WasContacted(p.Key))
        && !(hideInCompany && p.CompanyTag.Length > 0)
        && !(homeWorldOnly && p.World != Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText());

    private (string Label, Vector4 Color) Describe(Prospect player) => history.Find(player.Key)?.Status switch
    {
        null => ("No", Green),
        ContactStatus.Contacted => ("Yes", Red),
        ContactStatus.Invited => ("Invited", Blue),
        _ => ("Unconfirmed", Amber),
    };

    private void DrawSearchBar()
    {
        using (ImRaii.Disabled(IsBusy))
        {
            if (ImGui.Button("Find players", ImGuiHelpers.ScaledVector2(120, 0)))
            {
                selection.Clear();
                search.Start();
            }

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
        ImGui.TextUnformatted(search.Status);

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
    }

    private void DrawTable(List<Prospect> visible, List<string> keys, float footerHeight)
    {
        // Fixed fit without Resizable keeps every column exactly as wide as its longest text.
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner
                                      | ImGuiTableFlags.Sortable | ImGuiTableFlags.SizingFixedFit;
        using var table = ImRaii.Table("prospects", 8, flags, new Vector2(0, -footerHeight));
        if (!table)
            return;

        // The order must match ProspectColumn, which is how a clicked header is recognised.
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.NoSort);
        ImGui.TableSetupColumn("Reached out");
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.DefaultSort);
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

            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(color with { W = 0.18f }));

            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{i + 1}", selection.Contains(player.Key), ImGuiSelectableFlags.SpanAllColumns))
            {
                var io = ImGui.GetIO();
                limitHit = !selection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl, IsNew);
            }

            if (record != null && ImGui.IsItemHovered())
                ImGui.SetTooltip(DescribeContact(record));
            DrawRowMenu(player, record);

            ImGui.TableNextColumn();
            ImGui.TextColored(color, label);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.KindText);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.World);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Job);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.IsBusy ? $"{player.Location} (Busy)" : player.Location);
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

        if (record != null && ImGui.MenuItem("Mark as not contacted"))
        {
            history.Forget(player.Key);
            config.Save();
        }
    }

    private void DrawFooter(List<Prospect> visible)
    {
        var selected = visible.Where(p => selection.Contains(p.Key)).ToList();
        using (ImRaii.Disabled(IsBusy))
        {
            DrawMessageEditor();
            DrawInviteMessageEditor();

            var recipients = selected.Where(p => IsNew(p.Key)).ToList();
            using (ImRaii.Disabled(recipients.Count == 0))
            {
                if (ImGui.Button($"Message {recipients.Count} selected###send", ImGuiHelpers.ScaledVector2(180, 0)))
                {
                    config.Save();
                    inviter.ClearStatus();
                    sender.Send(recipients, ActiveMessage.Text);
                    if (sender.IsSending)
                        selection.Clear();
                }
            }

            ImGui.SameLine();
            using (ImRaii.Disabled(selected.Count != 1))
            {
                if (ImGui.Button("Recruit", ImGuiHelpers.ScaledVector2(120, 0)))
                {
                    config.Save();
                    inviter.Start(selected[0]);
                }
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("For a player who said yes. Select one player to send them a Free Company invite\nand the message that explains how to accept it.");

        if (sender.IsSending || inviter.IsRunning)
        {
            ImGui.SameLine();
            if (ImGui.Button("Stop"))
            {
                inviter.Stop("Stopped. No invite was sent.");
                sender.Stop("Stopped.");
            }
        }

        DrawStatus();
    }

    private MessageTemplate ActiveMessage => config.Messages[Math.Clamp(config.ActiveMessage, 0, config.Messages.Length - 1)];

    private void DrawMessageEditor()
    {
        for (var i = 0; i < config.Messages.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine();
            if (ImGui.RadioButton($"{config.Messages[i].Title}##message{i}", config.ActiveMessage == i))
            {
                config.ActiveMessage = i;
                config.Save();
            }
        }

        var message = ActiveMessage;
        message.Text = EditText($"##text{config.ActiveMessage}", message.Text, 4);
        ImGui.TextDisabled("{first} and {name} become the player's name. Saved automatically.");
    }

    private void DrawInviteMessageEditor()
    {
        inviteMessageOpen = ImGui.CollapsingHeader("Message sent with the Free Company invite");
        if (inviteMessageOpen)
            config.InviteMessage = EditText("##inviteText", config.InviteMessage, 4);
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
