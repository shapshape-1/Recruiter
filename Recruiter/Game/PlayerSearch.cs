using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;
using Recruiter.Core;
using OnlineStatus = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus;

namespace Recruiter.Game;

/// <summary>
/// Runs the game's own Player Search, once for New Adventurers and once for Returners.
/// Separate searches because the game returns at most 200 players for each.
/// </summary>
public sealed unsafe class PlayerSearch
{
    private const ushort MinLevel = 1;
    private const ushort MaxLevel = 100;

    private static readonly OnlineStatus[] Passes = [OnlineStatus.NewAdventurer, OnlineStatus.Returner];

    // Results arrive in pages of 10 with no simple "finished" flag, so a pass ends once the count stops growing.
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan NoResultsTime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan PassTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PauseBetweenPasses = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, Prospect> found = [];
    private int pass = -1;
    private bool requested;
    private int rawTotal;
    private uint lastCount;
    private DateTime startAt;
    private DateTime requestedAt;
    private DateTime lastGrowth;

    public bool IsRunning => pass >= 0;
    public string Status { get; private set; } = "Press Find players to search.";
    public List<Prospect> Results { get; private set; } = [];

    public void Start()
    {
        if (IsRunning)
            return;

        OpenGameWindow();
        found.Clear();
        rawTotal = 0;
        pass = 0;
        requested = false;
        startAt = DateTime.UtcNow.AddMilliseconds(500);
        Status = "Opening Player Search...";
    }

    public void Cancel(string reason)
    {
        if (!IsRunning)
            return;
        pass = -1;
        Status = reason;
    }

    /// <summary>Copies whatever the game's Player Search window currently holds.</summary>
    public void ImportCurrent()
    {
        if (IsRunning)
            return;
        found.Clear();
        rawTotal = 0;
        Collect();
        Finish();
    }

    public void Update()
    {
        if (!IsRunning)
            return;

        var now = DateTime.UtcNow;
        if (!requested)
        {
            if (now >= startAt)
                Request(now);
            return;
        }

        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
        {
            Cancel("Player Search is not available right now.");
            return;
        }

        var count = proxy->EntryCount;
        if (count != lastCount)
        {
            lastCount = count;
            lastGrowth = now;
        }

        var done = count > 0 ? now - lastGrowth >= SettleTime : now - requestedAt >= NoResultsTime;
        if (!done && now - requestedAt < PassTimeout)
            return;

        Collect();
        pass++;
        requested = false;
        startAt = now + PauseBetweenPasses;
        if (pass >= Passes.Length)
        {
            pass = -1;
            Finish();
        }
    }

    private void Request(DateTime now)
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
        {
            Cancel("Player Search is not available right now.");
            return;
        }

        proxy->ClearData();
        proxy->NameString = string.Empty;
        proxy->JobMask = ulong.MaxValue;
        proxy->LevelMin = MinLevel;
        proxy->LevelMax = MaxLevel;
        proxy->GrandCompanyMask = byte.MaxValue;
        proxy->LanguageMask = byte.MaxValue;
        proxy->LocationCount = 0;
        proxy->OnlineStatusMask = (ulong)Passes[pass];

        // The return value is only logged: whether players arrive is what decides the outcome.
        var accepted = proxy->RequestData();
        Plugin.Log.Debug("Player search for {Status}: RequestData returned {Accepted}", Passes[pass], accepted);

        requested = true;
        requestedAt = lastGrowth = now;
        lastCount = 0;
        Status = Passes[pass] == OnlineStatus.NewAdventurer
            ? "Searching for New Adventurers..."
            : "Searching for Returners...";
    }

    private void Collect()
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null || proxy->CharData == null)
            return;

        var worlds = Plugin.Data.GetExcelSheet<World>();
        var jobs = Plugin.Data.GetExcelSheet<ClassJob>();
        var territories = Plugin.Data.GetExcelSheet<TerritoryType>();

        foreach (ref readonly var entry in proxy->CharDataSpan)
        {
            var name = entry.NameString.Trim();
            var world = worlds.GetRowOrDefault(entry.HomeWorld)?.Name.ExtractText().Trim();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(world))
                continue;

            rawTotal++;

            // Trust each player's own status rather than the filter, so nobody else ends up in the list.
            var kind = ProspectKind.None;
            if (entry.State.HasFlag(OnlineStatus.NewAdventurer))
                kind |= ProspectKind.NewAdventurer;
            if (entry.State.HasFlag(OnlineStatus.Returner))
                kind |= ProspectKind.Returner;
            if (kind == ProspectKind.None)
                continue;

            var prospect = new Prospect(
                name,
                world,
                kind,
                jobs.GetRowOrDefault(entry.Job)?.Abbreviation.ExtractText().Trim() ?? string.Empty,
                territories.GetRowOrDefault(entry.Location)?.PlaceName.ValueNullable?.Name.ExtractText().Trim() ?? string.Empty,
                entry.FCTagString.Trim(),
                entry.State.HasFlag(OnlineStatus.Busy));
            found[prospect.Key] = prospect;
        }
    }

    private void Finish()
    {
        Results = found.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        Status = (Results.Count, rawTotal) switch
        {
            (0, 0) => "No players came back. Search in the game's Player Search window, then press Import.",
            (0, _) => $"The search returned {rawTotal} players, but none are New Adventurers or Returners.",
            _ => $"Found {Results.Count} new or returning players.",
        };
    }

    private static void OpenGameWindow()
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Search);
        if (agent != null && agent->IsAgentActive())
            return;

        // The same entry as Social > Player Search in the main menu.
        var command = Plugin.Data.GetExcelSheet<MainCommand>(ClientLanguage.English)
            .FirstOrDefault(row => row.Name.ExtractText() == "Player Search");
        if (command.RowId != 0)
            UIModule.Instance()->ExecuteMainCommand(command.RowId);
        else if (agent != null)
            agent->Show();
    }
}
