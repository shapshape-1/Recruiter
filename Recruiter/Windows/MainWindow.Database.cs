using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Recruiter.Core;

namespace Recruiter.Windows;

/// <summary>The Database tab: everyone who was ever found or contacted, with their conversations.</summary>
public sealed partial class MainWindow
{
    private static readonly (string Name, float Width)[] DatabaseColumns =
    [
        ("#", 40), ("Name", 150), ("Reached out", 200), ("Last seen", 130), ("Type", 110), ("Free trial", 70), ("World", 90), ("Job", 45),
        ("Location", 170), ("FC", 60), ("First saved", 130), ("Last contact", 130), ("Last reply", 130), ("Chat lines", 75),
    ];

    private readonly Selection databaseSelection = new();
    private string databaseFind = string.Empty;
    private bool onlyConversations;
    private DatabaseColumn databaseColumn = DatabaseColumn.LastSeen;
    private bool databaseDescending = true;

    // Thousands of players are too many to sort for every frame, so this is made again once a second or after a change.
    private List<Prospect> database = [];
    private (string Find, bool OnlyConversations, DatabaseColumn Column, bool Descending) databaseShown;
    private DateTime databaseUntil;

    private List<Prospect> Database(DateTime now)
    {
        var wanted = (databaseFind, onlyConversations, databaseColumn, databaseDescending);
        if (now < databaseUntil && wanted == databaseShown)
            return database;
        databaseShown = wanted;
        databaseUntil = now.AddSeconds(1);
        var players = search.Database.All(search.Results, history).Where(p =>
        {
            var record = history.Find(p.Key);
            return (!onlyConversations || record?.Chat.Count > 0) && PlayerDatabase.Matches(p, record, databaseFind);
        });
        return database = PlayerDatabase.Sort(players, databaseColumn, databaseDescending, history, p => Describe(p).Label);
    }

    private void DrawDatabaseFilters()
    {
        ImGui.SetNextItemWidth(320 * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##findDatabase", "Find a name, world, zone, FC or words in a chat", ref databaseFind, 60);
        Explain(Guide.FindInDatabase);
        ImGui.SameLine();
        if (databaseFind.Length > 0)
        {
            if (ImGui.Button("Clear"))
                databaseFind = string.Empty;
            ImGui.SameLine();
        }

        ImGui.Checkbox("Only people with a saved conversation", ref onlyConversations);
    }

    private void DrawDatabaseTable(List<Prospect> visible, List<string> keys, float footerHeight)
    {
        // Set widths, because only the rows on screen are drawn and fitting to those would make the columns jump.
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner
            | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.Resizable | ImGuiTableFlags.Sortable | ImGuiTableFlags.NoSavedSettings;
        var height = Math.Max(ImGui.GetContentRegionAvail().Y - footerHeight, 140 * ImGuiHelpers.GlobalScale);
        using var table = ImRaii.Table("database", DatabaseColumns.Length, flags, new Vector2(0, height));
        if (!table)
            return;

        // Names stay in view while scrolling sideways.
        ImGui.TableSetupScrollFreeze(2, 1);
        for (var i = 0; i < DatabaseColumns.Length; i++)
        {
            var column = (DatabaseColumn)i;
            var columnFlags = ImGuiTableColumnFlags.WidthFixed;
            if (column == DatabaseColumn.Number)
                columnFlags |= ImGuiTableColumnFlags.NoSort;
            if (column is DatabaseColumn.LastSeen or DatabaseColumn.FirstSaved or DatabaseColumn.LastContact or DatabaseColumn.LastReply or DatabaseColumn.Lines)
                columnFlags |= ImGuiTableColumnFlags.PreferSortDescending;
            if (column == DatabaseColumn.LastSeen)
                columnFlags |= ImGuiTableColumnFlags.DefaultSort;
            ImGui.TableSetupColumn(DatabaseColumns[i].Name, columnFlags, DatabaseColumns[i].Width * ImGuiHelpers.GlobalScale);
        }

        ImGui.TableHeadersRow();
        var specs = ImGui.TableGetSortSpecs();
        if (!specs.IsNull && specs.SpecsDirty && specs.SpecsCount > 0)
        {
            databaseColumn = (DatabaseColumn)specs.Specs.ColumnIndex;
            databaseDescending = specs.Specs.SortDirection == ImGuiSortDirection.Descending;
            specs.SpecsDirty = false;
        }

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(visible.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                DrawDatabaseRow(visible[i], i, keys);
        }

        clipper.End();
        clipper.Destroy();
    }

    private void DrawDatabaseRow(Prospect player, int index, List<string> keys)
    {
        using var id = ImRaii.PushId(player.Key);
        var record = history.Find(player.Key);
        var (label, color) = Describe(player);
        ImGui.TableNextRow();
        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(color with { W = 0.18f }));

        ImGui.TableNextColumn();
        if (ImGui.Selectable($"{index + 1}", databaseSelection.Contains(player.Key), ImGuiSelectableFlags.SpanAllColumns))
        {
            var io = ImGui.GetIO();
            databaseSelection.Click(keys, player.Key, io.KeyShift, io.KeyCtrl);
        }

        if (record != null && ImGui.IsItemHovered())
            DrawContactTooltip(record);
        DrawRowMenu(player, record);

        ImGui.TableNextColumn();
        ImGui.TextUnformatted(player.Name);
        ImGui.TableNextColumn();
        ImGui.TextColored(color, label);
        ImGui.TableNextColumn();
        if (player.Activity == PlayerActivity.Unknown)
            ImGui.TextUnformatted(When(player.LastSeenUtc));
        else
            ImGui.TextColored(Theme.Green, player.ActivityText);
        string[] rest =
        [
            player.KindText, player.TrialText, player.World, player.Job, player.Location, player.CompanyTag, When(player.FirstSeenUtc),
            When(record?.LastContactUtc), When(record?.LastReplyUtc), record?.Chat.Count > 0 ? $"{record.Chat.Count}" : "-",
        ];
        foreach (var cell in rest)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(cell);
        }
    }

    private static float DetailsHeight => (ImGui.GetTextLineHeightWithSpacing() * 4) + (ImGui.GetStyle().WindowPadding.Y * 2);

    /// <summary>What happened with the selected player, above the conversation.</summary>
    private void DrawDetails(Prospect player)
    {
        using var child = ImRaii.Child("details", new Vector2(0, DetailsHeight), true);
        if (!child)
            return;
        using var wrap = ImRaii.TextWrapPos(0f);
        var record = history.Find(player.Key);
        ImGui.TextColored(Theme.Blue, $"{player.Name}, {player.World}");
        if (record == null)
        {
            ImGui.TextUnformatted("You have not contacted them yet.");
            if (history.IsBlockedAutomatically(player.Key))
                ImGui.TextUnformatted("Marked do not contact by itself, because they were in a Free Company, from another world or on a free trial. This goes away when a search finds that they can join. To undo it now, right-click them and choose Allow contact again.");
            return;
        }

        ImGui.TextUnformatted(DescribeContact(record) + (record.DoNotContact ? ". Marked do not contact." : string.Empty));
        if (record.SentScripts.Count > 0)
            ImGui.TextUnformatted($"Messages sent: {string.Join(", ", record.SentScripts)}");
        if (record.LastReply.Length > 0)
            ImGui.TextUnformatted($"Last reply {When(record.LastReplyUtc)}: {record.LastReply}");
        if (record.Chat.Count == 0)
            ImGui.TextDisabled("No conversation is saved with them.");
    }

    private static string When(DateTime? utc) => utc is { } time && time != default ? time.ToLocalTime().ToString("g") : "-";
}
