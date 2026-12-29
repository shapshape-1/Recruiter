using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Recruiter.Core;

/// <summary>A question a player might ask, with the AI's answer. The answer is empty when the facts do not cover it.</summary>
public sealed record QuizCard(string Question, string Answer);

/// <summary>Lets the AI ask the questions, so the user can check and teach the answers.</summary>
public static class AiQuiz
{
    public const int Count = 5;

    /// <summary>The newest ones are enough to keep it from repeating itself, and more would only cost more.</summary>
    private const int MaxAvoided = 60;

    /// <param name="asked">Questions that came up before.</param>
    public static string Request(IEnumerable<string> asked)
    {
        var text = new StringBuilder($$"""
            There is no player to answer right now. The recruiter wants to practice instead, so do this and skip the meaning:
            - Write {{Count}} different questions that new or returning players could really ask about this Free Company before they join, worded the way people type in game chat. Mix common ones with a few trickier ones.
            - For each, write the reply you would send, following all the rules above.
            - When the facts above answer the question, set known to true. When they do not, set known to false and leave the reply empty, because the recruiter will write it. At most two of those.
            """);
        var avoid = asked.Select(q => q.Trim()).Where(q => q.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).TakeLast(MaxAvoided).ToList();
        if (avoid.Count > 0)
            text.AppendLine().AppendLine().Append("Do not ask these again, or the same thing in other words:");
        foreach (var question in avoid)
            text.Append($"\n- {question}");
        return text.ToString();
    }

    public static List<QuizCard> Parse(string json)
    {
        using var parsed = JsonDocument.Parse(json);
        return parsed.RootElement.GetProperty("questions").EnumerateArray()
            .Select(q => new QuizCard(
                AiPrompt.Clean(q.GetProperty("question").GetString() ?? string.Empty),
                q.GetProperty("known").GetBoolean() ? AiPrompt.Clean(q.GetProperty("reply").GetString() ?? string.Empty) : string.Empty))
            .Where(c => c.Question.Length > 0).Take(Count).ToList();
    }
}
