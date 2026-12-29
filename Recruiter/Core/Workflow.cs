using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>
/// The scripts in order. Scripts that share a step number are versions of the same message, to compare against
/// each other. Inviting comes after them, whenever someone says yes.
/// </summary>
public static class Workflow
{
    /// <summary>They said yes, or got every step: time for the Free Company invite, which is not a step.</summary>
    public const int Recruit = int.MaxValue;

    public static List<int> Steps(IEnumerable<MessageTemplate> scripts) =>
        scripts.Where(s => s.Step > 0).Select(s => s.Step).Distinct().Order().ToList();

    public static List<MessageTemplate> Versions(IEnumerable<MessageTemplate> scripts, int step) =>
        scripts.Where(s => s.Step == step).ToList();

    /// <summary>The first step after what they already got.</summary>
    public static int Next(ContactRecord record, IReadOnlyList<MessageTemplate> scripts)
    {
        // Goes by the messages they got, not by step numbers, so moving steps around never repeats one. The first
        // step says hello, which anyone who was contacted in some other way does not need either.
        var reached = scripts.Where(s => WasSent(record, s)).Select(s => s.Step).DefaultIfEmpty().Max();
        return Steps(scripts.Where(s => s.Text.Length > 0)).Skip(1).FirstOrDefault(s => s > reached, Recruit);
    }

    public static bool WasSent(ContactRecord record, MessageTemplate script) =>
        script.Id.Length > 0 && record.SentIds.Contains(script.Id);

    /// <summary>
    /// Numbers the steps 1, 2, 3 without gaps and puts the list in that order. Only the first step is for players
    /// who were never contacted.
    /// </summary>
    public static void Tidy(List<MessageTemplate> scripts) => Apply(scripts, Groups(scripts));

    /// <summary>A name no other script has, because the scoreboard counts by name.</summary>
    public static string UniqueTitle(IEnumerable<MessageTemplate> scripts, string wanted, MessageTemplate? self = null)
    {
        var taken = scripts.Where(s => s != self).Select(s => s.Title)
            .Concat([SpecialScripts.Recruit, SpecialScripts.FollowUp, SpecialScripts.Welcome, SpecialScripts.AiReply, SpecialScripts.HowToAccept]).ToHashSet();
        var title = wanted.Trim().Length > 0 ? wanted.Trim() : "Script";
        var name = title;
        for (var i = 2; taken.Contains(name); i++)
            name = $"{title} {i}";
        return name;
    }

    private static List<List<MessageTemplate>> Groups(List<MessageTemplate> scripts) =>
        scripts.Where(s => s.Step > 0).GroupBy(s => s.Step).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();

    private static void Apply(List<MessageTemplate> scripts, List<List<MessageTemplate>> steps)
    {
        steps.RemoveAll(g => g.Count == 0);
        var ordered = steps.SelectMany(g => g).ToList();
        var others = scripts.Except(ordered).ToList();
        for (var i = 0; i < steps.Count; i++)
        {
            foreach (var script in steps[i])
            {
                script.Step = i + 1;
                script.OnlyNew = i == 0;
            }
        }

        scripts.Clear();
        scripts.AddRange(ordered);
        scripts.AddRange(others);
        AddIds(scripts);
    }

    public static void AddIds(IEnumerable<MessageTemplate> scripts)
    {
        foreach (var script in scripts.Where(s => s.Id.Length == 0))
            script.Id = Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Turns the scripts of version 2 into a workflow. Text the user wrote stays; only untouched names change.
    /// </summary>
    /// <returns>Old names and their new ones, for the contact history.</returns>
    public static Dictionary<string, string> Upgrade(List<MessageTemplate> scripts)
    {
        var renamed = new Dictionary<string, string>();
        var defaults = DefaultScripts.Create();
        foreach (var opening in scripts.Where(s => s.OnlyNew))
            opening.Step = 1;
        if (scripts.Find(s => !s.OnlyNew) is { } info)
            info.Step = 2;

        foreach (var (from, to) in new[] { ("Initiate", defaults[0].Title), ("FC Info", defaults[2].Title) })
        {
            if (scripts.Find(s => s.Title == from) is not { } script || scripts.Exists(s => s.Title == to))
                continue;
            script.Title = to;
            renamed[from] = to;
        }

        var openings = scripts.Count(s => s.Step == 1);
        if (openings < 2 && !scripts.Exists(s => s.Title == defaults[1].Title))
            scripts.Insert(scripts.FindLastIndex(s => s.Step == 1) + 1, defaults[1]);
        return renamed;
    }
}
