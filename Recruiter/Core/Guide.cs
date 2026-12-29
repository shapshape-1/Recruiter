using System.Collections.Generic;

namespace Recruiter.Core;

/// <summary>The instructions: what to do now, and the texts of the guide window and the menu tooltips.</summary>
public static class Guide
{
    public const string FindPlayers = "Starts a new list of new and returning players from every zone. It usually takes less than a minute.\n\nIf you already have a list, you are asked before it is replaced. Everyone you ever found stays on the Database tab.";
    public const string Refresh = "Searches again and adds new people to the list you have. It also updates who is online. Nobody is removed.";
    public const string DeepSearch = "Does a quick search, then checks every location in the game's Player Search window one by one, and adds anyone the quick search missed. Nobody is removed.\n\nAt the end it tells you how many people the quick search missed. If that is often 0, you do not need this.\n\nIt takes longer than a quick search, and says at the end how many seconds it took. You can message, invite and welcome people while it runs. It pauses for an invite and then goes on by itself. You need a list first, so press Find players before this.";
    public const string StopSearch = "Ends the search now. Everyone found so far stays on your list.";
    public const string FindByName = "Type part of a name. This looks through your list and everyone you ever contacted, even people the checkboxes hide.\n\nPress Clear to see your normal list again.";
    public const string FindInDatabase = "Type part of a name, world, job, zone or FC tag, or words from a conversation.";
    public const string HideContacted = "Hides people you already messaged, and people on a free trial, who cannot join a Free Company.";
    public const string HideInCompany = "Hides people who are already in a Free Company.";
    public const string HomeWorldOnly = "Shows only people from your home world. Nobody else can join your Free Company.";
    public const string Glow = "When someone is waiting for your answer, the Talking tab flashes and their row glows. Untick this for a steady color.";
    public const string Tools = "Set up AI replies, write down facts about your FC, edit your saved answers, see which messages work best, and swap lists with other officers.";
    public const string HowToUse = "Opens the instructions.";

    public const string Recommended = "Puts a suggested answer in the box at the bottom. Nothing is sent until you press Enter, so you can change it first.";
    public const string Rewrite = "Asks the AI to write a different answer. This costs a tiny bit of your AI credit.";
    public const string SavedAnswers = "Answers you wrote earlier. Pick one and it goes in the box at the bottom. Nothing is sent until you press Enter.";
    public const string Invite = "Sends the Free Company invite, then a message that explains how to accept it.\n\nThey must be online and from your home world, and your FC rank must be allowed to invite. If a search is running or other messages are still being sent, they pause for the invite and then go on by themselves.";
    public const string Welcome = "Use this after they join. It posts your welcome message in Free Company chat, where everyone can see it, and marks them as recruited.";
    public const string DoneTalking = "Takes them off the Talking tab. If they write to you again, they come back.";
    public const string DoNotContact = "Use this when someone says no. Recruiter will not message or invite them anymore, even if they write to you again. You can undo it here.";
    public const string AllowContact = "Undoes Do not contact, so you can message and invite them again.";
    public const string MarkContacted = "Use this if you already talked to them outside of Recruiter. Nothing is sent.";
    public const string MarkAnswered = "Use this when their message needs no answer. The flashing stops and nothing is sent.";
    public const string MarkJoined = "Use this if they are already in your Free Company. They leave the Talking tab and get no more recruiting messages. Nothing is sent.";
    public const string Forget = "Deletes your conversation and everything about contacting them. They count as someone new again, and stay on the Database tab. This cannot be undone.";

    public static readonly string[] Steps =
    [
        "Press Find players. Recruiter looks for new and returning players in every zone. This usually takes less than a minute.",
        "Click a player to select them. To select more, hold Ctrl and click each one, or hold Shift and click the last one to select everyone in between.",
        "Right-click anyone you selected and choose a message to send. It goes to everyone selected, one every 4 seconds. Your opening messages skip people you already contacted.",
        "Wait for replies. When someone answers, they move to the Talking tab and the tab lights up.",
        "To answer, open the Talking tab and click their name. Type in the box at the bottom and press Enter. Need an idea? Right-click them and choose Recommended response.",
        "If they say yes, right-click them and choose Invite to FC. If they cannot find the invite, choose Send How to accept the invite.",
        "When they join, press Welcome in FC chat above the list. That person is done!",
        "If they say no, right-click them and choose Send Polite goodbye. After that, choose Do not contact.",
        "Want more people later? Press Refresh to add them to your list. Deep search takes longer and checks every location one by one, for anyone the quick search missed. Find players starts a new list instead.",
        "Looking for someone from before? The Database tab has everyone you ever found or contacted. Click a name to read your old conversation.",
    ];

    public static readonly (string Name, string Text)[] Menu =
    [
        ("Invite to FC", Invite),
        ("Welcome in FC chat", Welcome),
        ("Recommended response", Recommended),
        ("Write another response", Rewrite),
        ("Saved answers", SavedAnswers),
        ("Send ...", "Sends that message. Point at it first to read the whole message. If a batch is still being sent, a message to one person goes out next, and a message to a group goes after the batch."),
        ("Edit messages", "Change, add or delete your messages. Nothing is sent."),
        ("Mark as recruited", MarkJoined),
        ("Do not contact", DoNotContact),
        ("More > Done talking", DoneTalking),
        ("More > Mark reply as answered", MarkAnswered),
        ("More > Mark as contacted", MarkContacted),
        ("More > Mark as not contacted", Forget),
    ];

    public static readonly (string Problem, string Fix)[] Problems =
    [
        ("My list is empty or very short", "The checkboxes above the list hide people. Untick them one at a time to see who is hidden. They are ticked again each time you open the window. If you want more people, press Refresh or Deep search."),
        ("The checkboxes do nothing", "Look at the box that says Find someone by name. While there is text in it, the checkboxes are ignored. Press Clear."),
        ("Someone I messaged disappeared", "They are only hidden. Type their name in Find someone by name, or untick Hide contacted and free trial. If they reply, they show up on the Talking tab."),
        ("What does \"Seen 2h ago\" mean?", "The latest search did not find them, so they are probably offline. If no search finds them for 14 days, they leave your list. They stay on the Database tab."),
        ("Why are people I never messaged marked Do not contact?", "They are in a Free Company already, from another world or on a free trial, so each search marks them by itself. When a later search finds that they left their Free Company or bought the game, the mark goes away. To message one of them anyway, right-click them and choose Allow contact again. Recruiter does not mark them again after that."),
        ("What does \"Unconfirmed\" mean?", "Recruiter tried to send your message, but the game did not show it going out. They may be offline, busy or in a duty. To try again, right-click them, choose More, then Mark as not contacted. Then send your message again."),
        ("Invite to FC did not work", "Check that they are online and from your home world, and that your FC rank can invite. You can also invite them yourself in the game. Do it within 3 minutes and Recruiter still marks them as invited and sends the instructions."),
        ("Can I invite during a search?", "Yes. Invites and searches both use the game's Player Search, so the search finishes the location it is on, pauses for the invite, and then goes on by itself."),
        ("The suggested answers are wrong", "Press AI, answers and more. If you use the AI, write more about your Free Company on the FC FAQ tab, because the AI only knows what is there. If you do not, change your answers on the Answers tab."),
        ("Does Recruiter send anything by itself?", "No. It only sends something when you choose it from a menu, press a button for it, or press Enter in the box. The one extra is Invite to FC, which also sends the message about how to accept."),
    ];

    /// <summary>What to do now on the Players tab.</summary>
    /// <param name="intro">The name of the first opening message, or empty when there is none.</param>
    /// <param name="found">Players on the list.</param>
    /// <param name="fresh">Shown players who can join and were not contacted.</param>
    /// <param name="picked">Selected players, and how many of those are fresh.</param>
    public static string Players(string intro, bool searching, int found, int fresh, int waiting, (int All, int Fresh) picked)
    {
        var send = intro.Length > 0 ? $"choose Send {intro}" : "choose a message to send";
        if (searching)
            return "Searching. You can already message people while you wait.";
        if (picked is { All: > 0, Fresh: 0 })
            return "You already contacted them, or they cannot join. Pick someone with a green No instead.";
        if (picked.All == 1)
            return $"Right-click them and {send}. To select more people, hold Ctrl and click them.";
        if (picked.All > 1)
            return $"Right-click any of them and {send}. People you already contacted are skipped.";
        if (waiting > 0)
            return $"{waiting} {(waiting == 1 ? "person is" : "people are")} waiting for an answer. Open the Talking tab.";
        if (found == 0)
            return "Press Find players to start your list.";
        return fresh == 0
            ? "Nobody new to message here. Press Refresh or Deep search to look for more people, or untick a checkbox above the list."
            : $"Click a player to select them. Then right-click them and {send}.";
    }

    /// <summary>For the box that finds someone by name.</summary>
    public static string Finding(string name, int shown) => shown == 0
        ? $"Nobody named \"{name.Trim()}\" on your list or among the people you contacted. Press Clear to see everyone again."
        : "Showing everyone with this name, even people the checkboxes hide. Press Clear to go back to your list.";

    /// <summary>What to do now for one conversation.</summary>
    public static string Conversation(string name, ContactRecord? record, bool needsWelcome, bool followUp) => record switch
    {
        { Waiting: true, Tone: ReplyTone.Yes, Status: not (ContactStatus.Invited or ContactStatus.Joined) } =>
            $"That sounds like a yes! Right-click {name} and choose Invite to FC.",
        { Waiting: true, Tone: ReplyTone.No } =>
            $"That sounds like a no. Right-click {name} and choose Send Polite goodbye. After that, choose Do not contact.",
        { Waiting: true } => $"{name} is waiting for you. Type an answer below, or right-click them and choose Recommended response.",
        _ when needsWelcome => $"{name} joined! Press Welcome in FC chat to say hello.",
        _ when followUp => $"{name} has not answered. Right-click them and choose Send Follow-up to try once more, or More and then Done talking to leave it.",
        { Status: ContactStatus.Invited } => $"Waiting for {name} to accept. If they need help, right-click them and choose Send How to accept the invite. Once they join, choose Welcome in FC chat.",
        _ => $"Nothing to do until {name} writes back.",
    };

    /// <summary>What to do now on the Database tab.</summary>
    public static string Database(int shown, int picked) =>
        shown == 0 ? "Nobody here. Clear the search box or untick the checkbox, or press Find players if you have not searched yet."
        : picked > 1 ? "Right-click any of them to do something for everyone selected."
        : "This is everyone you ever found or contacted. Click a name to see their details and read your conversation.";

    /// <summary>What to do now on the Talking tab when no single conversation is open.</summary>
    public static string Talking(int shown, int picked) =>
        shown == 0 ? "Nobody here yet. People show up here when they reply. Message someone on the Players tab first."
        : picked > 1 ? "Right-click any of them to do something for everyone selected."
        : "Click a name to read the conversation.";
}
