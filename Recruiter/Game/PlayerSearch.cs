using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Recruiter.Core;
using OnlineStatus = FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyCommonList.CharacterData.OnlineStatus;

namespace Recruiter.Game;

public enum SearchMode
{
    /// <summary>One search of every zone, which replaces the list.</summary>
    NewList,

    /// <summary>The same search, added to the list.</summary>
    Refresh,

    /// <summary>The same search and then every location one by one, added to the list. Takes longer.</summary>
    Deep,
}

/// <summary>
/// Runs the game's own Player Search in every zone for New Adventurers and Returners.
/// <see cref="SearchPlan"/> splits it into smaller searches when there are too many players for one.
/// </summary>
public sealed unsafe class PlayerSearch : IDisposable
{
    private static readonly TimeSpan SettleTime = SearchPace.Settle;
    private static readonly TimeSpan NoResultsTime = SearchPace.Longest;
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PauseBetweenSearches = TimeSpan.FromSeconds(1.5);

    // After a search that was cut short, players not found again still count as online for this long.
    private static readonly TimeSpan StaleTime = TimeSpan.FromHours(1);

    private readonly Configuration config;
    private readonly ContactHistory history;
    private readonly Dictionary<string, Prospect> found = [];
    private List<Prospect> previous = [];
    private SearchPlan? plan;
    private SearchPace pace = new();
    private readonly SearchSignal signal = new();
    private DateTime startedAt;
    private bool requested;
    private bool held;
    private bool watching;

    // A name from an earlier search would hide everyone else.
    private bool nameLeft;
    private bool forgetting;

    // Once for each search, so a box that will not empty can never hold it up.
    private bool forgot;

    // Whether anyone came back from the search without a name, which has no other filters either.
    private bool forgetAnswered;

    // The list before a new one was started, put back when the search finds nobody.
    private List<Prospect> replaced = [];
    private SearchMode mode;
    private int rawTotal;

    // How many the searches of everywhere at once found, to tell how many of them the areas added.
    private int foundEverywhere;
    private ProspectKind kindsEverywhere;
    private uint lastCount;
    private DateTime startAt;
    private DateTime requestedAt;
    private DateTime lastGrowth;

    public bool IsRunning => plan != null;

    /// <summary>Set while an invite needs the game's Player Search. The search then stops after its current step.</summary>
    public bool Hold { get; set; }

    /// <summary>True when an invite can use the game's Player Search.</summary>
    public bool IsFree => plan == null || held;
    public int FoundCount => found.Count;

    /// <summary>How far the search is, from 0 to 1. Moves a little while the game is still answering.</summary>
    public float Progress
    {
        get
        {
            if (plan == null)
                return 0;
            var elapsed = (DateTime.UtcNow - requestedAt) / pace.Expected;
            return (float)(plan.Progress + (requested ? plan.CurrentShare * Math.Min(1, elapsed) : 0));
        }
    }

    public string Status { get; private set; } = "Press Find players to search.";
    public List<Prospect> Results { get; private set; } = PlayerStore.Load();

    /// <summary>Everyone ever found, also after a new list was started.</summary>
    public PlayerDatabase Database { get; } = PlayerStore.LoadDatabase();

    public PlayerSearch(Configuration config, ContactHistory history)
    {
        this.config = config;
        this.history = history;

        // Lists from before there was a database.
        Remember(Results);
        if (Results.Count > 0)
            Status = $"{Results.Count} players on your saved list. Press Refresh to add more.";
    }

    /// <summary>Makes sure someone is in the database, also when no search ever found them.</summary>
    public void Keep(Prospect player) => Remember([player]);

    /// <summary>Marks everyone in the database who cannot join as do not contact, and unmarks whoever can again.</summary>
    public void BlockUnavailable()
    {
        if (!Plugin.PlayerState.IsLoaded)
            return;
        var homeWorld = Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText().Trim() ?? string.Empty;
        if (history.BlockUnavailable(Database.Players, homeWorld) > 0)
            config.Save();
    }

    private void Remember(IEnumerable<Prospect> players)
    {
        if (Database.Add(players))
            PlayerStore.Save(Database);
    }

    public void Start(SearchMode searchMode)
    {
        if (IsRunning)
            return;

        mode = searchMode;
        replaced = mode == SearchMode.NewList ? Results : [];
        OpenGameWindow();
        watching = false;
        nameLeft |= HasName();
        forgetting = forgot = forgetAnswered = false;

        previous = mode == SearchMode.NewList ? [] : Results;
        found.Clear();
        ShowResults(DateTime.MinValue);
        rawTotal = foundEverywhere = 0;
        kindsEverywhere = ProspectKind.None;
        plan = new SearchPlan(mode == SearchMode.Deep ? Areas() : null);
        pace = new SearchPace();
        requested = held = false;
        startedAt = DateTime.UtcNow;
        startAt = startedAt.AddMilliseconds(500);
        Status = "Opening Player Search...";
    }

    public void Dispose() => signal.Dispose();

    /// <summary>Ends the search early and keeps the players found so far.</summary>
    public void Cancel(string reason)
    {
        if (!IsRunning)
            return;
        plan = null;
        forgetting = false;
        ForgetFilters();
        if (Results.Count == 0)
            Results = replaced;
        Status = reason;
        PlayerStore.Save(Results);
        Remember(found.Values);
        BlockUnavailable();
    }

    /// <summary>After an empty search, takes over whatever the user finds in the game's own window.</summary>
    private void WatchGameWindow()
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
            return;

        var now = DateTime.UtcNow;
        if (proxy->EntryCount != lastCount)
        {
            lastCount = proxy->EntryCount;
            lastGrowth = now;
        }

        if (lastCount == 0 || now - lastGrowth < SettleTime)
            return;
        watching = false;
        Collect();
        Finish(true);
    }

    public void Update()
    {
        if (plan == null)
        {
            if (watching)
                WatchGameWindow();
            return;
        }

        var now = DateTime.UtcNow;
        if (!requested)
        {
            if (Hold && !forgetting)
            {
                if (now < startAt)
                    return;
                if (!held)
                    ForgetFilters();
                held = true;
                Status = "Paused for your invite. The search goes on by itself after it.";
                return;
            }

            if (held)
            {
                // The invite looked someone up by name, and that name would hide everyone else.
                held = false;
                nameLeft = true;
                forgot = false;
                startAt = now + PauseBetweenSearches;
            }

            if (now < startAt)
                return;
            if (!forgetting && ClearWindow())
                nameLeft = true;
            if (nameLeft && !forgot)
                ForgetName(now);
            else if (plan.Current is { } step)
                Request(step, now);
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
            if (lastCount == 0)
                pace.Answered(now - requestedAt);
            lastCount = count;
            lastGrowth = now;
        }

        var done = pace.IsDone((int)count, now - requestedAt, now - lastGrowth, now - signal.At);
        if (!done && now - requestedAt < SearchTimeout)
            return;

        Plugin.Log.Debug("Player search ended after {Time:0.0} s with {Count}, signal: {Signal}", (now - requestedAt).TotalSeconds, count, signal.At != null);
        if (pace.ShouldRetry((int)count, signal.At != null))
        {
            requested = false;
            startAt = now + pace.Pause;
            return;
        }

        var kinds = Collect();
        var allKinds = true;
        if (plan.Current is { IsTrial: true })
        {
            // A full answer may hold only one kind, just because there was no room for the other.
            allKinds = count >= SearchPlan.GameLimit || (kinds & kindsEverywhere) == kindsEverywhere;
            Plugin.Log.Information("Player search for both kinds at once: {Count} returned, {Result}", count, count > 0 && allKinds ? "works" : "searching them one by one");
        }
        else if (plan.Current?.Area == null)
        {
            foundEverywhere = found.Count;
            kindsEverywhere |= kinds;
        }

        plan.Complete((int)count, !done, allKinds, OthersSeen(plan.Current));
        requested = false;
        startAt = now + pace.Pause;
        ShowResults(DateTime.MinValue);
        if (plan.Current != null)
            return;

        // The game can hold on to a name that is no longer visible anywhere, and then nobody ever matches.
        if (rawTotal == 0 && !forgot)
        {
            Plugin.Log.Warning("Player search returned nobody. Clearing the last name and trying once more");
            nameLeft = true;
            plan = new SearchPlan(mode == SearchMode.Deep ? Areas() : null);
            return;
        }

        var incomplete = plan.Incomplete;
        plan = null;
        ForgetFilters();
        Finish(incomplete);
        if (rawTotal == 0)
        {
            watching = true;
            lastCount = 0;
        }

        if (incomplete)
            Status += " There may be more people, because the game limits how many it shows. Press Refresh to look again.";
    }

    /// <summary>Otherwise the game's next search, such as the one for an invite, might only look where the last one did.</summary>
    private static void ForgetFilters()
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
            return;
        proxy->LocationCount = 0;
        proxy->JobMask = ulong.MaxValue;
        proxy->LevelMin = 1;
        proxy->LevelMax = SearchPlan.MaxLevel;
    }

    private static bool HasName()
    {
        var proxy = InfoProxySearch.Instance();
        return proxy != null && proxy->NameString.Trim('\0', ' ').Length > 0;
    }

    /// <summary>Runs one search without a name and waits for it to end, so its players do not mix with the next ones.</summary>
    private void ForgetName(DateTime now)
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
        {
            Cancel("Player Search is not available right now.");
            return;
        }

        if (!forgetting)
        {
            proxy->ClearData();
            proxy->NameString = string.Empty;
            GameChat.Send(NameSearch.Forget);
            forgetting = true;
            requestedAt = lastGrowth = now;
            lastCount = 0;
            Status = "Clearing the name left in Player Search...";
            return;
        }

        if (proxy->EntryCount != lastCount)
        {
            lastCount = proxy->EntryCount;
            lastGrowth = now;
        }

        var done = lastCount > 0 ? now - lastGrowth >= SettleTime : now - requestedAt >= NoResultsTime;
        if (!done && now - requestedAt < SearchTimeout)
            return;

        // Without an answer the game may still have the old name, so the next search has to clear it again.
        forgetAnswered = lastCount > 0;
        nameLeft = !forgetAnswered;
        forgetting = false;
        forgot = true;
        Plugin.Log.Information("Player search without a name: {Count} returned", lastCount);
        startAt = now + PauseBetweenSearches;
    }

    /// <summary>Empties the text boxes of the game's Player Search window.</summary>
    /// <returns>True when there was something in them.</returns>
    private static bool ClearWindow()
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Search);
        if (agent == null || !agent->IsAgentActive())
            return false;
        var window = RaptureAtkUnitManager.Instance()->GetAddonById((ushort)agent->GetAddonId());
        if (window == null || !window->IsReady)
            return false;

        var cleared = false;
        foreach (var node in window->UldManager.Nodes)
        {
            var box = node.Value == null ? null : node.Value->GetAsAtkComponentTextInput();
            if (box == null || !box->HasEvaluatedText())
                continue;
            box->SetText(string.Empty);
            cleared = true;
        }

        return cleared;
    }

    private void Request(SearchStep step, DateTime now)
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null)
        {
            Cancel("Player Search is not available right now.");
            return;
        }

        signal.Listen(proxy);
        proxy->ClearData();
        proxy->NameString = string.Empty;
        proxy->JobMask = step.Jobs;
        proxy->LevelMin = (ushort)step.MinLevel;
        proxy->LevelMax = (ushort)step.MaxLevel;
        proxy->GrandCompanyMask = byte.MaxValue;
        proxy->LanguageMask = byte.MaxValue;
        // No location filter means every zone.
        proxy->LocationCount = 0;
        if (step.Area is { } area)
        {
            var zones = Math.Min(area.Zones.Count, proxy->LocationIDs.Length);
            for (var i = 0; i < zones; i++)
                proxy->LocationIDs[i] = area.Zones[i].Place;
            proxy->LocationCount = (byte)zones;
        }

        proxy->OnlineStatusMask = (step.Kind.HasFlag(ProspectKind.NewAdventurer) ? (ulong)OnlineStatus.NewAdventurer : 0)
            | (step.Kind.HasFlag(ProspectKind.Returner) ? (ulong)OnlineStatus.Returner : 0);

        // The return value is only logged: whether players arrive is what decides the outcome.
        var accepted = proxy->RequestData();
        signal.Reset();
        Plugin.Log.Debug("Player search {Step}: RequestData returned {Accepted}", step, accepted);

        requested = true;
        requestedAt = lastGrowth = now;
        lastCount = 0;
        var who = step.Kind switch
        {
            ProspectKind.NewAdventurer => "New Adventurers",
            ProspectKind.Returner => "Returners",
            _ => "New Adventurers and Returners",
        };
        Status = $"Searching {step.Place} for {who}, level {step.MinLevel}-{step.MaxLevel}... {found.Count} found so far.";
    }

    /// <summary>The locations in the game's own Player Search window, each with all of its zones.</summary>
    private static List<SearchArea> Areas() =>
        Plugin.Data.GetExcelSheet<PlayerSearchSubLocation>()
            .Where(row => row.PlaceName.RowId != 0)
            .GroupBy(row => row.Location.RowId)
            .OrderBy(zones => zones.First().Location.ValueNullable?.SortKey ?? 0)
            .Select(zones => new SearchArea(
                zones.First().Location.ValueNullable?.Name.ExtractText() ?? string.Empty,
                zones.Select(row => new SearchZone(row.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty, (ushort)row.PlaceName.RowId)).ToList()))
            .ToList();

    /// <returns>The kinds of players that were in the results.</returns>
    private ProspectKind Collect()
    {
        var kinds = ProspectKind.None;
        var proxy = InfoProxySearch.Instance();
        if (proxy == null || proxy->CharData == null)
            return kinds;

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
            kinds |= kind;

            var prospect = new Prospect(
                name,
                world,
                kind,
                jobs.GetRowOrDefault(entry.Job)?.Abbreviation.ExtractText().Trim() ?? string.Empty,
                territories.GetRowOrDefault(entry.Location)?.PlaceName.ValueNullable?.Name.ExtractText().Trim() ?? string.Empty,
                entry.FCTagString.Trim(),
                entry.State.HasFlag(OnlineStatus.AwayFromKeyboard) ? PlayerActivity.Afk
                : entry.State.HasFlag(OnlineStatus.Busy) ? PlayerActivity.Busy
                : PlayerActivity.Online)
            {
                IsTrial = entry.State.HasFlag(OnlineStatus.TrialAdventurer),
                LastSeenUtc = DateTime.UtcNow,
                SharesLanguage = ((int)entry.Languages & (1 << (int)Plugin.ClientState.ClientLanguage)) != 0,
            };
            found[prospect.Key] = prospect;
        }

        return kinds;
    }

    /// <summary>Whether someone in the results is in a zone of the search other than the first.</summary>
    private static bool OthersSeen(SearchStep? step)
    {
        var proxy = InfoProxySearch.Instance();
        if (step?.Area is not { Zones: { Count: > 1 } zones } || proxy == null || proxy->CharData == null)
            return false;

        var territories = Plugin.Data.GetExcelSheet<TerritoryType>();
        foreach (ref readonly var entry in proxy->CharDataSpan)
        {
            if (territories.GetRowOrDefault(entry.Location) is not { } territory)
                continue;

            // A zone here can be one place, or a whole region such as the rest of La Noscea.
            string?[] names =
            [
                territory.PlaceName.ValueNullable?.Name.ExtractText(), territory.PlaceNameZone.ValueNullable?.Name.ExtractText(),
                territory.PlaceNameRegion.ValueNullable?.Name.ExtractText(),
            ];
            if (!names.Contains(zones[0].Name) && zones.Any(zone => names.Contains(zone.Name)))
                return true;
        }

        return false;
    }

    private void ShowResults(DateTime offlineBefore) => Results = ProspectList.Merge(previous, found, offlineBefore);

    private void Finish(bool incomplete)
    {
        // A search that returned nobody has failed, and a cut-off one proves nothing about who is offline.
        var now = DateTime.UtcNow;
        ShowResults(incomplete || rawTotal == 0 ? now - StaleTime : now);
        Results = SavedPlayers.DropOld(Results, now);
        if (Results.Count == 0 && rawTotal == 0)
            Results = replaced;
        PlayerStore.Save(Results);
        Remember(found.Values);
        BlockUnavailable();
        var known = previous.Select(p => p.Key).ToHashSet();
        var added = found.Keys.Count(k => !known.Contains(k));
        var zones = found.Values.Select(p => p.Location).Where(l => l.Length > 0).Distinct().Count();
        var missed = found.Count - foundEverywhere;
        if (mode == SearchMode.Deep && found.Count > 0)
        {
            DeepSearchResult.Add(config.DeepSearches, new DeepSearchResult { Utc = now, Found = found.Count, Missed = missed, Added = added });
            config.Save();
        }

        Status = (found.Count, rawTotal) switch
        {
            (0, 0) when forgetAnswered => "The game's search works, but it showed no new or returning players, even after a second try. Your list stays as it was.",
            (0, 0) when Results.Count > 0 => $"The game did not answer, so your list of {Results.Count} players stays as it was, even after a second try. Wait a few minutes, then try again.",
            (0, 0) => "Nobody was found. Try again, or press Search in the game's own Player Search window and they show up here.",
            (0, _) => $"No new or returning players are online right now. Try again later.",
            _ when mode == SearchMode.Deep => (missed == 0
                ? $"Deep search found nobody extra: the quick search already found all {found.Count}."
                : $"Deep search found {missed} extra: the quick search missed {missed} of {found.Count} people.")
                + $" {added} new on your list, {Results.Count} in total. Took {(int)(now - startedAt).TotalSeconds} seconds.",
            _ when mode == SearchMode.Refresh => $"Added {added} new players. {Results.Count} on your list, {found.Count} online now in {zones} zones.",
            _ => $"Found {Results.Count} new or returning players in {zones} zones.",
        };
        Plugin.Log.Information("Player search ({Mode}): {Found} found, {Missed} only by area, {Added} new", mode, found.Count, missed, added);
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
