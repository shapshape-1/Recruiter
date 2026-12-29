using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public static class ProspectScore
{
    /// <summary>How good a prospect someone is, from 0 to 100.</summary>
    public static int Of(Prospect player, string homeWorld) =>
        player.IsTrial ? 0 : Parts(player, homeWorld).Sum(p => p.Points);

    /// <summary>Everything that counts, with the points they got, the most they could get and why it matters.</summary>
    public static string Explain(Prospect player, string homeWorld)
    {
        var parts = string.Join('\n', Parts(player, homeWorld).Select(p => $"{p.Points} of {p.Most}  {p.Found}. {p.Why}"));
        return player.IsTrial
            ? $"Fit: 0 of 100\nThey are on a free trial, and trial accounts cannot join a Free Company, so nothing else counts.\n\nWithout that they would get:\n{parts}"
            : $"Fit: {Of(player, homeWorld)} of 100\n\n{parts}";
    }

    private static IEnumerable<(int Points, int Most, string Found, string Why)> Parts(Prospect player, string homeWorld)
    {
        var free = player.CompanyTag.Length == 0;
        yield return (free ? 35 : 0, 35, free ? "Not in a Free Company" : "Already in a Free Company", "They can only be in one at a time.");

        var home = player.World == homeWorld;
        yield return (home ? 20 : 0, 20, home ? "On your home world" : $"From {player.World}", "Only players from your home world can join.");

        var (active, activity) = player.Activity switch
        {
            PlayerActivity.Online => (20, "Online"),
            PlayerActivity.Busy => (10, "Online but busy"),
            PlayerActivity.Afk => (0, "AFK"),
            _ => (0, "Not in the latest search"),
        };
        yield return (active, 20, activity, "They are more likely to answer when they are around.");

        var (type, kind) = player.Kind.HasFlag(ProspectKind.NewAdventurer) ? (15, "New player")
            : player.Kind == ProspectKind.Returner ? (10, "Returning player") : (0, "Not known to be new or returning");
        yield return (type, 15, kind, "New players are the most likely to need a Free Company.");

        yield return (player.SharesLanguage ? 10 : 0, 10, player.SharesLanguage ? "Speaks your language" : "Does not list your language",
            "It is easier to chat and feel at home.");
    }
}
