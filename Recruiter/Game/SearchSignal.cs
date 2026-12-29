using System;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace Recruiter.Game;

/// <summary>
/// Notices when the game has received everyone for a player search. Only the entry of Player Search itself is replaced, so
/// the friend list and other lists are left alone. Without it, a search ends by waiting.
/// </summary>
public sealed unsafe class SearchSignal : IDisposable
{
    private delegate void EndRequest(InfoProxySearch* proxy);

    private Hook<EndRequest>? hook;
    private bool tried;

    /// <summary>When the game last said it was finished. Null when it has not since <see cref="Reset"/>.</summary>
    public DateTime? At { get; private set; }

    public void Reset() => At = null;

    /// <summary>Starts listening. The game has no Player Search until it has loaded, so this is not done right away.</summary>
    public void Listen(InfoProxySearch* proxy)
    {
        if (tried || proxy == null)
            return;
        tried = true;
        try
        {
            hook = Plugin.Interop.HookFromFunctionPointerVariable<EndRequest>((nint)(&proxy->VirtualTable->EndRequest), OnEnd);
            hook.Enable();
        }
        catch (Exception e)
        {
            hook?.Dispose();
            hook = null;
            Plugin.Log.Warning(e, "Cannot notice when a player search is finished, so searches wait longer");
        }
    }

    public void Dispose() => hook?.Dispose();

    private void OnEnd(InfoProxySearch* proxy)
    {
        At = DateTime.UtcNow;
        hook!.Original(proxy);
    }
}
