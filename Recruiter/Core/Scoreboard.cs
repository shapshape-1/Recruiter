using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

[Serializable]
public sealed class ScriptStats
{
    public int Sent { get; set; }
    public int Replies { get; set; }

    /// <summary>Players who joined after this was the first script they got.</summary>
    public int Joins { get; set; }
}

/// <summary>Counts what works. Replies count for the last script sent and the hour it was sent in.</summary>
[Serializable]
public sealed class Scoreboard
{
    public const int MinimumForBestHour = 10;

    public Dictionary<string, ScriptStats> Scripts { get; set; } = [];
    public int[] SentByHour { get; set; } = new int[24];
    public int[] RepliesByHour { get; set; } = new int[24];

    public void CountSent(string script, int hour)
    {
        Get(script).Sent++;
        SentByHour[hour]++;
    }

    public void CountReply(string script, int hour)
    {
        Get(script).Replies++;
        RepliesByHour[hour]++;
    }

    public void CountJoin(string script) => Get(script).Joins++;

    public void Rename(string from, string to)
    {
        if (from == to || !Scripts.Remove(from, out var old))
            return;
        var stats = Get(to);
        stats.Sent += old.Sent;
        stats.Replies += old.Replies;
        stats.Joins += old.Joins;
    }

    /// <summary>Only opening messages compare fairly: everything else goes to people who are already talking.</summary>
    public List<(string Title, ScriptStats Stats)> Openings(IEnumerable<MessageTemplate> scripts) =>
        scripts.Where(s => s.OnlyNew).Select(s => (s.Title, Scripts.GetValueOrDefault(s.Title) ?? new ScriptStats())).ToList();

    /// <summary>All the opening messages added together.</summary>
    public ScriptStats OpeningTotal(IEnumerable<MessageTemplate> scripts)
    {
        var all = Openings(scripts);
        return new ScriptStats { Sent = all.Sum(o => o.Stats.Sent), Replies = all.Sum(o => o.Stats.Replies), Joins = all.Sum(o => o.Stats.Joins) };
    }

    /// <summary>The hour with the best reply rate, among hours with enough messages to mean something.</summary>
    public int? BestHour() => Enumerable.Range(0, 24)
        .Where(h => SentByHour[h] >= MinimumForBestHour)
        .OrderByDescending(h => (double)RepliesByHour[h] / SentByHour[h])
        .Select(h => (int?)h)
        .FirstOrDefault();

    private ScriptStats Get(string script)
    {
        if (!Scripts.TryGetValue(script, out var stats))
            Scripts[script] = stats = new ScriptStats();
        return stats;
    }
}
