using System.Collections.Generic;
using System.Linq;

namespace Recruiter.Core;

/// <summary>One message that is waiting to be sent.</summary>
/// <param name="Script">The name of the saved message, or empty when the user typed it.</param>
public sealed record Tell(Prospect Player, string Command, string Script, string Id)
{
    public bool ToCompany { get; init; }

    /// <summary>Only for players who were not contacted yet.</summary>
    public bool OnlyNew { get; init; }

    /// <summary>For one person, so it goes before the rest of a batch.</summary>
    public bool First { get; init; }
}

/// <summary>The messages that are waiting, in the order they go out.</summary>
public sealed class SendQueue
{
    private readonly List<Tell> tells = [];

    public int Count => tells.Count;

    public void Clear() => tells.Clear();

    /// <summary>True when this player is already waiting for the same saved message.</summary>
    public bool Has(string key, string script) => script.Length > 0 && tells.Exists(t => t.Player.Key == key && t.Script == script);

    /// <summary>Adds a message behind the batches, or behind the others that go first.</summary>
    public void Add(Tell tell)
    {
        // After a goodbye, nothing else from a batch makes sense.
        if (tell.Script == SpecialScripts.Goodbye)
            DropBatch(tell.Player.Key);
        tells.Insert(tell.First ? tells.TakeWhile(t => t.First).Count() : tells.Count, tell);
    }

    /// <summary>Puts a message in front of everything, for the instructions that belong to an invite.</summary>
    public void AddInvite(Tell tell)
    {
        DropBatch(tell.Player.Key);
        tells.Insert(0, tell);
    }

    private void DropBatch(string key) => tells.RemoveAll(t => !t.First && t.Player.Key == key);

    /// <summary>
    /// Takes the next message that still makes sense, or null when there is none. Things may have changed since a long
    /// batch was started. A goodbye still goes out to someone who was marked do not contact right after it was chosen.
    /// </summary>
    public Tell? Next(ContactHistory history)
    {
        while (tells.Count > 0)
        {
            var next = tells[0];
            tells.RemoveAt(0);
            if (history.IsDoNotContact(next.Player.Key) && next.Script != SpecialScripts.Goodbye)
                continue;
            if (next.OnlyNew && history.WasContacted(next.Player.Key))
                continue;
            return next;
        }

        return null;
    }
}
