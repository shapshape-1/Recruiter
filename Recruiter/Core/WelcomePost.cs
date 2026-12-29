using System.Text.RegularExpressions;

namespace Recruiter.Core;

/// <summary>The last step: a welcome in Free Company chat, once a player has joined.</summary>
public static class WelcomePost
{
    /// <summary>The private welcome from before version 6.</summary>
    public const string OldText = "Welcome to the Free Company, {first}! Say hi in chat by typing /fc and then your message. If you need help with anything, just ask. Happy to have you!";

    private const string Text = "Everyone say hi to {first}! Welcome to the family, we're so happy you're here! If you need help with anything at all, just ask right here.";

    /// <summary>The first welcome message, with the Discord invite if the user wrote one in the FAQ.</summary>
    public static string Create(string faq)
    {
        var link = Regex.Match(faq, @"discord\.(gg|com/invite)/[A-Za-z0-9-]+");
        return link.Success ? $"{Text} Our Discord is optional, but we'd love to see you there: {link.Value}" : Text;
    }

    /// <summary>Only the built-in welcome goes to Free Company chat, not a script that happens to share its name.</summary>
    public static bool Is(MessageTemplate script) => script.Id.Length == 0 && script.Title == SpecialScripts.Welcome;

    public static bool IsNeeded(ContactRecord record) =>
        record is { Status: ContactStatus.Joined, DoNotContact: false } && !record.SentScripts.Contains(SpecialScripts.Welcome);
}
