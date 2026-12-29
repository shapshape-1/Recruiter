namespace Recruiter.Core;

public static class ProspectScore
{
    /// <summary>How good a prospect someone is, from 0 to 100.</summary>
    public static int Of(Prospect player, string homeWorld)
    {
        // Free trial accounts cannot join a Free Company.
        if (player.IsTrial)
            return 0;

        var score = player.CompanyTag.Length == 0 ? 35 : 0;
        score += player.World == homeWorld ? 20 : 0;
        score += player.Activity switch
        {
            PlayerActivity.Online => 20,
            PlayerActivity.Busy => 10,
            _ => 0,
        };
        score += player.Kind.HasFlag(ProspectKind.NewAdventurer) ? 15 : player.Kind == ProspectKind.Returner ? 10 : 0;
        return score + (player.SharesLanguage ? 10 : 0);
    }
}
