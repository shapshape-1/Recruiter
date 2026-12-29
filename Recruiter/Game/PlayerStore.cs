using System;
using System.Collections.Generic;
using System.IO;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>
/// Keeps the list of players in a file of its own. The settings are written again with every message, and a long
/// list would slow that down.
/// </summary>
public static class PlayerStore
{
    private static string FilePath => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "players.json");

    public static List<Prospect> Load()
    {
        try
        {
            return File.Exists(FilePath) ? SavedPlayers.Read(File.ReadAllText(FilePath), DateTime.UtcNow) : [];
        }
        catch (Exception e)
        {
            // The next search fills the list again.
            Plugin.Log.Error(e, "The saved players could not be read");
            return [];
        }
    }

    public static void Save(IEnumerable<Prospect> players)
    {
        try
        {
            // Written next to the old file first, so a crash cannot leave half a list.
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, SavedPlayers.Write(players));
            File.Move(temporary, FilePath, true);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The players could not be saved");
        }
    }
}
