using System;
using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

public enum NextAction
{
    Send,
    Recruit,
    DoNotContact,
    Read,
}

/// <summary>One suggestion. Nothing happens until the user clicks it.</summary>
public sealed record NextStep(NextAction Action, Prospect Player, string Button, string Why, MessageTemplate? Script = null)
{
    /// <summary>Changes when the person or the reason changes, so a skipped step can come back for a new reply.</summary>
    public string Id { get; init; } = string.Empty;
}

public sealed record NextStepOptions(
    IReadOnlyList<MessageTemplate> Scripts, IReadOnlyList<QuickAnswer> Answers, string FollowUpText, string WelcomeText, string HomeWorld,
    Scoreboard Board, IReadOnlySet<string> Picked);

public static class NextUp
{
    /// <summary>
    /// Picks the most useful next step: answer replies (oldest first), welcome new members, nudge quiet players
    /// once, then message the best new prospect.
    /// </summary>
    public static NextStep? Decide(
        IReadOnlyList<Prospect> players, ContactHistory history, NextStepOptions options, IReadOnlySet<string> skipped, DateTime utcNow) =>
        Steps(players, history, options, utcNow).FirstOrDefault(s => !skipped.Contains(s.Id));

    public static string ReplyId(string key, ContactRecord record) => $"reply {key} {record.LastReplyUtc?.Ticks}";

    private static IEnumerable<NextStep> Steps(
        IReadOnlyList<Prospect> players, ContactHistory history, NextStepOptions options, DateTime utcNow)
    {
        foreach (var player in players.Where(p => history.IsWaiting(p.Key)).OrderBy(p => history.Find(p.Key)!.LastReplyUtc))
        {
            var record = history.Find(player.Key)!;
            yield return Answer(player, record, options) with { Id = ReplyId(player.Key, record) };
        }

        if (options.WelcomeText.Length > 0)
        {
            foreach (var player in players.Where(p => history.NeedsWelcome(p.Key, utcNow)))
                yield return Send(player, SpecialScripts.Welcome, options.WelcomeText, "They joined! This goes to Free Company chat, where everyone can see it.") with { Button = $"Welcome {player.Name} in FC chat", Id = $"welcome {player.Key}" };
        }

        var ranked = players.OrderByDescending(p => ProspectScore.Of(p, options.HomeWorld)).ThenBy(p => p.Name, StringComparer.Ordinal)
            .Where(p => p.Activity == PlayerActivity.Online && CanJoin(p, options)).ToList();

        if (options.FollowUpText.Length > 0)
        {
            foreach (var player in ranked.Where(p => history.IsFollowUpDue(p.Key, utcNow)))
                yield return Send(player, SpecialScripts.FollowUp, options.FollowUpText, "No reply for a day. One friendly nudge.") with { Id = $"nudge {player.Key}" };
        }

        var first = Workflow.Current(null, options.Scripts, options.Answers);
        if (Workflow.Pick(options.Scripts, first, options.Board, options.Picked) is { } opening)
        {
            foreach (var player in ranked.Where(p => !history.WasContacted(p.Key)))
            {
                var why = $"Best new prospect: {player.KindText}, {ProspectScore.Of(player, options.HomeWorld)}% fit.";
                yield return new NextStep(NextAction.Send, player, $"{opening.Title}: {player.Name}", why, opening) { Id = $"open {player.Key}" };
            }
        }
    }

    private static NextStep Answer(Prospect player, ContactRecord record, NextStepOptions options)
    {
        var said = $"\"{record.LastReply}\"";
        var tone = record.Tone;
        var open = record.Status is not (ContactStatus.Invited or ContactStatus.Joined);

        // They asked to be left alone, so whatever they say now is for the user to judge.
        if (record.DoNotContact)
            return new NextStep(NextAction.Read, player, $"Read {player.Name}'s reply", said);

        if (tone == ReplyTone.No && open)
            return new NextStep(NextAction.DoNotContact, player, $"Do not contact {player.Name} again", said);

        if (tone == ReplyTone.Yes && open && CanJoin(player, options))
            return new NextStep(NextAction.Recruit, player, $"Invite {player.Name} to FC", said);

        // The invite ran out or was missed: send another.
        if (record.Status == ContactStatus.Invited && AsksAgain(record.LastReply) && CanJoin(player, options))
            return new NextStep(NextAction.Recruit, player, $"Send {player.Name} a new invite", said);

        // The next step only when it fits what they said. Anything else gets an answer of its own.
        var place = Workflow.Current(record, options.Scripts, options.Answers);
        if (Workflow.Pick(options.Scripts, place, options.Board, options.Picked) is { } script)
            return new NextStep(NextAction.Send, player, $"{script.Title}: {player.Name}", said, script);

        if (record.Draft.Trim().Length > 0)
            return Send(player, SpecialScripts.AiReply, record.Draft, said);

        // Without text the user has to write that answer once, in the box that opens.
        if (tone != ReplyTone.Yes && QuickAnswer.Match(record.LastReply, options.Answers) is { } answer)
        {
            return answer.Text.Trim().Length > 0
                ? Send(player, $"Answer: {answer.Title}", answer.Text, said)
                : new NextStep(NextAction.Read, player, $"Write an answer for {player.Name}: {answer.Title}", said);
        }

        // Nothing fits, so ask once what they would like.
        if (open && tone != ReplyTone.Yes && options.Answers.FirstOrDefault(a => a.Fallback && a.Text.Length > 0) is { } fallback
            && !record.SentScripts.Contains($"Answer: {fallback.Title}"))
            return Send(player, $"Answer: {fallback.Title}", fallback.Text, said);

        return new NextStep(NextAction.Read, player, $"Read {player.Name}'s reply", said);
    }

    private static bool AsksAgain(string reply) => Words.HasAny(Words.Normalize(reply),
        ["expired", "missed it", "missed the invite", "resend", "send again", "send it again", "send another", "another invite", "new invite", "invite again", "try again", "one more time"]);

    private static NextStep Send(Prospect player, string title, string text, string why) =>
        new(NextAction.Send, player, $"{title}: {player.Name}", why, new MessageTemplate { Title = title, Text = text });

    private static bool CanJoin(Prospect player, NextStepOptions options) =>
        !player.IsTrial && player.CompanyTag.Length == 0 && player.World == options.HomeWorld;
}
