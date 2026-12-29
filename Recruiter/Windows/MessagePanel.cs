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

/// <summary>The saved messages: their items in the right-click menu, and the editor for them.</summary>
public sealed class MessagePanel(
    Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender, CompanyInviter inviter)
{
    private bool saveNeeded;
    private string editing = string.Empty;
    private string title = string.Empty;
    private bool focusEditor;

    // Changes to the list of scripts wait until it has been drawn.
    private Action? change;

    /// <summary>Raised with the players when messages to them are on their way.</summary>
    public event Action<List<Prospect>>? Sent;

    private QuickAnswer? Goodbye => config.Answers.Find(a => a.Title == SpecialScripts.GoodbyeAnswer);

    public bool IsBusy => search.IsRunning || IsSending;

    /// <summary>Messages do not have to wait for a search. Invites do, because they use the game's search too.</summary>
    public bool IsSending => sender.IsSending || inviter.IsRunning;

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

    /// <summary>Draws the editor while a message is open in it.</summary>
    public void Draw()
    {
        using var wrap = ImRaii.TextWrapPos(0f);
        if (change != null)
        {
            change();
            change = null;
            saveNeeded = true;
        }

        DrawEditor();
        if (!saveNeeded)
            return;
        config.Save();
        saveNeeded = false;
    }

    /// <summary>One item for each saved message, to send it to these players.</summary>
    public void DrawItems(List<Prospect> players)
    {
        MessageTemplate[] special =
        [
            new() { Title = SpecialScripts.HowToAccept, Text = config.HowToAcceptText, Id = SpecialScripts.HowToAccept },
            new() { Title = SpecialScripts.FollowUp, Text = config.FollowUpText, Id = SpecialScripts.FollowUp },

            // Makes no sense for someone who never heard from us, so it is left out for them.
            new() { Title = SpecialScripts.GoodbyeAnswer, Text = players.Exists(p => history.WasContacted(p.Key)) ? TextOf(SpecialScripts.Goodbye) : string.Empty, Id = SpecialScripts.Goodbye },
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
            ImGui.TextUnformatted(TellBuilder.Fill(script.Text, players[0].Name, players[0].World));
        }
    }

    private static string Audience(List<Prospect> players) => players.Count == 1 ? players[0].Name : $"{players.Count} players";

    /// <summary>Who would get a message, and why it cannot be sent if so.</summary>
    private (List<Prospect> To, string Problem) Check(string id, List<Prospect> players)
    {
        var script = config.Messages.Find(s => s.Id == id);

        // Invited players and members are skipped in a group, but can still be messaged one by one.
        var to = players.FindAll(p => !history.IsDoNotContact(p.Key) && !(players.Count > 1 && history.IsSettled(p.Key) && id != SpecialScripts.HowToAccept) && !(script?.OnlyNew == true && history.WasContacted(p.Key))
            && (id != SpecialScripts.Goodbye || history.WasContacted(p.Key)));
        var problem = IsSending ? "wait until the current message or invite is done"
            : TextOf(id).Trim().Length == 0 ? "this message is empty"
            : to.Count == 0 ? "already contacted, invited, recruited, or marked do not contact"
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
        Sent?.Invoke(to);
    }

    private string TextOf(string id) => config.Messages.Find(s => s.Id == id)?.Text ?? id switch
    {
        SpecialScripts.Recruit => config.InviteMessage,
        SpecialScripts.FollowUp => config.FollowUpText,
        SpecialScripts.HowToAccept => config.HowToAcceptText,
        SpecialScripts.Goodbye => Goodbye?.Text ?? string.Empty,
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
        if (script == null && editing is not (SpecialScripts.Recruit or SpecialScripts.FollowUp or SpecialScripts.Welcome or SpecialScripts.HowToAccept)
            && !(editing == SpecialScripts.Goodbye && Goodbye != null))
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
                SpecialScripts.Recruit => "Invite message: sent by itself right after you invite someone",
                SpecialScripts.FollowUp => "Follow-up: for someone who has not answered for a day. Leave it empty to turn it off.",
                SpecialScripts.HowToAccept => "How to accept the invite: for someone who cannot find it. Leave it empty to turn it off.",
                SpecialScripts.Goodbye => "Polite goodbye: for someone who says no. Leave it empty to turn it off.",
                _ => "Welcome message: posted in Free Company chat, where everyone can see it.",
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
                ImGui.SetTooltip("To delete this message, hold Ctrl and click.");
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
            else if (editing == SpecialScripts.Goodbye)
                Goodbye!.Text = text;
            else
                config.WelcomeText = text;
        }

        saveNeeded |= ImGui.IsItemDeactivatedAfterEdit();
        ImGui.TextDisabled("Your changes are saved as you go. Write {first} where their first name should be.");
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
}
