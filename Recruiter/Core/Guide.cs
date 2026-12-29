using System.Collections.Generic;

namespace Recruiter.Core;

/// <summary>The instructions: what to do now, and the texts of the guide window and the menu tooltips.</summary>
public static class Guide
{
    public const string Recommended = "Puts a suggested answer in the box at the bottom. Edit it there and press Enter to send it.";
    public const string Rewrite = "Asks the AI for a different answer. This uses a little API credit.";
    public const string SavedAnswers = "Your own ready answers. The one you pick goes in the box at the bottom to edit first.";
    public const string Invite = "Sends the Free Company invite, then a message that explains how to accept it. They stay on Talking until you welcome them.";
    public const string Welcome = "Posts your welcome message in Free Company chat, where everyone can see it. Use it after they join. It also takes them off Talking.";
    public const string DoneTalking = "Takes them off Talking for now. They come back when they write again.";
    public const string DoNotContact = "For a no. Recruiter will not message or invite them, and they stay off Talking.";
    public const string AllowContact = "Undoes Do not contact.";
    public const string MarkContacted = "For someone you reached out to in another way. Nothing is sent.";
    public const string MarkAnswered = "Stops the flashing without sending anything.";
    public const string MarkJoined = "They are in your FC. They leave Talking and get no more recruiting messages. Welcome in FC chat does this too.";
    public const string Forget = "Erases everything saved about them, including the conversation. Recruiter treats them as new.";

    public static readonly string[] Steps =
    [
        "Press Find players. It looks for new and returning players in every zone at once and then zone by zone, which takes around 5 minutes. The list fills while it runs, and Stop search keeps everyone found so far. The best matches are on top. Your list is saved. Press Refresh later to add more people to it. Find players starts a new list.",
        "Click a player. To pick several, Shift+click the last one, or Ctrl+click them one by one.",
        "Right-click any of them and choose an intro to send. It goes to everyone you picked who was not contacted before, one every 4 seconds.",
        "Wait for replies. Anyone who answers moves to the Talking tab, which lights up.",
        "On Talking, right-click them and choose Recommended response. Change it if you like, then press Enter to send it. You can also just type your own.",
        "When they say yes, right-click them and choose Invite to FC. If they don't know how to accept, choose Send How to accept the invite.",
        "When they join, press Welcome in FC chat above the list. That marks them as recruited and takes them off Talking.",
        "If they say no, choose Send Polite goodbye first, then Do not contact.",
    ];

    public static readonly (string Name, string Text)[] Menu =
    [
        ("Invite to FC", Invite),
        ("Welcome in FC chat", Welcome),
        ("Recommended response", Recommended),
        ("Write another response", Rewrite),
        ("Saved answers", SavedAnswers),
        ("Send ...", "Sends that message right away. Hover over it to read it first."),
        ("Edit messages", "Changes, adds or deletes your messages."),
        ("Mark as recruited", MarkJoined),
        ("Do not contact", DoNotContact),
        ("More > Done talking", DoneTalking),
        ("More > Mark reply as answered", MarkAnswered),
        ("More > Mark as contacted", MarkContacted),
        ("More > Mark as not contacted", Forget),
    ];

    public static readonly (string Problem, string Fix)[] Problems =
    [
        ("The list is empty", "Uncheck a filter above the list, or press Refresh. People you already contacted are hidden until you uncheck Hide contacted and free trial."),
        ("Someone I messaged disappeared", "They are only hidden. Type their name in Find someone by name on the Players tab. They also show up on Talking when they reply, or as Follow up? after a day if they are online when you search."),
        ("What does Seen 2h ago mean?", "The latest search did not find them, so they are probably offline. They stay on your list for 14 days after they were last seen."),
        ("It says Unconfirmed", "The game did not show your message going out. They may be offline, busy or in a duty. To try again, right-click them, choose More and then Mark as not contacted, then send it."),
        ("Invite to FC did not work", "Invite them by hand within 3 minutes. Recruiter still marks them and sends the instructions. They must be online and from your home world, and your rank must be allowed to invite."),
        ("Suggested answers are off", "Fill in FC FAQ under AI, answers and more. The AI only knows what you write there. Try it on the AI replies tab lets you practice and correct it."),
        ("Is anything sent by itself?", "No. Something is sent only when you choose a message or an invite, or press Enter in the box. An invite also sends the message about how to accept it."),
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
            return "Searching every zone, then each one by itself. This takes around 5 minutes. Stop search keeps everyone found so far.";
        if (picked is { All: > 0, Fresh: 0 })
            return "Already contacted, or not able to join. Pick someone marked No who is not red.";
        if (picked.All == 1)
            return $"Right-click them and {send}. Want more people? Shift+click another name.";
        if (picked.All > 1)
            return $"Right-click any of them and {send}. It goes to everyone selected who was not contacted before.";
        if (waiting > 0)
            return $"{waiting} {(waiting == 1 ? "person is" : "people are")} waiting for an answer. Open the Talking tab.";
        if (found == 0)
            return "Press Find players to start.";
        return fresh == 0
            ? "Nobody new to message here. Press Refresh later, or uncheck a filter."
            : $"Click a player, or Shift+click to pick several. Then right-click and {send}.";
    }

    /// <summary>For the box that finds someone by name.</summary>
    public static string Finding(string name, int shown) => shown == 0
        ? $"Nobody named \"{name.Trim()}\" on your list or among the people you contacted."
        : "These are from your list and everyone you contacted, whatever the filters hide. Right-click a name for options.";

    /// <summary>What to do now for one conversation.</summary>
    public static string Conversation(string name, ContactRecord? record, bool needsWelcome, bool followUp) => record switch
    {
        { Waiting: true, Tone: ReplyTone.Yes, Status: not (ContactStatus.Invited or ContactStatus.Joined) } =>
            $"That sounds like a yes! Right-click {name} and choose Invite to FC.",
        { Waiting: true, Tone: ReplyTone.No } =>
            $"That sounds like a no. Right-click {name} and choose Send Polite goodbye, then Do not contact.",
        { Waiting: true } => $"{name} is waiting. Right-click them and choose Recommended response, or type your own below.",
        _ when needsWelcome => $"{name} joined! Press Welcome in FC chat, and they leave this list.",
        _ when followUp => $"{name} never answered. Right-click them and choose Send Follow-up, or More and then Done talking.",
        { Status: ContactStatus.Invited } => $"Wait for {name} to accept, then right-click them and choose Welcome in FC chat. If they are stuck, choose Send How to accept the invite.",
        _ => $"Nothing to do until {name} writes back.",
    };

    /// <summary>What to do now on the Talking tab when no single conversation is open.</summary>
    public static string Talking(int shown, int picked) =>
        shown == 0 ? "Nobody here yet. People show up when they reply to you. Send some intros on the Players tab."
        : picked > 1 ? "Right-click any of them for things you can do with all of them."
        : "Click a name to read the conversation.";
}
