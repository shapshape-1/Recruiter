using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>What one deep search found, to tell whether it is worth the wait.</summary>
[Serializable]
public sealed class DeepSearchResult
{
    public const int Keep = 100;
    public const int Show = 5;

    public DateTime Utc { get; set; }

    /// <summary>Everyone it found.</summary>
    public int Found { get; set; }

    /// <summary>Those that the quick search it starts with had missed.</summary>
    public int Missed { get; set; }

    /// <summary>Those that were not on the list yet.</summary>
    public int Added { get; set; }

    public static void Add(List<DeepSearchResult> results, DeepSearchResult result)
    {
        results.Add(result);
        if (results.Count > Keep)
            results.RemoveRange(0, results.Count - Keep);
    }

    /// <summary>The latest few, newest first.</summary>
    public static IEnumerable<DeepSearchResult> Latest(IReadOnlyCollection<DeepSearchResult> results) => results.Reverse().Take(Show);

    /// <summary>All of them in one sentence.</summary>
    public static string Total(IReadOnlyCollection<DeepSearchResult> results)
    {
        if (results.Count == 0)
            return "Press Deep search on the main window, and this shows if it finds people the quick search misses.";
        var missed = results.Sum(r => r.Missed);
        return $"{(results.Count == 1 ? "1 deep search" : $"{results.Count} deep searches")} so far. The quick search missed {missed} people in total, "
            + $"or about {(double)missed / results.Count:0.#} each time."
            + (results.Count < 3 ? " Run a few more to be sure." : missed == 0 ? " It has not been worth the wait." : string.Empty);
    }

    /// <summary>The latest results, newest first, or empty when there are none.</summary>
    public static string Describe(IReadOnlyCollection<DeepSearchResult> results) => results.Count == 0
        ? string.Empty
        : "Is it worth it? People only the deep search found:\n"
          + string.Join('\n', Latest(results).Select(r => $"{r.Utc.ToLocalTime():g}: {r.Missed} of {r.Found}"));
}
