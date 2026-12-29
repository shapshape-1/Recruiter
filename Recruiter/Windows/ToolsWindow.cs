using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using Recruiter.Core;
using Recruiter.Game;

namespace Recruiter.Windows;

/// <summary>Saved answers, the scoreboard and sharing with other officers.</summary>
public sealed class ToolsWindow : Window
{
    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly AiDrafter ai;
    private string shareStatus = string.Empty;
    private bool saveNeeded;
    private string faqText;
    private bool tryOpen;
    private string question = string.Empty;
    private ChatLine? correcting;
    private string correction = string.Empty;
    private bool taught;
    private QuizCard? quizCard;
    private string quizAnswer = string.Empty;

    public ToolsWindow(Configuration config, ContactHistory history, AiDrafter ai)
        : base("Recruiter: AI, answers, scoreboard and sharing###RecruiterTools")
    {
        this.config = config;
        this.history = history;
        this.ai = ai;
        faqText = config.AiAbout;
        Size = new Vector2(560, 480);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        using var wrap = ImRaii.TextWrapPos(0f);

        // After the edit was stored, on the next frame.
        if (saveNeeded)
        {
            config.Save();
            saveNeeded = false;
        }

        using var tabs = ImRaii.TabBar("tools");
        if (!tabs)
            return;
        using (var tab = ImRaii.TabItem("AI replies"))
        {
            if (tab)
                DrawAi();
        }

        using (var tab = ImRaii.TabItem("FC FAQ"))
        {
            if (tab)
                DrawFaq();
        }

        using (var tab = ImRaii.TabItem("Answers"))
        {
            if (tab)
                DrawAnswers();
        }

        using (var tab = ImRaii.TabItem("Scoreboard"))
        {
            if (tab)
                DrawScoreboard();
        }

        using (var tab = ImRaii.TabItem("Share"))
        {
            if (tab)
                DrawShare();
        }
    }

    private void DrawAi()
    {
        if (ai.HasKey)
        {
            var on = config.AiEnabled;
            if (ImGui.Checkbox("Write a reply for me when someone answers", ref on))
            {
                config.AiEnabled = on;
                config.Save();
            }

            ImGui.SameLine();
            if (ImGui.Button("Try it"))
                tryOpen = !tryOpen;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Practice with the AI and teach it better answers. Nothing is sent in game.\nEach question costs a tiny bit of your AI credit.");
            ImGui.SameLine();
            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (ImGui.Button("Remove key"))
                    ai.RemoveKey();
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("To remove your key and turn the AI off, hold Ctrl and click.");
        }
        else
        {
            ImGui.TextWrapped("When someone replies, the AI can write an answer for you. You check it, change it if you like, and send it. It is optional and costs a little money. You only set it up once:");
            if (ImGui.Button("1. Add credit"))
                Util.OpenLink("https://platform.claude.com/spending/billing");
            ImGui.TextWrapped("Make an account or sign in, then press Buy credits. A small amount lasts a long time. Keep auto-reload off, so it can never spend more than you paid.");
            if (ImGui.Button("2. Create a key"))
                Util.OpenLink("https://platform.claude.com/keys/api-keys");
            ImGui.TextWrapped("Press Create key. If it asks how to connect, choose Somewhere else. Name it Recruiter, pick yourself as the linked account and one workspace as the scope, then copy the key. It is shown only once.");
            if (ImGui.Button("3. Paste my key"))
            {
                ai.SetKey(ImGui.GetClipboardText());
                tryOpen = true;
            }

            ImGui.TextWrapped("That's it! Keep the key secret. Anyone who has it can spend your credit.");
        }

        if (ai.Status.Length > 0)
        {
            using var color = ImRaii.PushColor(ImGuiCol.Text, ai.Failed ? Theme.Amber : Theme.Green);
            ImGui.TextWrapped(ai.Status);
        }

        if (ai is { Failed: true, HasKey: true } && ImGui.Button("Try again"))
            ai.Retry();

        if (tryOpen && ai.HasKey)
        {
            DrawPractice();
            DrawQuiz();
        }

        DrawLearned();

        ImGui.Separator();
        ImGui.TextUnformatted("How replies should sound");
        config.AiStyle = EditBox("##style", config.AiStyle, 600, 3);
        ImGui.TextDisabled($"Estimated cost so far: ${config.AiSpent:0.0000}");
        ImGui.TextWrapped("Privacy: while this is on, your conversations with players who reply are sent to Anthropic, the company that runs the AI. Player names are left out.");
    }

    private void DrawLearned()
    {
        if (config.AiExamples.Count == 0 || !ImGui.CollapsingHeader($"What the AI learned from you ({config.AiExamples.Count})###learned"))
            return;
        ImGui.TextDisabled("The AI reads these before every reply, so it sounds more like you. When you change an AI reply before sending it, your version is added here too. The oldest ones make room for new ones.");
        AiExample? removed = null;
        for (var i = config.AiExamples.Count - 1; i >= 0; i--)
        {
            using var id = ImRaii.PushId(i);
            var example = config.AiExamples[i];
            if (ImGui.SmallButton("Forget"))
                removed = example;
            ImGui.SameLine();
            ImGui.TextColored(Theme.Lavender, example.Theirs);
            ImGui.TextWrapped(example.Yours);
        }

        if (removed == null)
            return;
        config.AiExamples.Remove(removed);
        config.Save();
    }

    /// <summary>The other way around: the AI thinks of the questions and the user checks the answers.</summary>
    private void DrawQuiz()
    {
        using var id = ImRaii.PushId("quiz");
        ImGui.Separator();
        ImGui.TextColored(Theme.Blue, "The AI asks, you answer");
        if (ai.IsMakingQuiz)
        {
            ImGui.TextColored(Theme.Blue, "Thinking of questions...");
            return;
        }

        var card = ai.Quiz.FirstOrDefault();
        if (card != quizCard)
        {
            quizCard = card;
            quizAnswer = card?.Answer ?? string.Empty;
        }

        if (card == null)
        {
            ImGui.TextWrapped($"Get {AiQuiz.Count} questions a player might ask about your FC. The AI fills in the answers from your FC FAQ. You only fix what is wrong.");
            if (ImGui.Button(ai.QuizCost > 0 ? $"Give me {AiQuiz.Count} more" : $"Give me {AiQuiz.Count} questions"))
            {
                // The newest FAQ, even if it was not saved yet.
                config.AiAbout = faqText;
                ai.StartQuiz();
            }

            ImGui.SameLine();
            ImGui.TextDisabled(ai.QuizCost > 0 ? $"The last {AiQuiz.Count} cost about ${ai.QuizCost:0.0000}." : "This costs a tiny bit of AI credit, usually well under a cent.");
            return;
        }

        if (ai.Quiz.Count > 1)
            ImGui.TextDisabled($"{ai.Quiz.Count} questions to go");
        else
            ImGui.TextDisabled("Last question");
        using (ImRaii.PushColor(ImGuiCol.Text, Theme.Lavender))
            ImGui.TextWrapped($"Player: {card.Question}");
        if (card.Answer.Length > 0)
            ImGui.TextColored(Theme.Green, "This is what the AI would say. Change anything that is wrong.");
        else
            ImGui.TextColored(Theme.Amber, "The AI does not know this yet. Write the answer yourself, or skip the question.");
        WrappedBox.Draw($"##answer{card.Question}", ref quizAnswer, TellBuilder.MaxBytes, new Vector2(-1, ImGui.GetTextLineHeight() * 4));
        using (ImRaii.Disabled(quizAnswer.Trim().Length == 0))
        {
            if (ImGui.Button("Teach the AI this"))
                ai.FinishQuizCard(card, quizAnswer);
        }

        ImGui.SameLine();
        if (ImGui.Button("Skip"))
            ai.FinishQuizCard(card, string.Empty);
    }

    private void DrawPractice()
    {
        ImGui.Separator();
        ImGui.TextColored(Theme.Blue, "You ask, the AI answers");
        ImGui.TextUnformatted("Ask something a player might ask. Only you see this. Nothing is sent in game.");
        ImGui.TextColored(Theme.Amber, "Each question costs a tiny bit of AI credit, usually well under a cent.");
        ImGui.TextColored(Theme.Green, "Not happy with the answer? Change it, then press Teach the AI this. The AI learns from it for next time.");
        ImGui.SetNextItemWidth(-(130 * ImGuiHelpers.GlobalScale));
        var enter = ImGui.InputTextWithHint("##question", "do you guys have a house?", ref question, 300, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        using (ImRaii.Disabled(ai.IsBusy || question.Trim().Length == 0))
        {
            if ((ImGui.Button("Ask", new Vector2(-1, 0)) || enter) && !ai.IsBusy && question.Trim().Length > 0)
            {
                // The newest FAQ, even if it was not saved yet.
                config.AiAbout = faqText;
                ai.Ask(question);
                question = string.Empty;
            }
        }

        if (ai.PracticeCost > 0)
            ImGui.TextDisabled($"The last question cost about ${ai.PracticeCost:0.0000}.");

        var practice = ai.Practice;
        var answered = practice.Chat.Count > 0 && !practice.Chat[^1].FromThem ? practice.Chat[^1] : null;
        if (answered != correcting)
        {
            correcting = answered;
            correction = answered?.Text ?? string.Empty;
            taught = false;
        }

        foreach (var line in practice.Chat.TakeLast(8))
        {
            // The last reply can be edited below instead.
            if (line == answered)
                continue;
            using var color = ImRaii.PushColor(ImGuiCol.Text, line.FromThem ? Theme.Lavender : Theme.Green);
            ImGui.TextWrapped($"{(line.FromThem ? "Player" : "AI reply")}: {TellBuilder.Fill(line.Text, AiDrafter.PracticeName, string.Empty)}");
        }

        if (ai.IsBusy)
            ImGui.TextColored(Theme.Blue, "Writing a reply...");
        else if (practice.Meaning is { } meaning)
        {
            ImGui.TextDisabled(meaning switch
            {
                ReplyTone.Yes => "The AI thinks this is a yes. With a real player, you would now right-click them and choose Invite to FC.",
                ReplyTone.No => "The AI thinks this is a no. With a real player, you would now right-click them and choose Do not contact.",
                ReplyTone.Interested => "The AI thinks they want to hear more. With a real player, you could send your More Info message instead.",
                _ => "With a real player, you get this answer when you choose Recommended response.",
            });
        }

        if (answered != null && !ai.IsBusy)
        {
            ImGui.TextColored(Theme.Green, "This is the AI's answer. Change it to what you would say, then press Teach the AI this. {first} becomes their first name.");
            if (WrappedBox.Draw("##correction", ref correction, TellBuilder.MaxBytes, new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
                taught = false;
            using (ImRaii.Disabled(taught || correction.Trim().Length == 0))
            {
                if (ImGui.Button(taught ? "Learned!###teach" : "Teach the AI this###teach"))
                {
                    ai.Teach(correction);
                    taught = true;
                }
            }

            ImGui.SameLine();
            if (ImGui.Button("Start over"))
                ai.ResetPractice();
            ImGui.SameLine();
            ImGui.TextDisabled("Teaching is free.");
        }

        ImGui.Separator();
    }

    private void DrawFaq()
    {
        ImGui.TextWrapped("Tell the AI about your Free Company here. It reads all of this before every reply, and it only promises things you wrote. Fill in the answers you want and leave the rest empty. You can add your own questions and notes anywhere.");
        if (!ai.HasKey)
            ImGui.TextColored(Theme.Amber, "The AI is not set up yet. Open the AI replies tab to do that first.");
        WrappedBox.Draw("##faq", ref faqText, 20000, new Vector2(-1, -(ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y)));
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            config.AiAbout = faqText;
            config.Save();
        }

        ImGui.TextDisabled("Click outside the box to save.");
    }

    private string EditBox(string id, string text, int length, int lines)
    {
        WrappedBox.Draw(id, ref text, length, new Vector2(-1, ImGui.GetTextLineHeight() * lines));
        if (ImGui.IsItemDeactivatedAfterEdit())
            saveNeeded = true;
        return text;
    }

    private void DrawAnswers()
    {
        ImGui.TextWrapped("Write answers to common questions here. When a player's message has one of the keywords, Recruiter suggests that answer as the Recommended response. If the AI is on, its answer is used first. Nothing is sent until you press Enter. Answers you leave empty are never suggested.");
        var changed = false;
        var delete = -1;
        for (var i = 0; i < config.Answers.Count; i++)
        {
            var answer = config.Answers[i];
            using var id = ImRaii.PushId(i);
            var missing = answer.Text.Length == 0 ? " (empty)" : string.Empty;
            if (!ImGui.CollapsingHeader($"{answer.Title}{missing}###answer"))
                continue;

            var title = answer.Title;
            if (ImGui.InputText("Name", ref title, 40))
                answer.Title = title;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            var keywords = answer.Keywords;
            if (ImGui.InputText("Keywords, with commas", ref keywords, 400))
                answer.Keywords = keywords;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            var text = answer.Text;
            if (WrappedBox.Draw("##text", ref text, TellBuilder.MaxBytes, new Vector2(-1, ImGui.GetTextLineHeight() * 4)))
                answer.Text = text;
            changed |= ImGui.IsItemDeactivatedAfterEdit();

            using (ImRaii.Disabled(!ImGui.GetIO().KeyCtrl))
            {
                if (ImGui.Button("Delete answer"))
                    delete = i;
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip("To delete this answer, hold Ctrl and click.");
        }

        if (delete >= 0)
        {
            config.Answers.RemoveAt(delete);
            changed = true;
        }

        if (ImGui.Button("+ Add answer"))
        {
            config.Answers.Add(new QuickAnswer { Title = $"Answer {config.Answers.Count + 1}" });
            changed = true;
        }

        if (changed)
            config.Save();
    }

    private void DrawScoreboard()
    {
        var board = config.Scoreboard;
        var total = board.OpeningTotal(config.Messages);
        using (var table = ImRaii.Table("scores", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner))
        {
            if (table)
            {
                foreach (var header in new[] { "Intro", "Sent", "Replies", "Reply rate", "Joined", "Join rate" })
                    ImGui.TableSetupColumn(header);
                ImGui.TableHeadersRow();
                foreach (var (script, stats) in board.Openings(config.Messages).Append(("Total", total)))
                {
                    var rate = stats.Sent == 0 ? "-" : $"{100 * stats.Replies / stats.Sent}%";
                    var joinRate = stats.Sent == 0 ? "-" : $"{100.0 * stats.Joins / stats.Sent:0.0}%";
                    foreach (var cell in new[] { script, $"{stats.Sent}", $"{stats.Replies}", rate, $"{stats.Joins}", joinRate })
                    {
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(cell);
                    }
                }
            }
        }

        DrawForecast(total);
        ImGui.Spacing();
        ImGui.TextWrapped(board.BestHour() is { } hour
            ? $"Best hour so far: {DateTime.Today.AddHours(hour):t} to {DateTime.Today.AddHours(hour + 1):t}, with a {100 * board.RepliesByHour[hour] / board.SentByHour[hour]}% reply rate."
            : $"Your best time of day shows up here once you have sent {Scoreboard.MinimumForBestHour} messages in the same hour of the day.");
        ImGui.TextDisabled("When someone joins, the first message you sent them gets the credit.");
        var (contacted, invited, recruited, no) = history.Totals();
        ImGui.Spacing();
        ImGui.TextWrapped($"Everyone so far: {contacted} contacted. Of those, {recruited} recruited, {invited} invited but not joined yet, and {no} marked do not contact.");
        if (history.BlockedAutomatically > 0)
            ImGui.TextWrapped($"{history.BlockedAutomatically} more were never contacted and are marked do not contact by themselves, because they are in a Free Company, from another world or on a free trial.");
        ImGui.Spacing();
        ImGui.Separator();
        DrawDeepSearches();
    }

    private static void DrawForecast(ScriptStats total)
    {
        ImGui.Spacing();
        ImGui.TextColored(Theme.Blue, "How many people will join?");
        ImGui.TextWrapped(JoinForecast.Describe(total));
        foreach (var people in new[] { 100, 400 })
        {
            if (JoinForecast.For(total, people) is { } guess)
                ImGui.TextWrapped($"Message {people} more people and about {guess.Average} should join (usually {guess.Low} to {guess.High}).");
        }
    }

    private void DrawDeepSearches()
    {
        ImGui.TextColored(Theme.Blue, "Is Deep search worth it?");
        ImGui.TextWrapped(DeepSearchResult.Total(config.DeepSearches));
        if (config.DeepSearches.Count == 0)
            return;
        using (var table = ImRaii.Table("deepSearches", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner))
        {
            if (table)
            {
                foreach (var header in new[] { "Deep search", "Found", "Quick search missed", "New on your list" })
                    ImGui.TableSetupColumn(header);
                ImGui.TableHeadersRow();
                foreach (var result in DeepSearchResult.Latest(config.DeepSearches))
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{result.Utc.ToLocalTime():g}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{result.Found}");
                    ImGui.TableNextColumn();
                    ImGui.TextColored(result.Missed > 0 ? Theme.Green : Theme.Red, $"{result.Missed}");
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted($"{result.Added}");
                }
            }
        }

        ImGui.TextDisabled("Some of the missed people may have just logged in while the search was running.");
    }

    private void DrawShare()
    {
        ImGui.TextWrapped("This keeps two officers from messaging the same person.\n\n1. Press Copy my list.\n2. Paste it to the other officer, for example on Discord.\n3. They copy it and press Import from clipboard.\n4. Do the same with their list.\n\nLists do not update by themselves, so swap them again now and then.");
        ImGui.Spacing();
        if (ImGui.Button("Copy my list", ImGuiHelpers.ScaledVector2(160, 0)))
        {
            var contacts = history.Export().ToList();
            ImGui.SetClipboardText(ShareCode.Create(contacts));
            shareStatus = $"Copied {contacts.Count} players.";
        }

        ImGui.SameLine();
        if (ImGui.Button("Import from clipboard", ImGuiHelpers.ScaledVector2(200, 0)))
        {
            if (ShareCode.TryRead(ImGui.GetClipboardText(), out var contacts))
            {
                var added = history.Import(contacts, DateTime.UtcNow);
                config.Save();
                shareStatus = $"Added {added} new players. {contacts.Count - added} were already on your list.";
            }
            else
            {
                shareStatus = "That did not work. Copy the whole list the other officer sent you, then try again.";
            }
        }

        ImGui.TextUnformatted(shareStatus);
        ImGui.Spacing();
        ImGui.TextWrapped("What is in the list: player names, worlds, when they were contacted, and who should not be contacted. Your conversations are never included.");
    }
}
