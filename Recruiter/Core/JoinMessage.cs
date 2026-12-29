using System;
using System.Linq;

namespace Recruiter.Core;

public static class JoinMessage
{
    // Lines about an invite or an application name the player too, but nobody has joined yet.
    private static readonly string[] NotYet =
        ["invite", "invited", "invites", "invitation", "decline", "declines", "declined", "request", "application", "applied", "cannot", "unable", "already"];

    /// <summary>True when a game message says that this player joined the Free Company. English client only.</summary>
    public static bool Matches(string message, string name)
    {
        var at = message.IndexOf(name, StringComparison.Ordinal);
        if (at < 0)
            return false;
        var words = Words.Normalize(message.Remove(at, name.Length));
        return Words.HasAny(words, ["join", "joins", "joined"]) && words.Contains(" free company ") && !Words.HasAny(words, NotYet);
    }
}
