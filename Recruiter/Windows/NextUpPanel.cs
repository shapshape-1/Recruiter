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

/// <summary>The one big button. It only suggests: every message and invite needs its own click.</summary>
public sealed class NextUpPanel(
    Configuration config, ContactHistory history, PlayerSearch search, MessageSender sender, CompanyInviter inviter)
{
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(0.25);

    // Ignores a double click, or a click meant for a suggestion that has just been replaced.
    private static readonly TimeSpan ClickGuard = TimeSpan.FromSeconds(0.8);

    private readonly HashSet<string> skipped = [];
    private readonly HashSet<string> picked = [];
    private NextStep? step;
    private DateTime nextRefresh;
    private DateTime changed;

    /// <summary>Raised when the user wants to see a player's conversation.</summary>
    public event Action<string>? ReadRequested;

    /// <summary>The one player selected in the list, who goes first when there is something to do for them.</summary>
    public string? Focus { get; set; }

    /// <summary>Suggest for the people the user is talking with, or else for everyone in the search.</summary>
    public bool Talking
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            nextRefresh = DateTime.MinValue;
        }
    }

    public Prospect? Player => step?.Player;

    public bool IsBusy => search.IsRunning || sender.IsSending || inviter.IsRunning;

    public MessageTemplate? PickFor(int workflowStep) => Workflow.Pick(config.Messages, workflowStep, config.Scoreboard, picked);

    /// <summary>Uses one version of a message for the next send only.</summary>
    public void PickVersion(MessageTemplate version)
    {
        picked.ExceptWith(Workflow.Versions(config.Messages, version.Step).Select(v => v.Id));
        picked.Add(version.Id);
        nextRefresh = DateTime.MinValue;
    }

    /// <summary>Raised with the player who was just messaged or invited.</summary>
    public event Action<Prospect>? Messaged;

    public void ClearPicks() => picked.Clear();

    private static float ButtonHeight => ImGui.GetFrameHeight() * 1.5f;

    public void Draw()
    {
        Refresh();
        var style = ImGui.GetStyle();
        var skipWidth = 60 * ImGuiHelpers.GlobalScale;
        var width = Math.Max(120, ImGui.GetContentRegionAvail().X - skipWidth - style.ItemSpacing.X);
        var current = step;

        using (ImRaii.Disabled(current == null || IsBusy || DateTime.UtcNow - changed < ClickGuard))
        {
            using (ImRaii.PushColor(ImGuiCol.Button, ColorOf(current) with { W = 0.45f }))
            {
                var label = current == null ? "Nothing to do right now" : $"Next: {current.Button}";
                if (ImGui.Button($"{label}###nextUp", new Vector2(width, ButtonHeight)) && current != null)
                    Run(current);
            }

            if (current?.Script != null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                using var tooltip = ImRaii.Tooltip();
                using var wrap = ImRaii.TextWrapPos(400 * ImGuiHelpers.GlobalScale);
                ImGui.TextUnformatted(TellBuilder.Fill(current.Script.Text, current.Player.Name, current.Player.World));
            }

            ImGui.SameLine();
            if (ImGui.Button("Skip", new Vector2(skipWidth, ButtonHeight)) && current != null)
                Skip(current);
        }

        // Always two lines, so the window does not jump when the suggestion changes.
        ImGui.TextUnformatted(OneLine(current?.Why ?? (Talking ? "Nobody is waiting for an answer." : search.Results.Count == 0 ? "Press Find players to get started." : "Refresh later to find more players.")));
        ImGui.TextDisabled(current?.Script == null
            ? OneLine(Explain(current))
            : OneLine("Sends: " + TellBuilder.Fill(current.Script.Text, current.Player.Name, current.Player.World)));
    }

    private static string Explain(NextStep? current) => current?.Action switch
    {
        NextAction.Recruit => "Sends the Free Company invite and explains how to accept it.",
        NextAction.DoNotContact => "Marks them so nobody messages them again. Sends nothing.",
        NextAction.Read => "Opens the conversation. Sends nothing.",
        _ => string.Empty,
    };

    private void Refresh()
    {
        var now = DateTime.UtcNow;
        if (now < nextRefresh)
            return;
        nextRefresh = now + RefreshEvery;

        var next = Decide(now);
        if (next?.Id != step?.Id || next?.Button != step?.Button)
            changed = now;
        step = next;
    }

    private NextStep? Decide(DateTime now)
    {
        var options = new NextStepOptions(config.Messages, config.Answers, config.FollowUpText, config.WelcomeText,
            Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty,
            config.Scoreboard, picked);
        var players = ProspectList.Build(search.Results, _ => true, history, now).FindAll(p => history.IsTalking(p.Key, now) == Talking);
        return (Focus == null ? null : NextUp.Decide(players.FindAll(p => p.Key == Focus), history, options, skipped, now))
               ?? NextUp.Decide(players, history, options, skipped, now);
    }

    /// <summary>Keeps a draft the user rewrote as an example of how they like to sound. Call before sending.</summary>
    public void RememberStyle(Prospect player)
    {
        if (history.Find(player.Key) is not { Draft.Length: > 0 } record || record.Draft.Trim() == record.OriginalDraft)
            return;
        AiExample.Add(config.AiExamples, new AiExample
        {
            Theirs = AiPrompt.HideName(record.LastReply, player.Name),
            Yours = AiPrompt.HideName(record.Draft.Trim(), player.Name),
        });
        config.Save();
    }

    private void Run(NextStep shown)
    {
        // Decide again, so an answer edited a moment ago goes out as it reads now.
        if (Decide(DateTime.UtcNow) is not { } current || current.Id != shown.Id || current.Button != shown.Button)
            return;

        inviter.ClearStatus();
        switch (current.Action)
        {
            case NextAction.Send:
                if (current.Script!.Title == SpecialScripts.AiReply)
                    RememberStyle(current.Player);
                sender.Send([current.Player], current.Script);

                // Not sent, for example because the text is too long: the status line says why.
                if (sender.IsSending)
                {
                    picked.Clear();
                    Messaged?.Invoke(current.Player);
                }
                else
                    ReadRequested?.Invoke(current.Player.Key);
                break;
            case NextAction.Recruit:
                inviter.Start(current.Player);
                Messaged?.Invoke(current.Player);
                break;
            case NextAction.DoNotContact:
                history.SetDoNotContact(current.Player.Key, true, DateTime.UtcNow);
                config.Save();
                break;
            case NextAction.Read:
                ReadRequested?.Invoke(current.Player.Key);
                Skip(current);
                break;
        }

        nextRefresh = DateTime.MinValue;
    }

    /// <summary>Leaves a reply for later. It comes back when they write again.</summary>
    public void SkipReply(Prospect player)
    {
        if (history.Find(player.Key) is { } record)
            skipped.Add(NextUp.ReplyId(player.Key, record));
        nextRefresh = DateTime.MinValue;
    }

    private void Skip(NextStep current)
    {
        skipped.Add(current.Id);
        nextRefresh = DateTime.MinValue;
    }

    private static Vector4 ColorOf(NextStep? current) => current?.Action switch
    {
        NextAction.Recruit => Theme.Blue,
        NextAction.DoNotContact => Theme.Red,
        NextAction.Read => Theme.Lavender,
        _ => Theme.Green,
    };

    private static string OneLine(string text)
    {
        var width = ImGui.GetContentRegionAvail().X;
        if (ImGui.CalcTextSize(text).X <= width)
            return text;
        var fits = Enumerable.Range(1, text.Length).TakeWhile(n => ImGui.CalcTextSize(text[..n] + "...").X <= width).LastOrDefault();
        return text[..fits] + "...";
    }
}
