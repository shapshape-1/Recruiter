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

/// <summary>The editor for saved messages, an editable answer to what a player said, and the send items of the right-click menu.</summary>
public sealed class WorkflowPanel(
    Configuration config, ContactHistory history, NextUpPanel nextUp, MessageSender sender, CompanyInviter inviter, AiDrafter ai)
{
    private string answeringId = string.Empty;
    private QuickAnswer? answer;
    private QuickAnswer? suggested;
    private bool useSaved;

    // The reply for which the user wants to write something else than the step that fits.
    private string ownAnswerFor = string.Empty;
    private bool saveNeeded;
    private string editing = string.Empty;
    private string title = string.Empty;
    private bool focusEditor;

    // The message picked for the Send button, until it is sent.
    private string? picked;

    // Changes to the list of scripts wait until it has been drawn.
    private Action? change;

    /// <summary>Raised with the players when messages to them, or an invite, are on their way.</summary>
    public event Action<List<Prospect>>? Sent;

    /// <summary>Raised when the user leaves a reply for later.</summary>
    public event Action? Skipped;

    /// <summary>Opens the editor for a script, or for one of the <see cref="SpecialScripts"/>.</summary>
    public void Edit(string id)
    {
        FinishTitle();
        editing = id;
        title = config.Messages.Find(s => s.Id == id)?.Title ?? id;
        focusEditor = true;
    }

    /// <summary>Adds an empty message and opens it.</summary>
    public void Add() => change = () =>
    {
        var script = new MessageTemplate { Title = Workflow.UniqueTitle(config.Messages, "New message") };
        config.Messages.Add(script);
        Workflow.Tidy(config.Messages);
        Edit(script.Id);
    };

    /// <param name="player">The player whose reply to answer, if they wait for one.</param>
    /// <param name="selected">Who the Send button is for. Null leaves the button out.</param>
    public void Draw(Prospect? player, List<Prospect>? selected)
    {
        using var wrap = ImRaii.TextWrapPos(0f);
        if (change != null)
        {
            change();
            change = null;
            saveNeeded = true;
        }

        DrawEditor();
        if (selected != null)
        {
            DrawSendRow(selected);
            ImGui.Separator();
        }

        if (player != null && history.IsWaiting(player.Key))
        {
            DrawReply(player, history.Find(player.Key)!);
            ImGui.Separator();
        }

        if (!saveNeeded)
            return;
        config.Save();
        saveNeeded = false;
    }

    /// <summary>Opens the suggested reply to what this player said last, even when a step fits too.</summary>
    /// <returns>True when it was clicked.</returns>
    public bool DrawReplyItem(Prospect player)
    {
        var record = history.Find(player.Key);
        var ready = record is { Waiting: true, DoNotContact: false };
        var clicked = ImGui.MenuItem(ready ? "Recommended response" : "Recommended response (nothing to answer)", string.Empty, false, ready);
        if (!ready)
            return false;
        if (ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted($"{player.Name} said: {record!.LastReply}");
            if (record.Draft.Length > 0)
                ImGui.TextUnformatted($"\nSuggested: {TellBuilder.Fill(record.Draft, player.Name, player.World)}");
            ImGui.TextDisabled("Click to edit it and send it.");
        }

        if (!clicked)
            return false;
        ownAnswerFor = NextUp.ReplyId(player.Key, record!);
        useSaved = false;
        return true;
    }

    /// <summary>One item for each saved message, to send it to the player whose menu is open.</summary>
    /// <param name="players">That player, or everyone selected when they are one of several.</param>
    public void DrawPlayerItems(Prospect player, List<Prospect> players)
    {
        MessageTemplate[] special =
        [
            new() { Title = SpecialScripts.HowToAccept, Text = config.HowToAcceptText, Id = SpecialScripts.HowToAccept },
            new() { Title = SpecialScripts.FollowUp, Text = config.FollowUpText, Id = SpecialScripts.FollowUp },
        ];
        foreach (var script in config.Messages.Concat(special).Where(s => s.Text.Trim().Length > 0))
        {
            var (to, problem) = Check(script.Id, players);
            var label = players.Count > 1 ? $"Send {script.Title} to {Audience(to)}" : $"Send {script.Title}";
            using var id = ImRaii.PushId(script.Id);
            if (ImGui.MenuItem(problem.Length > 0 ? $"Send {script.Title} ({problem})" : label, string.Empty, false, problem.Length == 0))
                Send(script.Id, to);
            if (!ImGui.IsItemHovered())
                continue;
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(TellBuilder.Fill(script.Text, player.Name, player.World));
        }
    }

    /// <summary>Picks a message and sends it to everyone selected.</summary>
    private void DrawSendRow(List<Prospect> selected)
    {
        var written = config.Messages.FindAll(s => s.Text.Trim().Length > 0);
        var script = written.Find(s => s.Id == picked) ?? nextUp.PickFor(1) ?? written.FirstOrDefault();
        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("##pick", script?.Title ?? "No messages yet"))
        {
            if (combo)
            {
                foreach (var option in written)
                {
                    if (ImGui.Selectable($"{option.Title}###pick{option.Id}", option == script))
                        picked = option.Id;
                }
            }
        }

        if (script != null && ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(script.Text);
        }

        ImGui.SameLine();
        var (to, problem) = script == null ? ([], "write a message first")
            : selected.Count == 0 ? ([], "select one or more players first")
            : Check(script.Id, selected);
        using (ImRaii.Disabled(problem.Length > 0))
        using (ImRaii.PushColor(ImGuiCol.Button, Theme.Green with { W = 0.45f }))
        {
            if (ImGui.Button($"{(problem.Length > 0 ? $"Send ({problem})" : $"Send {script!.Title} to {Audience(to)}")}###send", new Vector2(-1, 0)))
                Send(script!.Id, to);
        }
    }

    private static string Audience(List<Prospect> players) => players.Count == 1 ? players[0].Name : $"{players.Count} players";

    /// <summary>Who would get a message, and why it cannot be sent if so.</summary>
    private (List<Prospect> To, string Problem) Check(string id, List<Prospect> players)
    {
        var script = config.Messages.Find(s => s.Id == id);
        var to = players.FindAll(p => !history.IsDoNotContact(p.Key) && !(script?.OnlyNew == true && history.WasContacted(p.Key)));
        var problem = nextUp.IsBusy ? "wait until the current search or message is done"
            : TextOf(id).Trim().Length == 0 ? "this message is empty"
            : to.Count == 0 ? "already contacted, or marked do not contact"
            : string.Empty;
        return (to, problem);
    }

    private void Send(string id, List<Prospect> to)
    {
        FinishTitle();
        config.Save();
        inviter.ClearStatus();
        sender.Send(to, config.Messages.Find(s => s.Id == id) ?? new MessageTemplate { Title = id, Text = TextOf(id) });
        if (!sender.IsSending)
            return;
        picked = null;
        Sent?.Invoke(to);
    }

    private string TextOf(string id) => config.Messages.Find(s => s.Id == id)?.Text ?? id switch
    {
        SpecialScripts.Recruit => config.InviteMessage,
        SpecialScripts.FollowUp => config.FollowUpText,
        SpecialScripts.HowToAccept => config.HowToAcceptText,
        _ => config.WelcomeText,
    };

    private void Delete(MessageTemplate script)
    {
        config.Messages.Remove(script);
        Workflow.Tidy(config.Messages);
        if (editing == script.Id)
            editing = string.Empty;
    }

    private void DrawEditor()
    {
        if (editing.Length == 0)
            return;

        var script = config.Messages.Find(s => s.Id == editing);
        if (script == null && editing is not (SpecialScripts.Recruit or SpecialScripts.FollowUp or SpecialScripts.Welcome or SpecialScripts.HowToAccept))
        {
            editing = string.Empty;
            return;
        }

        // Its own area, so typing here never mixes with the answer box below. The ID is new for each script,
        // because a text box keeps what was typed until it is left.
        using var id = ImRaii.PushId($"edit{editing}");
        if (script != null)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Name");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(250 * ImGuiHelpers.GlobalScale);
            ImGui.InputText("##title", ref title, 40);
            if (ImGui.IsItemDeactivatedAfterEdit())
                FinishTitle();
            ImGui.SameLine();
            DrawPlace(script);
            if (script.Step == 0)
            {
                ImGui.SameLine();
                var onlyNew = script.OnlyNew;
                if (ImGui.Checkbox("Skip players already contacted", ref onlyNew))
                {
                    script.OnlyNew = onlyNew;
                    saveNeeded = true;
                }
            }
        }
        else
        {
            ImGui.TextUnformatted(editing switch
            {
                SpecialScripts.Recruit => "Invite message: sent right after the Free Company invite",
                SpecialScripts.FollowUp => "Follow-up: offered once, a day after a message nobody answered. Empty turns it off.",
                SpecialScripts.HowToAccept => "How to accept the invite: for anyone who asks what to do. Empty hides it.",
                _ => "Welcome message: goes to Free Company chat, where everyone can see it.",
            });
        }

        ImGui.SameLine();
        var close = ImGui.Button("Done");
        if (script != null)
        {
            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (ImGui.Button("Delete"))
                    change = () => Delete(script);
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("Hold Ctrl and click to delete this message.");
        }

        if (focusEditor)
            ImGui.SetKeyboardFocusHere();
        focusEditor = false;
        var text = TextOf(editing);
        if (WrappedBox.Draw("##text", ref text, TellBuilder.MaxBytes, new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
        {
            if (script != null)
                script.Text = text;
            else if (editing == SpecialScripts.Recruit)
                config.InviteMessage = text;
            else if (editing == SpecialScripts.FollowUp)
                config.FollowUpText = text;
            else if (editing == SpecialScripts.HowToAccept)
                config.HowToAcceptText = text;
            else
                config.WelcomeText = text;
        }

        saveNeeded |= ImGui.IsItemDeactivatedAfterEdit();
        ImGui.TextDisabled("Saved automatically. {first} becomes their first name.");
        ImGui.Separator();
        if (!close)
            return;
        FinishTitle();
        editing = string.Empty;
        saveNeeded = true;
    }

    /// <summary>Lets the user choose when the big button suggests this message.</summary>
    private void DrawPlace(MessageTemplate script)
    {
        ImGui.SetNextItemWidth(230 * ImGuiHelpers.GlobalScale);
        using var combo = ImRaii.Combo("##place", script.Step == 0 ? "Only when I send it" : $"Suggested as message {script.Step}");
        if (!combo)
        {
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("When the big button suggests this message.\nMessages in the same place take turns, so the scoreboard can compare them.");
            return;
        }

        if (ImGui.Selectable("Only when I send it", script.Step == 0))
            change = () => Workflow.Remove(config.Messages, script);
        var steps = Workflow.Steps(config.Messages);
        foreach (var step in steps)
        {
            var others = string.Join(", ", Workflow.Versions(config.Messages, step).Where(v => v != script).Select(v => v.Title));
            if (ImGui.Selectable($"Message {step}{(others.Length > 0 ? $", taking turns with {others}" : string.Empty)}###place{step}", script.Step == step) && script.Step != step)
                change = () => Workflow.Join(config.Messages, script, step);
        }

        if (script.Step == 0 && ImGui.Selectable($"Message {steps.Count + 1}, after the others"))
            change = () => Workflow.Move(config.Messages, script, int.MaxValue);
        if (script.Step > 0 && Workflow.Versions(config.Messages, script.Step).Count > 1 && ImGui.Selectable("On its own, right after this one"))
            change = () => Workflow.Split(config.Messages, script);
        if (script.Step > 1 && ImGui.Selectable("One place earlier"))
            change = () => Workflow.Move(config.Messages, script, script.Step - 1);
    }

    /// <summary>Applies a new name once it is complete, so half-typed ones never reach the scoreboard.</summary>
    private void FinishTitle()
    {
        if (config.Messages.Find(s => s.Id == editing) is not { } script || title == script.Title)
            return;
        title = Workflow.UniqueTitle(config.Messages, title, script);
        history.RenameScript(script.Title, title);
        script.Title = title;
        saveNeeded = true;
    }

    private void DrawReply(Prospect player, ContactRecord record)
    {
        ImGui.TextColored(Theme.Lavender, $"{player.Name} said: {record.LastReply}");
        var id = NextUp.ReplyId(player.Key, record);
        var place = Workflow.Current(record, config.Messages, config.Answers);
        // Without the big button for them, for example after Skip, there is only the answer below.
        var next = nextUp.Player?.Key == player.Key ? nextUp.PickFor(place) : null;
        if ((place == Workflow.Recruit || next != null) && ownAnswerFor != id)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Green, place == Workflow.Recruit ? "That sounds like a yes!" : $"{next!.Title} fits what they said. Press the big button to send it.");
            ImGui.SameLine();
            if (place == Workflow.Recruit)
            {
                using (ImRaii.Disabled(nextUp.IsBusy))
                using (ImRaii.PushColor(ImGuiCol.Button, Theme.Blue with { W = 0.45f }))
                {
                    if (ImGui.Button($"Invite {player.Name} to FC###invite"))
                    {
                        inviter.ClearStatus();
                        inviter.Start(player);
                        Sent?.Invoke([player]);
                    }
                }

                // They may have asked something as well, so keep the answer in view.
                if (record.Draft.Length > 0)
                {
                    DrawAnswers(player, record);
                    return;
                }

                ImGui.SameLine();
            }

            if (ImGui.SmallButton("Write something else"))
                ownAnswerFor = id;
            return;
        }

        if (place == Workflow.NeedsAnswer)
            ImGui.TextColored(Theme.Yellow, "Here is a reply to look over. Edit it, send it or skip it.");
        DrawAnswers(player, record);
    }

    private void DrawSkip(Prospect player)
    {
        ImGui.SameLine();
        if (!ImGui.Button("Skip"))
            return;
        ownAnswerFor = string.Empty;
        nextUp.SkipReply(player);
        Skipped?.Invoke();
    }

    private void DrawAnswers(Prospect player, ContactRecord record)
    {
        // Suggest again for every new reply, but never while the user is choosing for the current one.
        var id = $"{player.Key} {record.LastReplyUtc?.Ticks}";
        if (id != answeringId)
        {
            answeringId = id;
            useSaved = false;
            answer = suggested = QuickAnswer.Match(record.LastReply, config.Answers) ?? config.Answers.Find(a => a.Fallback);
        }

        if (answer != null && !config.Answers.Contains(answer))
            answer = null;

        if (ai.IsWriting(player.Key))
            ImGui.TextColored(Theme.Blue, "The AI is writing a reply...");
        else if (ai is { IsOn: true, Failed: true })
        {
            ImGui.TextColored(Theme.Amber, ai.Status);
            ImGui.SameLine();
            if (ImGui.SmallButton("Try again"))
                ai.Retry();
        }

        if (record.Draft.Length > 0 && !useSaved)
        {
            DrawDraft(player, record);
            return;
        }

        if (record.Draft.Length > 0 && ImGui.SmallButton("Back to the AI reply"))
            useSaved = false;

        ImGui.TextUnformatted(suggested == null ? "Answers" : $"Best answer: {suggested.Title}. Pick another if it does not fit, and similar messages will get that one next time.");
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
            DrawSkip(player);
            return;
        }

        // Edits go straight into the saved answer, so the next person gets the improved version.
        var text = answer.Text;
        if (WrappedBox.Draw($"###answerText{config.Answers.IndexOf(answer)}", ref text, TellBuilder.MaxBytes,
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
                if (answer != suggested)
                    QuickAnswer.Learn(record.LastReply, answer, config.Answers);
                sender.Send([player], new MessageTemplate { Title = $"Answer: {answer.Title}", Text = answer.Text });
            }
        }

        DrawSkip(player);
        ImGui.SameLine();
        ImGui.TextDisabled("Edits are saved for next time. {first} becomes their name.");
    }

    private void DrawDraft(Prospect player, ContactRecord record)
    {
        ImGui.TextUnformatted("AI reply. Change anything you like, then send it.");
        var text = record.Draft;
        if (WrappedBox.Draw($"###draft{player.Key}{record.LastReplyUtc?.Ticks}", ref text, TellBuilder.MaxBytes,
                new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
            record.Draft = text.Length > 0 ? text : " ";
        saveNeeded |= ImGui.IsItemDeactivatedAfterEdit();

        using (ImRaii.Disabled(nextUp.IsBusy || record.Draft.Trim().Length == 0 || record.DoNotContact))
        using (ImRaii.PushColor(ImGuiCol.Button, Theme.Green with { W = 0.45f }))
        {
            if (ImGui.Button($"Send to {player.Name}###sendDraft"))
            {
                nextUp.RememberStyle(player);
                inviter.ClearStatus();
                sender.Send([player], new MessageTemplate { Title = SpecialScripts.AiReply, Text = record.Draft });
            }
        }

        DrawSkip(player);
        ImGui.SameLine();
        if (ImGui.Button("Write another"))
            ai.Redo(player.Key);
        ImGui.SameLine();
        if (ImGui.Button("Use a saved answer"))
            useSaved = true;
        ImGui.SameLine();
        ImGui.TextDisabled("{first} becomes their name.");
    }
}
