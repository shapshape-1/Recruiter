using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Recruiter.Core;

namespace Recruiter.Windows;

/// <summary>How to use the plugin.</summary>
public sealed class GuideWindow : Window
{
    private static readonly (string Label, Vector4 Color, string Text)[] Labels =
    [
        ("No", Theme.Green, "Not contacted yet. Good to message."),
        ("Yes", Theme.Red, "Contacted, with the last message they got."),
        ("Unconfirmed", Theme.Amber, "You tried, but the game did not show the message going out."),
        ("Do not contact", Theme.Red, "Recruiter will not message or invite them."),
        ("Your turn", Theme.Lavender, "They replied and are waiting for you."),
        ("Their turn", new Vector4(0.6f, 0.6f, 0.6f, 1f), "You answered. Nothing to do."),
        ("Follow up?", Theme.Amber, "No answer for a day or more. You can send one follow-up."),
        ("Invited", Theme.Blue, "You sent the Free Company invite. Now they have to accept it."),
        ("Joined! Welcome them", Theme.Blue, "They are in. Say hello in FC chat and they leave Talking."),
        ("Recruited", Theme.Blue, "They are in your FC. Nothing left to do."),
    ];

    public GuideWindow()
        : base("How to use Recruiter###RecruiterGuide")
    {
        Size = new Vector2(560, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("guide");
        if (!tabs)
            return;
        Tab("Quick start", DrawSteps);
        Tab("Colors and labels", DrawLabels);
        Tab("Right-click menu", () => DrawPairs(Guide.Menu));
        Tab("Something's wrong", () => DrawPairs(Guide.Problems));
    }

    private static void Tab(string title, Action draw)
    {
        using var tab = ImRaii.TabItem(title);
        if (!tab)
            return;
        using var child = ImRaii.Child("page");
        if (!child)
            return;
        using var wrap = ImRaii.TextWrapPos(0f);
        draw();
    }

    private static void DrawSteps()
    {
        ImGui.TextUnformatted("Everything is on the right-click menu. The Next line above the list always tells you what to do now.");
        ImGui.Spacing();
        for (var i = 0; i < Guide.Steps.Length; i++)
        {
            ImGui.TextColored(Theme.Blue, $"{i + 1}.");
            ImGui.SameLine();
            ImGui.TextUnformatted(Guide.Steps[i]);
            ImGui.Spacing();
        }

        ImGui.TextDisabled("Go easy: lots of messages in a short time can get you reported for spam.");
    }

    private static void DrawLabels()
    {
        foreach (var (label, color, text) in Labels)
            DrawEntry(label, color, text);
        ImGui.Separator();
        DrawEntry("Red name", Theme.Red, "On a free trial, so they cannot join a Free Company.");
        DrawEntry("Yellow row", Theme.Yellow, "AFK right now.");
        DrawEntry("Fit", Theme.Blue, "How good a match they are, from 0 to 100. Hover over the number to see why.");
    }

    private static void DrawPairs(IEnumerable<(string Name, string Text)> entries)
    {
        foreach (var (name, text) in entries)
            DrawEntry(name, Theme.Blue, text);
    }

    private static void DrawEntry(string name, Vector4 color, string text)
    {
        ImGui.TextColored(color, name);
        ImGui.TextUnformatted(text);
        ImGui.Spacing();
    }
}
