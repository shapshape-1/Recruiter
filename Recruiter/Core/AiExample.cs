using System;
using System.Collections.Generic;
using System.Linq;

// Not in Recruiter.Core like its neighbours: the settings file stores the full type name, so moving it would break
// loading settings that were already saved.
namespace Recruiter;

/// <summary>A message and how the user wants it answered. The AI reads these before every reply.</summary>
[Serializable]
public sealed class AiExample
{
    /// <summary>Older ones make room for newer ones. These come from drafts edited before sending.</summary>
    private const int MaxNoticed = 8;

    /// <summary>Every example makes each reply cost a little more.</summary>
    public const int MaxTaught = 50;

    public string Theirs { get; set; } = string.Empty;
    public string Yours { get; set; } = string.Empty;

    /// <summary>Saved on purpose, so it stays until the user removes it.</summary>
    public bool Taught { get; set; }

    /// <summary>Adds an example. One for the same message is replaced, unless it was taught and this one was not.</summary>
    public static void Add(List<AiExample> examples, AiExample added)
    {
        bool Same(AiExample e) => string.Equals(e.Theirs.Trim(), added.Theirs.Trim(), StringComparison.OrdinalIgnoreCase);
        if (!added.Taught && examples.Exists(e => e.Taught && Same(e)))
            return;
        examples.RemoveAll(Same);
        examples.Add(added);
        var most = added.Taught ? MaxTaught : MaxNoticed;
        if (examples.Count(e => e.Taught == added.Taught) > most)
            examples.Remove(examples.First(e => e.Taught == added.Taught));
    }
}
