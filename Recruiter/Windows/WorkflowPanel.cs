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
    Configuration config, ContactHistory history, NextUpPanel nextUp, MessageSender sender, CompanyInviter inviter, AiDrafter ai)
{
    private const string DragType = "RecruiterScript";

    private static float NumberGap => 3 * ImGuiHelpers.GlobalScale;
    private static float StepGap => 12 * ImGuiHelpers.GlobalScale;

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
    private MessageTemplate? dragged;

    // The message the user picked to send, until it is sent or other players are selected.
    private string? picked;
    private string pickedFor = string.Empty;
    private List<Prospect> recipients = [];

    // Changes to the list of scripts wait until it has been drawn.
    private Action? change;

    /// <summary>Raised with the players when messages to them, or an invite, are on their way.</summary>
    public event Action<List<Prospect>>? Sent;

    /// <summary>Raised when the user is done with the player shown.</summary>
    public event Action? MoveOn;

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

    /// <param name="player">The one player to show the workflow for. Null when several are selected.</param>
    /// <param name="selected">The players selected in the list.</param>
    public void Draw(Prospect? player, List<Prospect> selected)
    {
        using var wrap = ImRaii.TextWrapPos(0f);
        recipients = selected.Count > 0 ? selected : player != null ? [player] : [];
        var audience = string.Join('|', recipients.Select(p => p.Key));
        if (audience != pickedFor)
            picked = null;
        pickedFor = audience;

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) && !ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            dragged = null;
        DrawTracker(player);
        if (change != null)
        {
            change();
            change = null;
            saveNeeded = true;
        }

        DrawEditor();
        if (player != null && history.IsWaiting(player.Key))
            DrawReply(player, history.Find(player.Key)!);

        if (!saveNeeded)
            return;
        config.Save();
        saveNeeded = false;
    }

    private void DrawTracker(Prospect? player)
    {
        var record = player == null ? null : history.Find(player.Key);
        var current = recipients.Count == 0 ? Workflow.Finished : Workflow.Current(record, config.Messages, config.Answers);
        var upNext = recipients.Count == 0 ? Workflow.Finished : Workflow.UpNext(record, config.Messages, config.Answers);
        var choice = picked ?? current switch
        {
            Workflow.Recruit or Workflow.Welcome or Workflow.Finished or Workflow.AwaitingReply or Workflow.NeedsAnswer => string.Empty,
            _ => nextUp.PickFor(current)?.Id ?? string.Empty,
        };
        ImGui.TextUnformatted(recipients.Count == 0 ? "Workflow" : $"Workflow for {Audience(recipients)}");
        if (player != null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(Describe(record));
        }

        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var steps = Workflow.Steps(config.Messages);
        foreach (var step in steps)
        {
            var versions = Workflow.Versions(config.Messages, step);
            var width = versions.Sum(v => ImGui.CalcTextSize(Label(v)).X + StepGap + (ImGui.GetFrameHeight() * 1.5f)) + (60 * ImGuiHelpers.GlobalScale);
            if (step > 1)
                Arrow(right, width);
            DrawStep(versions, step, upNext, record, choice);
        }

        if (steps.Count > 0)
            ImGui.SameLine(0, StepGap);
        if (ImGui.SmallButton("+ Step"))
            change = () => Add(steps.Count + 1);
        DropTarget(steps.Count + 1);

        // Everything outside the workflow, so that no message is edited anywhere else.
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Not in the workflow:");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Drag a step here to take it out of the workflow. Drag it back up to use it again.");
        DropTarget(0);
        ImGui.SameLine();
        DrawSpecial(SpecialScripts.FollowUp, "Follow-up", choice, Idle, "Offered once, a day after a message nobody answered.");
        foreach (var script in config.Messages.Where(m => m.Step == 0))
        {
            ImGui.SameLine();
            DrawScript(script, choice, Idle);
        }

        // Their reply needs its own answer, which has its own Send button below.
        if (choice.Length > 0 || record?.Waiting != true)
            DrawSendButton(choice);
        var waitsToJoin = record is { Status: ContactStatus.Invited, Waiting: false };
        if ((current == Workflow.AwaitingReply || waitsToJoin) && picked == null && player != null)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Yellow, waitsToJoin ? $"Invited. Waiting for {player.Name} to join."
                : upNext == Workflow.Recruit ? $"Waiting for {player.Name} to reply."
                : $"Step {upNext} is up next, once {player.Name} replies.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Go to the next player"))
                MoveOn?.Invoke();
            return;
        }

        ImGui.TextDisabled("Pick a message and press Send. Right-click to edit it, drag to change the order.");
    }

    private void DrawStep(List<MessageTemplate> versions, int step, int current, ContactRecord? record, string choice)
    {
        var isCurrent = step == current;
        var isDone = record != null && versions.Exists(v => Workflow.WasSent(record, v));
        using (ImRaii.PushColor(ImGuiCol.Text, StepColor(isCurrent, isDone)))
        using (ImRaii.PushColor(ImGuiCol.Button, Vector4.Zero))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, ImGui.GetStyle().FramePadding.Y)))
            ImGui.Button($"{step}.###number{step}");
        DragSource(versions[0]);
        DropTarget(step);
        foreach (var version in versions)
        {
            // The number belongs to the first message, so it sits right next to it.
            ImGui.SameLine(0, version == versions[0] ? NumberGap : StepGap);
            DrawScript(version, choice, StepColor(isCurrent, record != null && Workflow.WasSent(record, version)));
        }

        if (!isDone)
            return;
        ImGui.SameLine();
        ImGui.TextColored(Theme.Green, "(done)");
    }

    private void DrawScript(MessageTemplate script, string choice, Vector4 color)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color))
        {
            if (ImGui.RadioButton($"{Label(script)}###script{script.Id}", choice == script.Id))
            {
                picked = script.Id;
                if (script.Step > 0)
                    nextUp.PickVersion(script);
            }
        }

        Interact(script);
    }

    private static string Label(MessageTemplate script) => script.Text.Trim().Length > 0 ? script.Title : $"{script.Title} (empty)";

    private void DrawSpecial(string id, string label, string choice, Vector4 color, string hint)
    {
        using (ImRaii.PushColor(ImGuiCol.Text, color))
        {
            if (ImGui.RadioButton($"{label}###special{id}", choice == id))
                picked = id;
        }

        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{hint} Right-click to edit or send.");
        using var popup = ImRaii.ContextPopupItem($"menu{id}");
        if (!popup)
            return;
        if (ImGui.MenuItem("Edit"))
            Edit(id);
        DrawSendItem(id);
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
    public void DrawPlayerItems(Prospect player)
    {
        var special = new MessageTemplate { Title = SpecialScripts.HowToAccept, Text = config.HowToAcceptText, Id = SpecialScripts.HowToAccept };
        foreach (var script in config.Messages.Prepend(special).Where(s => s.Text.Trim().Length > 0))
        {
            var (to, problem) = Check(script.Id, [player]);
            using var id = ImRaii.PushId(script.Id);
            if (ImGui.MenuItem(problem.Length > 0 ? $"Send {script.Title} ({problem})" : $"Send {script.Title}", string.Empty, false, problem.Length == 0))
                Send(script.Id, to);
            if (!ImGui.IsItemHovered())
                continue;
            using var tooltip = ImRaii.Tooltip();
            using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(TellBuilder.Fill(script.Text, player.Name, player.World));
        }
    }

    private void DrawSendItem(string id)
    {
        var (to, problem) = Check(id, recipients);
        using (ImRaii.Disabled(problem.Length > 0))
        {
            if (ImGui.MenuItem(problem.Length > 0 ? $"Send ({problem})" : $"Send to {Audience(to)}"))
                Send(id, to);
        }
    }

    private void DrawSendButton(string choice)
    {
        var (to, problem) = Check(choice, recipients);
        var name = config.Messages.Find(s => s.Id == choice)?.Title ?? choice;
        using (ImRaii.Disabled(problem.Length > 0))
        using (ImRaii.PushColor(ImGuiCol.Button, Theme.Green with { W = 0.45f }))
        {
            if (ImGui.Button($"{(problem.Length > 0 ? "Send" : $"Send {name} to {Audience(to)}")}###send", new Vector2(-1, ImGui.GetFrameHeight() * 1.4f)))
                Send(choice, to);
        }

        if (problem.Length > 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(problem);
    }

    private static string Audience(List<Prospect> players) => players.Count == 1 ? players[0].Name : $"{players.Count} players";

    /// <summary>Who would get a message, and why it cannot be sent if so.</summary>
    private (List<Prospect> To, string Problem) Check(string id, List<Prospect> players)
    {
        if (id.Length == 0)
            return ([], players.Count == 0 ? "select a player first" : "pick a message first");
        var script = config.Messages.Find(s => s.Id == id);
        var to = players.FindAll(p => !history.IsDoNotContact(p.Key) && !(script?.OnlyNew == true && history.WasContacted(p.Key)));
        var problem = players.Count == 0 ? "select a player first"
            : nextUp.IsBusy ? "wait until the current search or message is done"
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
        nextUp.ClearPicks();
        Sent?.Invoke(to);
        picked = null;
    }

    private string TextOf(string id) => config.Messages.Find(s => s.Id == id)?.Text ?? id switch
    {
        SpecialScripts.Recruit => config.InviteMessage,
        SpecialScripts.FollowUp => config.FollowUpText,
        SpecialScripts.HowToAccept => config.HowToAcceptText,
        _ => config.WelcomeText,
    };

    /// <summary>The menu, dragging and tooltip of the script that was just drawn.</summary>
    private void Interact(MessageTemplate script)
    {
        // First, because the menu draws items of its own.
        var hovered = ImGui.IsItemHovered();
        DragSource(script);
        DropTarget(script.Step);
        DrawMenu(script);
        if (!hovered || dragged != null)
            return;

        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(script.Text.Length > 0 ? script.Text : "This message is empty, so the workflow skips it.");
        ImGui.TextDisabled(script.Step > 0 && Workflow.Versions(config.Messages, script.Step).Count > 1
            ? "Versions take turns so you can compare them on the scoreboard. Right-click to edit or send, drag to move."
            : "Right-click to edit or send. Drag to move.");
    }

    private void DrawMenu(MessageTemplate script)
    {
        using var popup = ImRaii.ContextPopupItem($"menu{script.Id}");
        if (!popup)
            return;

        if (ImGui.MenuItem("Edit"))
            Edit(script.Id);
        DrawSendItem(script.Id);
        ImGui.Separator();
        if (script.Step > 0)
        {
            if (ImGui.MenuItem("Add another version to compare"))
                change = () => Add(script.Step);
            if (Workflow.Versions(config.Messages, script.Step).Count > 1 && ImGui.MenuItem("Make this its own step"))
                change = () => Workflow.Split(config.Messages, script);
            if (ImGui.MenuItem("Take out of the workflow"))
                change = () => Workflow.Remove(config.Messages, script);
        }
        else if (ImGui.MenuItem("Add to the workflow"))
        {
            change = () => Workflow.Move(config.Messages, script, int.MaxValue);
        }

        using (var others = ImRaii.Menu("Compare with"))
        {
            if (others)
            {
                foreach (var step in Workflow.Steps(config.Messages).Where(s => s != script.Step))
                {
                    var names = string.Join(", ", Workflow.Versions(config.Messages, step).Select(v => v.Title));
                    if (ImGui.MenuItem($"{step}. {names}###join{step}"))
                        change = () => Workflow.Join(config.Messages, script, step);
                }
            }
        }

        using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
        {
            if (ImGui.MenuItem("Delete (hold Ctrl)"))
                change = () => Delete(script);
        }
    }

    private void DragSource(MessageTemplate script)
    {
        using var source = ImRaii.DragDropSource();
        if (!source)
            return;
        dragged = script;
        ImGui.SetDragDropPayload(DragType, [1]);
        var names = script.Step > 0 ? Workflow.Versions(config.Messages, script.Step).Select(v => v.Title) : [script.Title];
        ImGui.TextUnformatted($"Move {string.Join(" / ", names)}");
    }

    /// <summary>Lets a script be dropped on the item that was just drawn, to take over its place. 0 takes it out.</summary>
    private unsafe void DropTarget(int position)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target || ImGui.AcceptDragDropPayload(DragType).Handle == null || dragged is not { } script)
            return;
        if (position > 0)
            change = () => Workflow.Move(config.Messages, script, position);
        else
            change = () => Workflow.Versions(config.Messages, script.Step).ForEach(v => Workflow.Remove(config.Messages, v));
    }

    private void Add(int step)
    {
        var script = new MessageTemplate { Title = Workflow.UniqueTitle(config.Messages, "New message"), Step = step };
        config.Messages.Add(script);
        Workflow.Tidy(config.Messages);
        Edit(script.Id);
    }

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
        ImGui.Separator();
        if (script != null)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Name");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(250 * ImGuiHelpers.GlobalScale);
            ImGui.InputText("##title", ref title, 40);
            if (ImGui.IsItemDeactivatedAfterEdit())
                FinishTitle();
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

    /// <summary>Goes on to the next step, on a new line when it does not fit.</summary>
    private static void Arrow(float right, float nextWidth)
    {
        ImGui.SameLine(0, StepGap);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(">");
        if (ImGui.GetItemRectMax().X + nextWidth < right)
            ImGui.SameLine(0, StepGap);
    }

    private static Vector4 StepColor(bool isCurrent, bool isDone) =>
        isDone ? Theme.Green : isCurrent ? Theme.Yellow : Idle;

    private static Vector4 Idle => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];

    private static string Describe(ContactRecord? record) => record switch
    {
        null => "Not contacted yet",
        { DoNotContact: true } => "Do not contact",
        { Status: ContactStatus.Joined } => "Joined!",
        { Waiting: true } => "They replied, your turn",
        { Status: ContactStatus.Invited } => "Invited, waiting for them to accept",
        _ => "Waiting for their reply",
    };

    private void DrawReply(Prospect player, ContactRecord record)
    {
        ImGui.TextColored(Theme.Lavender, $"{player.Name} said: {record.LastReply}");
        var id = NextUp.ReplyId(player.Key, record);
        var place = Workflow.Current(record, config.Messages, config.Answers);
        if (place > Workflow.Finished && ownAnswerFor != id)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Green, place == Workflow.Recruit ? "That sounds like a yes!" : "The next step fits what they said.");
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
            ImGui.TextColored(Theme.Yellow, "No step fits this, so here is a reply to look over. Edit it, send it or skip it.");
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
