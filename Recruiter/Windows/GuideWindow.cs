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
        ("No", Theme.Green, "You have not messaged them yet. Good to go!"),
        ("Yes", Theme.Red, "You already messaged them. The name of the message is next to it."),
        ("Yes (other officer)", Theme.Red, "Another officer already messaged them. This comes from a list you imported."),
        ("Unconfirmed", Theme.Amber, "Your message may not have arrived. They could be offline, busy or in a duty."),
        ("Do not contact", Theme.Red, "They said no. Recruiter will not message or invite them."),
        ("Your turn", Theme.Lavender, "They wrote to you. Send them an answer."),
        ("Their turn", new Vector4(0.6f, 0.6f, 0.6f, 1f), "You wrote last. Wait for them to answer."),
        ("Follow up?", Theme.Amber, "They have not answered for a day or more. You can send one more message."),
        ("Invited", Theme.Blue, "You sent the Free Company invite. They still have to accept it."),
        ("Joined! Welcome them", Theme.Blue, "They are in your FC. Press Welcome in FC chat to say hello."),
        ("Recruited", Theme.Blue, "They are in your FC. You are done!"),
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
        ImGui.TextUnformatted("Not sure what to do? Read the blue Next line above the list. It always tells you the next step.");
        ImGui.Spacing();
        for (var i = 0; i < Guide.Steps.Length; i++)
        {
            ImGui.TextColored(Theme.Blue, $"{i + 1}.");
            ImGui.SameLine();
            ImGui.TextUnformatted(Guide.Steps[i]);
            ImGui.Spacing();
        }

        ImGui.TextDisabled("Be careful: messaging a lot of people in a short time can get you reported for spam.");
    }

    private static void DrawLabels()
    {
        foreach (var (label, color, text) in Labels)
            DrawEntry(label, color, text);
        ImGui.Separator();
        DrawEntry("Red name", Theme.Red, "They are on a free trial, so they cannot join a Free Company.");
        DrawEntry("Yellow row", Theme.Yellow, "They are AFK (away from keyboard), so they may not answer soon.");
        DrawEntry("Seen 2h ago", new Vector4(0.6f, 0.6f, 0.6f, 1f), "They were last found online 2 hours ago. They are probably offline now.");
        DrawEntry("Fit", Theme.Blue, "How good a match they are, from 0 to 100. Higher is better. Point at the number to see why.");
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
