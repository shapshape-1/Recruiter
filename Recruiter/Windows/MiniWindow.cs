using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Recruiter.Core;
using Recruiter.Game;

namespace Recruiter.Windows;

/// <summary>A small window to keep on screen while playing.</summary>
public sealed class MiniWindow : Window
{
    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly NextUpPanel nextUp;
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly Action openMain;

    public MiniWindow(Configuration config, ContactHistory history, NextUpPanel nextUp, MessageSender sender, CompanyInviter inviter, Action openMain)
        : base("Recruiter mini###RecruiterMini", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse)
    {
        this.config = config;
        this.history = history;
        this.nextUp = nextUp;
        this.sender = sender;
        this.inviter = inviter;
        this.openMain = openMain;
        IsOpen = config.ShowMini;
        RespectCloseHotkey = false;
        Size = new Vector2(360, 150);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(260, 140),
            MaximumSize = new Vector2(900, 300),
        };
    }

    public override bool DrawConditions() => Plugin.PlayerState.IsLoaded;

    public override void OnOpen() => Remember(true);

    public override void OnClose() => Remember(false);

    public override void Draw()
    {
        var waiting = history.WaitingCount;
        if (waiting > 0)
            ImGui.TextColored(Theme.Lavender, waiting == 1 ? "1 reply" : $"{waiting} replies");
        else
            ImGui.TextDisabled("No replies waiting");
        ImGui.SameLine();
        if (ImGui.SmallButton("Open list"))
            openMain();
        if (sender.IsSending || inviter.IsRunning)
        {
            ImGui.SameLine();
            ImGui.TextUnformatted(sender.IsSending ? sender.Status : inviter.Status);
        }

        nextUp.Draw();
    }

    private void Remember(bool open)
    {
        if (config.ShowMini == open)
            return;
        config.ShowMini = open;
        config.Save();
    }
}
