using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>
/// The scripts in order. Scripts that share a step number are versions of the same message, to compare against
/// each other. Recruit always comes after the last step.
/// </summary>
public static class Workflow
{
    /// <summary>Stands for the Recruit step, which is not a script.</summary>
    public const int Recruit = int.MaxValue;

    /// <summary>Nothing left to do for this player.</summary>
    public const int Finished = 0;

    public static List<int> Steps(IEnumerable<MessageTemplate> scripts) =>
        scripts.Where(s => s.Step > 0).Select(s => s.Step).Distinct().Order().ToList();

    public static List<MessageTemplate> Versions(IEnumerable<MessageTemplate> scripts, int step) =>
        scripts.Where(s => s.Step == step).ToList();

    /// <summary>The step a player is at: the first one after what they already got.</summary>
    public static int Current(ContactRecord? record, IReadOnlyList<MessageTemplate> scripts)
    {
        if (record is { DoNotContact: true } or { Status: ContactStatus.Invited or ContactStatus.Joined })
            return Finished;

        var steps = Steps(scripts.Where(s => s.Text.Length > 0));
        if (record == null)
            return steps.Count > 0 ? steps[0] : Recruit;

        // Someone who said yes does not need the steps in between.
        if (record.Waiting && ReplyToneGuess.Guess(record.LastReply) == ReplyTone.Yes)
            return Recruit;

        // The first step says hello, which anyone who was contacted in some other way does not need either.
        return steps.Skip(1).FirstOrDefault(s => s > record.Step, Recruit);
    }

    /// <summary>The version the user picked, or else the one sent least so far, so that each gets a fair test.</summary>
    public static MessageTemplate? Pick(
        IEnumerable<MessageTemplate> scripts, int step, Scoreboard board, IReadOnlyDictionary<int, string> picked)
    {
        var versions = Versions(scripts, step).Where(s => s.Text.Length > 0).ToList();
        return versions.Find(s => picked.TryGetValue(step, out var title) && s.Title == title)
               ?? versions.MinBy(s => board.Scripts.TryGetValue(s.Title, out var stats) ? stats.Sent : 0);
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
