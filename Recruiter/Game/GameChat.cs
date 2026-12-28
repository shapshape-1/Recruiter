using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Recruiter.Game;

public static unsafe class GameChat
{
    /// <summary>Runs one line as if it was typed in the chat box.</summary>
    public static void Send(string text)
    {
        var value = Utf8String.FromString(text);
        try
        {
            UIModule.Instance()->ProcessChatBoxEntry(value);
        }
        finally
        {
            value->Dtor(true);
        }
    }
}
