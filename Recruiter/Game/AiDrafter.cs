using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>
/// Drafts an answer to each new reply with Claude, using the user's own API key. It only fills in a draft:
/// sending still takes a click. Off until a key is saved.
/// </summary>
public sealed class AiDrafter(Configuration config, ContactHistory history) : IDisposable
{
    public const string PracticeName = "Alex Sample";
    private const string Model = "claude-haiku-5-5";

    // US dollars for each token.
    private const double InputPrice = 0.10 / 1_000_000;
    private const double OutputPrice = 0.50 / 1_000_000;

    // People often send a thought in several messages, so wait until they pause.
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static readonly Dictionary<string, JsonElement> Schema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["properties"] = JsonSerializer.SerializeToElement(new
        {
            meaning = new { type = "string", @enum = new[] { "yes", "no", "next", "question", "other" } },
            reply = new { type = "string" },
        }),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "meaning", "reply" }),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
    };

    private static readonly Dictionary<string, JsonElement> QuizSchema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["properties"] = JsonSerializer.SerializeToElement(new
        {
            questions = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    properties = new { question = new { type = "string" }, known = new { type = "boolean" }, reply = new { type = "string" } },
                    required = new[] { "question", "known", "reply" },
                    additionalProperties = false,
                },
            },
        }),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "questions" }),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
    };

    private readonly CancellationTokenSource stopping = new();
    private readonly HashSet<string> tried = [];
    private AnthropicClient? client;
    private Task<Draft>? running;
    private string runningKey = string.Empty;
    private DateTime? runningReply;

    private Task<(List<QuizCard> Cards, double Cost)>? quiz;
    private readonly List<string> quizzed = [];

    /// <param name="Text">What came back, or null when the AI did not finish.</param>
    private sealed record Answer(string? Text, long InputTokens, long OutputTokens)
    {
        public double Cost => (InputTokens * InputPrice) + (OutputTokens * OutputPrice);
    }

    private sealed record Draft(string Meaning, string Reply, long InputTokens, long OutputTokens);

    public bool HasKey => config.AiKey.Length > 0;
    public bool IsOn => HasKey && config.AiEnabled;
    public string Status { get; private set; } = string.Empty;
    public bool Failed { get; private set; }

    public bool IsWriting(string key) => running != null && runningKey == key;

    /// <summary>True while a draft for this player can still be expected.</summary>
    public bool IsPending(string key) => IsWriting(key)
        || (IsOn && !Failed && history.Find(key) is { Waiting: true, DoNotContact: false, Draft.Length: 0, LastReplyUtc: { } at } record
            && DateTime.UtcNow - at <= MaxAge && !tried.Contains(IdOf(key, record)));

    /// <summary>Saves a key, encrypted for this Windows user, and tries it out right away.</summary>
    public void SetKey(string pasted)
    {
        var key = pasted.Trim();
        if (!key.StartsWith("sk-ant-", StringComparison.Ordinal) || key.StartsWith("sk-ant-admin", StringComparison.Ordinal)
            || key.Length > 300 || key.Any(char.IsWhiteSpace))
        {
            Fail("That does not look like an API key. It should start with sk-ant-api. Copy it again and press Paste my key.");
            return;
        }

        try
        {
            config.AiKey = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is CryptographicException or PlatformNotSupportedException)
        {
            Fail("This computer could not store the key safely, so it was not saved.");
            return;
        }

        config.AiEnabled = true;
        config.Save();
        client = null;
        tried.Clear();
        ResetPractice();
        Ask("hi! what is your fc like?");
    }

    public void RemoveKey()
    {
        config.AiKey = string.Empty;
        config.Save();
        client = null;
        Failed = false;
        Status = "Key removed.";
    }

    /// <summary>The practice conversation. Nothing in it is ever sent to a player.</summary>
    public ContactRecord Practice { get; private set; } = new();

    /// <summary>Estimated cost of the last practice answer in US dollars.</summary>
    public double PracticeCost { get; private set; }

    public bool IsBusy => running != null;

    /// <summary>Answers a question as if a player had asked it.</summary>
    public void Ask(string question)
    {
        if (running != null || question.Trim().Length == 0)
            return;
        Failed = false;
        Status = string.Empty;
        Practice.Chat.Add(new ChatLine { FromThem = true, Text = question.Trim() });
        Practice.LastReply = question.Trim();
        Practice.Waiting = true;
        Practice.Meaning = null;
        Begin(string.Empty, null, AiPrompt.Conversation(PracticeName, Practice, NextMessage(Practice)));
        if (running == null)
            Practice.Chat.RemoveAt(Practice.Chat.Count - 1);
    }

    /// <summary>Remembers how the last practice question should be answered.</summary>
    public void Teach(string reply)
    {
        var chat = Practice.Chat;
        if (chat.Count < 2 || chat[^1].FromThem || reply.Trim().Length == 0)
            return;
        chat[^1].Text = reply.Trim();
        AiExample.Add(config.AiExamples, new AiExample
        {
            Theirs = AiPrompt.HideName(chat[^2].Text, PracticeName),
            Yours = AiPrompt.HideName(reply.Trim(), PracticeName),
            Taught = true,
        });
        config.Save();
    }

    public void ResetPractice() => Practice = new ContactRecord();

    /// <summary>Questions from the AI that the user has not gone through yet.</summary>
    public List<QuizCard> Quiz { get; private set; } = [];

    /// <summary>Estimated cost of the last set of questions in US dollars.</summary>
    public double QuizCost { get; private set; }

    public bool IsMakingQuiz => quiz != null;

    /// <summary>Asks the AI for questions a player might have, each with an answer from the FAQ.</summary>
    public void StartQuiz()
    {
        if (quiz != null || Client() is not { } api)
            return;
        Failed = false;
        Status = string.Empty;
        var instructions = Instructions();
        var request = AiQuiz.Request(config.AiExamples.Select(e => e.Theirs).Concat(quizzed));
        var token = stopping.Token;
        quiz = Task.Run(async () =>
        {
            var answer = await Send(api, instructions, request, QuizSchema, 6000, token).ConfigureAwait(false);
            return (answer.Text == null ? [] : AiQuiz.Parse(answer.Text), answer.Cost);
        }, token);
    }

    /// <summary>Goes to the next question. An answer is remembered, an empty one skips it.</summary>
    public void FinishQuizCard(QuizCard card, string answer)
    {
        Quiz.Remove(card);
        quizzed.Add(card.Question);
        if (answer.Trim().Length == 0)
            return;
        AiExample.Add(config.AiExamples, new AiExample { Theirs = card.Question, Yours = answer.Trim(), Taught = true });
        config.Save();
    }

    private void FinishQuiz(Task<(List<QuizCard> Cards, double Cost)> task)
    {
        if (task.IsCanceled || task.Exception != null)
        {
            Fail(Explain(task.Exception?.GetBaseException()));
            return;
        }

        (Quiz, QuizCost) = task.Result;
        config.AiSpent += QuizCost;
        config.Save();
        if (Quiz.Count == 0)
            Status = "The AI did not come up with any questions. Try again.";
    }

    /// <summary>Throws the current draft away and writes another.</summary>
    public void Redo(string key)
    {
        if (history.Find(key) is not { } record)
            return;
        record.Draft = string.Empty;
        tried.Remove(IdOf(key, record));
    }

    public void Update()
    {
        if (running is { IsCompleted: true } finished)
        {
            running = null;
            Finish(finished);
        }

        if (quiz is { IsCompleted: true } made)
        {
            quiz = null;
            FinishQuiz(made);
        }

        if (running != null || !IsOn || Failed)
            return;

        var now = DateTime.UtcNow;
        foreach (var (key, record) in history.Waiting)
        {
            if (record.Draft.Length > 0 || record.DoNotContact || record.LastReplyUtc is not { } at
                || now - at < Pause || now - at > MaxAge || !tried.Add(IdOf(key, record)))
                continue;
            Begin(key, at, AiPrompt.Conversation(key.Split('@')[0], record, NextMessage(record)));
            return;
        }
    }

    public void Retry()
    {
        Failed = false;
        Status = string.Empty;
        tried.Clear();
    }

    public void Dispose()
    {
        stopping.Cancel();
        stopping.Dispose();
    }

    private string NextMessage(ContactRecord record) =>
        record.Status is ContactStatus.Invited or ContactStatus.Joined ? string.Empty
            : Workflow.Versions(config.Messages, Workflow.Next(record, config.Messages)).Find(s => s.Text.Length > 0)?.Text ?? string.Empty;

    private static string IdOf(string key, ContactRecord record) => $"{key} {record.LastReplyUtc?.Ticks}";

    private void Begin(string key, DateTime? reply, string conversation)
    {
        if (Client() is not { } api)
            return;
        runningKey = key;
        runningReply = reply;

        // Built here on the game's own thread. The request itself touches nothing that the window can change.
        var instructions = Instructions();
        var token = stopping.Token;
        running = Task.Run(() => Ask(api, instructions, conversation, token), token);
    }

    private string Instructions() => AiPrompt.Instructions(config.AiStyle, config.AiAbout, config.Answers,
        config.AiExamples.Select(e => (e.Theirs, e.Yours)));

    private static async Task<Draft> Ask(AnthropicClient api, string instructions, string conversation, CancellationToken token)
    {
        var answer = await Send(api, instructions, conversation, Schema, 3000, token).ConfigureAwait(false);
        if (answer.Text == null)
            return new Draft(string.Empty, string.Empty, answer.InputTokens, answer.OutputTokens);
        using var json = JsonDocument.Parse(answer.Text);
        return new Draft(json.RootElement.GetProperty("meaning").GetString() ?? string.Empty,
            AiPrompt.Clean(json.RootElement.GetProperty("reply").GetString() ?? string.Empty), answer.InputTokens, answer.OutputTokens);
    }

    private static async Task<Answer> Send(AnthropicClient api, string instructions, string message,
        Dictionary<string, JsonElement> schema, int maxTokens, CancellationToken token)
    {
        var response = await api.Messages.Create(new MessageCreateParams
        {
            Model = Model,
            MaxTokens = maxTokens,
            System = instructions,
            OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = schema } },
            Messages = [new UserMessageParam { Content = message }],
        }, token).ConfigureAwait(false);

        var text = response.StopReason == "end_turn" ? response.Content.Select(b => b.Value).OfType<TextBlock>().Last().Text : null;
        return new Answer(text, response.Usage.InputTokens, response.Usage.OutputTokens);
    }

    private void Finish(Task<Draft> task)
    {
        if (task.IsCanceled || task.Exception != null)
        {
            // Take the question back, so that asking again does not repeat it.
            if (runningKey.Length == 0 && Practice.Chat.Count > 0 && Practice.Chat[^1].FromThem)
                Practice.Chat.RemoveAt(Practice.Chat.Count - 1);
            Fail(Explain(task.Exception?.GetBaseException()));
            return;
        }

        var draft = task.Result;
        var cost = (draft.InputTokens * InputPrice) + (draft.OutputTokens * OutputPrice);
        config.AiSpent += cost;
        config.Save();
        if (runningKey.Length == 0)
        {
            PracticeCost = cost;
            Practice.Meaning = ToTone(draft.Meaning);
            if (draft.Reply.Length > 0 && Practice.Chat.Count > 0)
                Practice.Chat.Add(new ChatLine { Text = draft.Reply });
            else
                Status = "The AI did not write an answer to that. Try asking in another way.";
            return;
        }

        // Something newer came in, or it was answered: that draft no longer fits.
        if (history.Find(runningKey) is not { Waiting: true } record || record.LastReplyUtc != runningReply)
            return;
        if (draft.Reply.Length == 0)
        {
            Status = "The AI did not write an answer to that one, so your saved answers are used.";
            return;
        }

        Status = string.Empty;
        record.Draft = record.OriginalDraft = draft.Reply;
        record.Meaning = ToTone(draft.Meaning);
        config.Save();
    }

    private static ReplyTone ToTone(string meaning) => meaning switch
    {
        "yes" => ReplyTone.Yes,
        "no" => ReplyTone.No,
        "next" => ReplyTone.Interested,
        "question" => ReplyTone.Question,
        _ => ReplyTone.Unclear,
    };

    private AnthropicClient? Client()
    {
        if (client != null)
            return client;
        try
        {
            var key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(config.AiKey), null, DataProtectionScope.CurrentUser));
            return client = new AnthropicClient { ApiKey = key, Timeout = Timeout };
        }
        catch (Exception e) when (e is CryptographicException or FormatException or PlatformNotSupportedException)
        {
            Fail("The saved key cannot be read on this computer. Paste it again.");
            return null;
        }
    }

    private void Fail(string message)
    {
        Failed = true;
        Status = message;
    }

    private static string Explain(Exception? error)
    {
        // The type only: the details could repeat what a player wrote.
        Plugin.Log.Warning("AI draft failed: {Type}", error?.GetType().Name ?? "canceled");
        return error switch
        {
            AnthropicUnauthorizedException => "The key was not accepted. Make a new one and paste it again.",
            AnthropicForbiddenException => "This key is not allowed to do that. Make a new one and paste it again.",
            AnthropicRateLimitException => "Too many requests, or your spending limit was reached. Wait a minute and press Try again.",
            AnthropicBadRequestException or AnthropicApiException { StatusCode: global::System.Net.HttpStatusCode.PaymentRequired } =>
                "The AI service refused the request. The usual reason is that the account has no credit left. Add some and press Try again.",
            Anthropic5xxException => "The AI service is busy. Press Try again in a minute.",
            AnthropicIOException or HttpRequestException or OperationCanceledException or null => "The AI service could not be reached. Check your internet and press Try again.",
            _ => "The AI could not write an answer. Press Try again.",
        };
    }
}
