using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Recruiter.Core;

namespace Recruiter.Windows;

/// <summary>Saved answers, the scoreboard and sharing with other officers.</summary>
public sealed class ToolsWindow : Window
{
    private readonly Configuration config;
    private readonly ContactHistory history;
    private string shareStatus = string.Empty;

    public ToolsWindow(Configuration config, ContactHistory history)
        : base("Recruiter: answers, scoreboard and sharing###RecruiterTools")
    {
        this.config = config;
        this.history = history;
        Size = new Vector2(560, 480);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("tools");
        if (!tabs)
            return;
        using (var tab = ImRaii.TabItem("Answers"))
        {
            if (tab)
                DrawAnswers();
        }

        using (var tab = ImRaii.TabItem("Scoreboard"))
        {
            if (tab)
                DrawScoreboard();
        }

        using (var tab = ImRaii.TabItem("Share"))
        {
            if (tab)
                DrawShare();
        }
    }

    private void DrawAnswers()
    {
        ImGui.TextWrapped("When a reply has one of the keywords, this answer is offered. You still click to send it. An answer without text is never offered, so fill in the ones that fit your Free Company.");
        var changed = false;
        var delete = -1;
        for (var i = 0; i < config.Answers.Count; i++)
        {
            var answer = config.Answers[i];
            using var id = ImRaii.PushId(i);
            var missing = answer.Text.Length == 0 ? " (empty)" : string.Empty;
            if (!ImGui.CollapsingHeader($"{answer.Title}{missing}###answer"))
                continue;

            var title = answer.Title;
            if (ImGui.InputText("Name", ref title, 40))
                answer.Title = title;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            var keywords = answer.Keywords;
            if (ImGui.InputText("Keywords, with commas", ref keywords, 400))
                answer.Keywords = keywords;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            var text = answer.Text;
            if (ImGui.InputTextMultiline("##text", ref text, TellBuilder.MaxBytes, new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
                answer.Text = text;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (ImGui.Button("Delete answer"))
                    delete = i;
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Ctrl and click to delete this answer.");
        }

        if (delete >= 0)
        {
            config.Answers.RemoveAt(delete);
            changed = true;
        }

        if (ImGui.Button("+ Add answer"))
        {
            config.Answers.Add(new QuickAnswer { Title = $"Answer {config.Answers.Count + 1}" });
            changed = true;
        }

        if (changed)
            config.Save();
    }

    private void DrawScoreboard()
    {
        var board = config.Scoreboard;
        using (var table = ImRaii.Table("scores", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner))
        {
            if (table)
            {
                foreach (var header in new[] { "Script", "Sent", "Replies", "Reply rate", "Joined" })
                    ImGui.TableSetupColumn(header);
                ImGui.TableHeadersRow();
                foreach (var (script, stats) in board.Scripts.OrderByDescending(s => s.Value.Sent))
                {
                    var rate = stats.Sent == 0 ? "-" : $"{100 * stats.Replies / stats.Sent}%";
                    foreach (var cell in new[] { script, $"{stats.Sent}", $"{stats.Replies}", rate, $"{stats.Joins}" })
                    {
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(cell);
                    }
                }
            }
        }

        ImGui.Spacing();
        ImGui.TextWrapped(board.BestHour() is { } hour
            ? $"Best hour so far: {DateTime.Today.AddHours(hour):t} to {DateTime.Today.AddHours(hour + 1):t}, with a {100 * board.RepliesByHour[hour] / board.SentByHour[hour]}% reply rate."
            : $"The best hour shows up once you have sent {Scoreboard.MinimumForBestHour} messages in the same hour of the day.");
        ImGui.TextDisabled("A join counts for the first script that player got.");
    }

    private void DrawShare()
    {
        ImGui.TextWrapped("Stop two officers from messaging the same person. Copy your list, send it to another officer (on Discord, for example), and have them import it here. Do the same with theirs. It is a snapshot, so swap again now and then.");
        ImGui.Spacing();
        if (ImGui.Button("Copy my list", ImGuiHelpers.ScaledVector2(160, 0)))
        {
            var contacts = history.Export().ToList();
            ImGui.SetClipboardText(ShareCode.Create(contacts));
            shareStatus = $"Copied {contacts.Count} players.";
        }

        ImGui.SameLine();
        if (ImGui.Button("Import from clipboard", ImGuiHelpers.ScaledVector2(200, 0)))
        {
            if (ShareCode.TryRead(ImGui.GetClipboardText(), out var contacts))
            {
                var added = history.Import(contacts, DateTime.UtcNow);
                config.Save();
                shareStatus = $"Added {added} new players. You already knew {contacts.Count - added}.";
            }
            else
            {
                shareStatus = "The clipboard does not have a Recruiter list.";
            }
        }

        ImGui.TextUnformatted(shareStatus);
        ImGui.Spacing();
        ImGui.TextWrapped("The list holds player names, worlds, contact dates and who asked not to be contacted. It never holds your conversations.");
    }
}
