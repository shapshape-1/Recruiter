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
    private static string DatabasePath => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "database.json");

    // Set when the database could not be read, so saving cannot replace it with an almost empty one.
    private static bool databaseLocked;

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

    public static PlayerDatabase LoadDatabase()
    {
        databaseLocked = false;
        try
        {
            return new PlayerDatabase(File.Exists(DatabasePath) ? SavedPlayers.ReadAll(File.ReadAllText(DatabasePath)) : []);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The player database could not be read");
        }

        // No search can bring these players back, so the file is put aside instead of written over.
        try
        {
            File.Move(DatabasePath, $"{DatabasePath}.{DateTime.UtcNow:yyyyMMddHHmmss}.damaged");
        }
        catch (Exception e)
        {
            databaseLocked = true;
            Plugin.Log.Error(e, "The player database could not be put aside, so nothing is added to it until the next start");
        }

        return new PlayerDatabase([]);
    }

    public static void Save(PlayerDatabase database)
    {
        if (!databaseLocked)
            Write(DatabasePath, database.Players);
    }

    public static void Save(IEnumerable<Prospect> players) => Write(FilePath, players);

    private static void Write(string path, IEnumerable<Prospect> players)
    {
        try
        {
            // Written next to the old file first, so a crash cannot leave half a list.
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, SavedPlayers.Write(players));
            File.Move(temporary, path, true);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "The players could not be saved");
        }
    }
}
