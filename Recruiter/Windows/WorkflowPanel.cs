using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Recruiter.Core;
using Recruiter.Game;

namespace Recruiter.Windows;

/// <summary>Shows where a player is in the workflow and, below it, an editable answer to what they asked.</summary>
public sealed class WorkflowPanel(
    Configuration config, ContactHistory history, NextUpPanel nextUp, MessageSender sender, CompanyInviter inviter)
{
    private string answeringId = string.Empty;
    private QuickAnswer? answer;
    private bool saveNeeded;

    /// <summary>Raised when the user wants to add a step to the workflow.</summary>
    public event Action? AddStepRequested;

    public void Draw(Prospect? player)
    {
        DrawTracker(player);
        if (player != null && history.IsWaiting(player.Key))
            DrawAnswers(player, history.Find(player.Key)!);

        if (!saveNeeded)
            return;
        config.Save();
        saveNeeded = false;
    }

    private void DrawTracker(Prospect? player)
    {
        var record = player == null ? null : history.Find(player.Key);
        var current = player == null ? Workflow.Finished : Workflow.Current(record, config.Messages);
        ImGui.TextUnformatted(player == null ? "Workflow" : $"Workflow for {player.Name}");
        if (player != null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(Describe(record));
        }

        var number = 1;
        foreach (var step in Workflow.Steps(config.Messages))
        {
            if (number > 1)
                Arrow();
            var versions = Workflow.Versions(config.Messages, step);
            DrawStep($"{number++}.", versions, step, current, record);
        }

        if (number > 1)
            Arrow();
        var done = record?.Status is ContactStatus.Invited or ContactStatus.Joined;
        ImGui.TextColored(StepColor(current == Workflow.Recruit, done), $"{number}. Recruit{(done ? " (done)" : string.Empty)}");
        ImGui.SameLine();
        if (ImGui.SmallButton("+ Step"))
            AddStepRequested?.Invoke();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Add a message to the workflow, before Recruit.");
    }

    private void DrawStep(string number, List<MessageTemplate> versions, int step, int current, ContactRecord? record)
    {
        var isCurrent = step == current;
        var isDone = record != null && step <= record.Step;
        var color = StepColor(isCurrent, isDone);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(color, number);
        var pick = nextUp.PickFor(step);
        foreach (var version in versions)
        {
            ImGui.SameLine();
            using (ImRaii.PushColor(ImGuiCol.Text, color))
            {
                if (versions.Count == 1)
                    ImGui.TextUnformatted(version.Title);
                else if (ImGui.RadioButton($"{version.Title}###version{step}{config.Messages.IndexOf(version)}",
                             isDone ? record!.SentScripts.Contains(version.Title) : version == pick) && !isDone)
                    nextUp.PickVersion(step, version.Title);
            }

            if (!ImGui.IsItemHovered())
                continue;
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(version.Text.Length > 0 ? version.Text : "This message is empty, so the workflow skips it.");
            if (versions.Count > 1)
                ImGui.TextDisabled("Versions take turns so you can compare them on the scoreboard. Click one to use it for the next message.");
        }

        if (!isDone)
            return;
        ImGui.SameLine();
        ImGui.TextColored(color, "(done)");
    }

    private static void Arrow()
    {
        ImGui.SameLine();
        ImGui.TextDisabled(">");
        ImGui.SameLine();
    }

    private static Vector4 StepColor(bool isCurrent, bool isDone) =>
        isDone ? Theme.Green : isCurrent ? Theme.Yellow : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];

    private static string Describe(ContactRecord? record) => record switch
    {
        null => "Not contacted yet",
        { DoNotContact: true } => "Do not contact",
        { Status: ContactStatus.Joined } => "Joined!",
        { Waiting: true } => "They replied, your turn",
        { Status: ContactStatus.Invited } => "Invited, waiting for them to accept",
        _ => "Waiting for their reply",
    };

    private void DrawAnswers(Prospect player, ContactRecord record)
    {
        // Suggest again for every new reply, but never while the user is choosing for the current one.
        var id = $"{player.Key} {record.LastReplyUtc?.Ticks}";
        if (id != answeringId)
        {
            answeringId = id;
            answer = QuickAnswer.Match(record.LastReply, config.Answers);
        }

        if (answer != null && !config.Answers.Contains(answer))
            answer = null;

        ImGui.TextColored(Theme.Lavender, $"{player.Name} said: {record.LastReply}");
        ImGui.TextUnformatted("Suggested answers");
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        for (var i = 0; i < config.Answers.Count; i++)
        {
            var option = config.Answers[i];
            var width = ImGui.CalcTextSize(option.Title).X + ImGui.GetFrameHeight() + (ImGui.GetStyle().ItemSpacing.X * 2);
            if (i > 0 && ImGui.GetItemRectMax().X + width < right)
                ImGui.SameLine();
            if (ImGui.RadioButton($"{option.Title}###option{i}", option == answer))
                answer = option;
        }

        if (answer == null)
        {
            ImGui.TextDisabled("No saved answer fits. Pick one to edit and send it, or just type a tell yourself.");
            return;
        }

        // Edits go straight into the saved answer, so the next person gets the improved version.
        var text = answer.Text;
        if (ImGui.InputTextMultiline($"###answerText{config.Answers.IndexOf(answer)}", ref text, TellBuilder.MaxBytes,
                new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
            answer.Text = text;
        saveNeeded |= ImGui.IsItemDeactivatedAfterEdit();

        using (ImRaii.Disabled(nextUp.IsBusy || answer.Text.Trim().Length == 0 || record.DoNotContact))
        using (ImRaii.PushColor(ImGuiCol.Button, Theme.Green with { W = 0.45f }))
        {
            if (ImGui.Button($"Send this answer to {player.Name}###sendAnswer"))
            {
                saveNeeded = true;
                inviter.ClearStatus();
                sender.Send([player], new MessageTemplate { Title = $"Answer: {answer.Title}", Text = answer.Text });
            }
        }

        ImGui.SameLine();
        ImGui.TextDisabled("Edits are saved for next time. {first} becomes their name.");
    }
}
