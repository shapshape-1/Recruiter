using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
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

    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly PlayerSearch search;
    private readonly MessageSender sender;
    private readonly Selection selection = new();
    private bool limitHit;

    public MainWindow(Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender)
        : base("Recruiter###RecruiterMain")
    {
        this.config = config;
        this.history = history;
        this.search = search;
        this.sender = sender;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(620, 480),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        if (!Plugin.PlayerState.IsLoaded)
        {
            ImGui.TextUnformatted("Log in to a character first.");
            return;
        }

        DrawSearchBar();
        ImGui.Separator();

        var visible = search.Results.Where(IsVisible).ToList();
        var keys = visible.Select(p => p.Key).ToList();
        selection.Prune(keys, CanSelect);

        var footerHeight = (ImGui.GetFrameHeightWithSpacing() * 4) + (ImGui.GetTextLineHeight() * 5);
        DrawTable(visible, keys, footerHeight);
        DrawMessages(visible);
    }

    private bool CanSelect(string key) => !history.WasContacted(key);

    private bool IsVisible(Prospect p) =>
        !(config.HideContacted && history.WasContacted(p.Key))
        && !(config.HideInCompany && p.CompanyTag.Length > 0)
        && !(config.HomeWorldOnly && p.World != Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText());

    private void DrawSearchBar()
    {
        using (ImRaii.Disabled(search.IsRunning || sender.IsSending))
        {
            if (ImGui.Button("Recruit", ImGuiHelpers.ScaledVector2(120, 0)))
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

        Toggle("Hide contacted", config.HideContacted, v => config.HideContacted = v);
        ImGui.SameLine();
        Toggle("Hide players already in a Free Company", config.HideInCompany, v => config.HideInCompany = v);
        ImGui.SameLine();
        Toggle("My home world only", config.HomeWorldOnly, v => config.HomeWorldOnly = v);
    }

    private void Toggle(string label, bool value, Action<bool> set)
    {
        if (!ImGui.Checkbox(label, ref value))
            return;
        set(value);
        config.Save();
    }

    private void DrawTable(List<Prospect> visible, List<string> keys, float footerHeight)
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH
                                      | ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingStretchProp;
        using var table = ImRaii.Table("players", 7, flags, new Vector2(0, -footerHeight));
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Reached out", ImGuiTableColumnFlags.None, 1.3f);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.None, 2f);
        ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.None, 1.2f);
        ImGui.TableSetupColumn("World", ImGuiTableColumnFlags.None, 1.1f);
        ImGui.TableSetupColumn("Job", ImGuiTableColumnFlags.None, 0.6f);
        ImGui.TableSetupColumn("Location", ImGuiTableColumnFlags.None, 2f);
        ImGui.TableSetupColumn("FC", ImGuiTableColumnFlags.None, 0.8f);
        ImGui.TableHeadersRow();

        foreach (var player in visible)
        {
            using var id = ImRaii.PushId(player.Key);
            var record = history.Find(player.Key);
            var (label, color) = record?.Status switch
            {
                null => ("No", Green),
                ContactStatus.Contacted => ("Yes", Red),
                _ => ("Unconfirmed", Amber),
            };

            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(color with { W = 0.18f }));

            ImGui.TableNextColumn();
            using (ImRaii.PushColor(ImGuiCol.Text, color))
            {
                if (ImGui.Selectable(label, selection.Contains(player.Key), ImGuiSelectableFlags.SpanAllColumns))
                {
                    var io = ImGui.GetIO();
                    limitHit = !selection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl, CanSelect);
                }
            }

            if (record != null && ImGui.IsItemHovered())
                ImGui.SetTooltip(DescribeContact(record));
            DrawRowMenu(player, record);

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(player.Kind.HasFlag(ProspectKind.NewAdventurer) ? "New" : "Returner");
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

    private static string DescribeContact(ContactRecord record)
    {
        var when = record.LastContactUtc.ToLocalTime().ToString("g");
        return record.Status == ContactStatus.Contacted
            ? $"Contacted {when}"
            : $"Tried {when}, but the game did not show the message going out.\nThey may be busy, offline or in a duty. Right-click to allow another try.";
    }

    private void DrawRowMenu(Prospect player, ContactRecord? record)
    {
        using var popup = ImRaii.ContextPopupItem("menu");
        if (!popup)
            return;

        if (record?.Status != ContactStatus.Contacted && ImGui.MenuItem("Mark as contacted"))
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

    private void DrawMessages(List<Prospect> visible)
    {
        using (ImRaii.Disabled(sender.IsSending))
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

            var index = Math.Clamp(config.ActiveMessage, 0, config.Messages.Length - 1);
            var message = config.Messages[index];
            var text = message.Text;
            var size = new Vector2(-1, ImGui.GetTextLineHeight() * 4);
            if (ImGui.InputTextMultiline($"##text{index}", ref text, TellBuilder.MaxBytes, size))
                message.Text = text;
            if (ImGui.IsItemDeactivatedAfterEdit())
                config.Save();

            ImGui.TextDisabled($"{Encoding.UTF8.GetByteCount(text)} bytes. {{first}} and {{name}} become the player's name. Saved automatically.");

            var recipients = visible.Where(p => selection.Contains(p.Key)).ToList();
            using (ImRaii.Disabled(recipients.Count == 0 || search.IsRunning))
            {
                if (ImGui.Button($"Message {recipients.Count} selected###send", ImGuiHelpers.ScaledVector2(180, 0)))
                {
                    config.Save();
                    sender.Send(recipients, message.Text);
                }
            }
        }

        ImGui.SameLine();
        if (sender.IsSending)
        {
            if (ImGui.Button("Stop"))
                sender.Stop("Stopped.");
            ImGui.SameLine();
        }

        if (limitHit)
            ImGui.TextColored(Amber, $"You can select up to {Selection.Max} players.");
        else if (sender.Status.Length > 0)
            ImGui.TextUnformatted(sender.Status);
        else
            ImGui.TextDisabled("Click, Shift+click or Ctrl+click to select players.");
    }
}
