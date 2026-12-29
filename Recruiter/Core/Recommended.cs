using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>What to answer to a player's last message.</summary>
/// <param name="Answer">The saved answer it came from, or null when the AI wrote it.</param>
public sealed record Recommended(string Text, QuickAnswer? Answer)
{
    /// <summary>The AI's draft, or else the best saved answer, or null when there is nothing to offer.</summary>
    public static Recommended? For(ContactRecord record, IReadOnlyList<QuickAnswer> answers)
    {
        if (record.Draft.Trim().Length > 0)
            return new Recommended(record.Draft.Trim(), null);
        var answer = QuickAnswer.Match(record.LastReply, answers.Where(a => a.Text.Trim().Length > 0))
                     ?? answers.FirstOrDefault(a => a.Fallback && a.Text.Trim().Length > 0);
        return answer == null ? null : new Recommended(answer.Text.Trim(), answer);
    }
}
