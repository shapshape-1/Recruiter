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

    /// <summary>Nothing left to do for this player.</summary>
    public const int Finished = 0;

    /// <summary>A message is out, and nothing is next until they answer it.</summary>
    public const int AwaitingReply = -1;

    /// <summary>They said something no step covers, so it needs an answer of its own.</summary>
    public const int NeedsAnswer = -2;

    /// <summary>They joined, so what is left is a welcome in Free Company chat.</summary>
    public const int Welcome = -3;

    public static List<int> Steps(IEnumerable<MessageTemplate> scripts) =>
        scripts.Where(s => s.Step > 0).Select(s => s.Step).Distinct().Order().ToList();

    public static List<MessageTemplate> Versions(IEnumerable<MessageTemplate> scripts, int step) =>
        scripts.Where(s => s.Step == step).ToList();

    /// <summary>
    /// The step a player is at. After each message that is nothing until they reply, and then only a step if it
    /// fits what they said.
    /// </summary>
    public static int Current(ContactRecord? record, IReadOnlyList<MessageTemplate> scripts, IEnumerable<QuickAnswer> answers)
    {
        if (record == null)
            return Steps(scripts.Where(s => s.Text.Length > 0)).FirstOrDefault(Recruit);
        if (WelcomePost.IsNeeded(record))
            return Welcome;
        if (record is { DoNotContact: true } or { Status: ContactStatus.Invited or ContactStatus.Joined })
            return Finished;
        if (!record.Waiting)
            return AwaitingReply;

        // Someone who said yes does not need the steps in between.
        if (record.Tone == ReplyTone.Yes)
            return Recruit;

        // The word lists cannot tell a general question from one about a topic, but the saved answers can.
        var fits = record.Tone == ReplyTone.Interested && (record.Meaning != null || QuickAnswer.Match(record.LastReply, answers) == null);
        var next = Next(record, scripts);

        // Recruit needs a yes.
        return fits && next != Recruit ? next : NeedsAnswer;
    }

    /// <summary>The step to point at: the current one, or while waiting for them, the one that normally follows.</summary>
    public static int UpNext(ContactRecord? record, IReadOnlyList<MessageTemplate> scripts, IEnumerable<QuickAnswer> answers)
    {
        var current = Current(record, scripts, answers);
        if (current == AwaitingReply)
            return Next(record!, scripts);
        return record is { Status: ContactStatus.Invited, DoNotContact: false } ? Welcome : current;
    }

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

    /// <summary>The version the user picked, or else the one sent least so far, so that each gets a fair test.</summary>
    public static MessageTemplate? Pick(
        IEnumerable<MessageTemplate> scripts, int step, Scoreboard board, IReadOnlySet<string> picked)
    {
        var versions = Versions(scripts, step).Where(s => s.Text.Length > 0).ToList();
        return versions.Find(s => picked.Contains(s.Id))
               ?? versions.MinBy(s => board.Scripts.TryGetValue(s.Title, out var stats) ? stats.Sent : 0);
    }

    /// <summary>Moves a script to a place in the workflow, along with the other versions of its message.</summary>
    /// <param name="position">The step number to take over. Anything past the last step means the end.</param>
    public static void Move(List<MessageTemplate> scripts, MessageTemplate script, int position)
    {
        var steps = Groups(scripts);
        var moved = steps.Find(g => g.Contains(script)) ?? [script];
        steps.Remove(moved);
        steps.Insert(Math.Clamp(position - 1, 0, steps.Count), moved);
        Apply(scripts, steps);
    }

    /// <summary>Makes a script another version of the message at a step.</summary>
    public static void Join(List<MessageTemplate> scripts, MessageTemplate script, int step)
    {
        script.Step = step;
        Tidy(scripts);
    }

    /// <summary>Gives one version its own step, right after the one it was in.</summary>
    public static void Split(List<MessageTemplate> scripts, MessageTemplate script)
    {
        var steps = Groups(scripts);
        var at = steps.FindIndex(g => g.Contains(script));
        if (at < 0 || !steps[at].Remove(script))
            return;
        steps.Insert(at + 1, [script]);
        Apply(scripts, steps);
    }

    /// <summary>Takes a script out of the workflow but keeps it.</summary>
    public static void Remove(List<MessageTemplate> scripts, MessageTemplate script)
    {
        script.Step = 0;
        script.OnlyNew = false;
        Tidy(scripts);
    }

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
