using System;

namespace Recruiter.Core;

/// <summary>Guesses how many people will join, from how many joined so far.</summary>
public static class JoinForecast
{
    public const int MinimumSent = 50;

    /// <summary>About 8 times out of 10 the real number lands within this many standard deviations.</summary>
    private const double Spread = 1.28;

    /// <summary>Null until there is enough to go on.</summary>
    public static (int Average, int Low, int High)? For(ScriptStats soFar, int people)
    {
        if (soFar.Sent < MinimumSent || soFar.Joins == 0)
            return null;
        var rate = Math.Min(1, (double)soFar.Joins / soFar.Sent);
        var average = people * rate;
        // Luck in the next batch, plus the doubt left in the rate itself, which shrinks as more messages go out.
        var spread = Spread * Math.Sqrt(people * rate * (1 - rate) * (1 + (double)people / soFar.Sent));
        return (Round(average), Math.Max(0, Round(average - spread)), Math.Min(people, Round(average + spread)));
    }

    public static string Describe(ScriptStats soFar)
    {
        if (soFar.Sent < MinimumSent)
            return $"A prediction shows up here once you have sent {MinimumSent} intros. You have sent {soFar.Sent}.";
        if (soFar.Joins == 0)
            return "A prediction shows up here once someone joins.";
        return $"On average, about 1 in every {Math.Max(1, Round((double)soFar.Sent / soFar.Joins))} people you message joins.";
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
