using System;
using System.Collections.Generic;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Recruiter.Core;

namespace Recruiter.Game;

/// <summary>
/// Sends a Free Company invite the way a person would: find the player in Player Search, open their menu,
/// choose "Invite to Company" and answer Yes. The game has no text command for this. Every step checks that it
/// is still about the same player, and anything unexpected stops without inviting.
/// </summary>
public sealed unsafe class CompanyInviter(Configuration config, ContactHistory history, MessageSender sender)
{
    private enum Step
    {
        Idle,
        WaitingForSearch,
        Searching,
        WaitingForMenu,
        WaitingForPrompt,
    }

    // Rows of the game's Addon text sheet, so labels match in the player's own language.
    private const uint InviteLabelRow = 2802;
    private const uint InvitePromptRow = 2872;

    private const uint PlayerListNode = 14;
    private const int MenuHeaderValues = 8;

    // Longer than one step of a player search can take.
    private static readonly TimeSpan PauseTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan MenuTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(5);

    // The menu can be on screen a moment before all of its entries are.
    private static readonly TimeSpan MenuFillTime = TimeSpan.FromSeconds(1.5);

    // How long the user has to finish an invite by hand and still get the instructions sent.
    private static readonly TimeSpan ByHandTime = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1.5);

    private Step step;
    private Prospect? player;
    private string followUp = string.Empty;
    private ulong contentId;
    private uint lastCount;
    private DateTime lastChange;
    private DateTime deadline;
    private DateTime? menuSeen;
    private Prospect? byHand;
    private DateTime byHandUntil;
    private string confirmed = string.Empty;
    private DateTime confirmedAt;
    private string byHandFollowUp = string.Empty;

    public bool IsRunning => step != Step.Idle;
    public string Status { get; private set; } = string.Empty;

    public void Start(Prospect target)
    {
        if (IsRunning)
            return;

        Status = string.Empty;
        if (Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas])
        {
            Status = "Invites cannot be sent during a duty or while changing areas.";
            return;
        }

        if (history.IsDoNotContact(target.Key))
        {
            Status = $"{target.Name} is marked do not contact.";
            return;
        }

        if (target.IsTrial)
        {
            Status = $"{target.Name} is on a free trial, so the game does not let them join a Free Company.";
            return;
        }

        if (target.World != Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText())
        {
            Status = $"{target.Name} is from {target.World}. Only players from your home world can join your Free Company.";
            return;
        }

        // Check the instructions first, so nobody is invited without them.
        if (!MessageSender.TryPrepare(target, config.InviteMessage, out followUp, out var error))
        {
            Status = $"Invite message: {error}";
            return;
        }

        if (Visible("SelectYesno") != null)
        {
            Status = "The game is asking you a Yes/No question. Answer it first, then try again.";
            return;
        }

        player = target;
        menuSeen = null;
        byHand = null;
        contentId = 0;
        lastCount = 0;
        Go(Step.WaitingForSearch, PauseTimeout, $"Inviting {target.Name} as soon as the player search pauses...");
    }

    private void LookUp(Prospect target)
    {
        // Waiting for the search can take a while, so this may have changed.
        var proxy = InfoProxySearch.Instance();
        if (proxy == null || Visible("SelectYesno") != null || Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BetweenAreas])
        {
            Stop($"The game is busy, so {target.Name} was not invited. Try again in a moment.");
            return;
        }

        if (history.IsDoNotContact(target.Key))
        {
            Stop($"{target.Name} is marked do not contact.");
            return;
        }

        proxy->ClearData();
        GameChat.Send(NameSearch.Command(target.Name));
        Go(Step.Searching, SearchTimeout, $"Looking up {target.Name}...");
    }

    /// <summary>Takes the last result off the screen. While an invite is running, its progress stays.</summary>
    public void ClearStatus()
    {
        if (!IsRunning)
            Status = string.Empty;
    }

    public void Stop(string reason)
    {
        if (!IsRunning)
            return;
        step = Step.Idle;
        player = null;
        Status = reason;
    }

    /// <param name="searchIsFree">Whether the game's Player Search can be used now.</param>
    public void Update(bool searchIsFree)
    {
        if (!IsRunning || player == null)
            return;

        if (DateTime.UtcNow >= deadline)
        {
            // Not for someone who was not found: there is nobody to right-click.
            if (step is not (Step.Searching or Step.WaitingForSearch))
                WaitForHand(player);
            Stop(step switch
            {
                Step.WaitingForSearch => $"The player search did not pause in time. {player.Name} was not invited.",
                Step.Searching => $"{player.Name} was not found. They may be offline. No invite was sent.",
                Step.WaitingForMenu => $"The menu for {player.Name} did not open. No invite was sent.",
                _ => $"The invite prompt for {player.Name} did not appear. No invite was sent.",
            });
            return;
        }

        switch (step)
        {
            case Step.WaitingForSearch:
                if (searchIsFree)
                    LookUp(player);
                break;
            case Step.Searching:
                FindPlayer(player);
                break;
            case Step.WaitingForMenu:
                ChooseInvite(player);
                break;
            case Step.WaitingForPrompt:
                Confirm(player);
                break;
        }
    }

    private void Go(Step next, TimeSpan timeout, string status)
    {
        step = next;
        lastChange = DateTime.UtcNow;
        deadline = lastChange + timeout;
        Status = status;
    }

    private void FindPlayer(Prospect target)
    {
        var proxy = InfoProxySearch.Instance();
        if (proxy == null || proxy->CharData == null)
            return;

        // Results arrive in pages, and rows move until the last one is in.
        if (proxy->EntryCount != lastCount)
        {
            lastCount = proxy->EntryCount;
            lastChange = DateTime.UtcNow;
        }

        if (lastCount == 0 || DateTime.UtcNow - lastChange < SettleTime)
            return;

        var homeWorld = Plugin.PlayerState.HomeWorld.RowId;
        var entries = proxy->CharDataSpan;
        for (var i = 0; i < entries.Length; i++)
        {
            if (entries[i].HomeWorld != homeWorld || entries[i].NameString.Trim() != target.Name)
                continue;

            contentId = entries[i].ContentId;
            var opened = OpenRowMenu(i, entries.Length);
            Go(Step.WaitingForMenu, MenuTimeout, opened
                ? $"Opening the menu for {target.Name}..."
                : $"Right-click {target.Name} in the Player Search window to continue.");
            return;
        }
    }

    private void ChooseInvite(Prospect target)
    {
        var menu = Visible("ContextMenu");
        var agent = AgentContext.Instance();
        if (menu == null || agent == null)
            return;

        if (contentId == 0 || agent->TargetContentId != contentId)
        {
            Stop($"A different player's menu was open. {target.Name} was not invited.");
            return;
        }

        menuSeen ??= DateTime.UtcNow;
        var label = AddonText(InviteLabelRow);
        var entries = new List<string>();
        var isOff = false;
        var values = menu->AtkValuesSpan;
        var count = values.Length > MenuHeaderValues ? (int)values[0].UInt : 0;
        for (var i = 0; i < count && MenuHeaderValues + i < values.Length; i++)
        {
            var entry = values[MenuHeaderValues + i].GetValueAsString() ?? string.Empty;
            entries.Add(entry);
            if (!InvitePrompt.IsLabel(entry, label))
                continue;

            // After the labels comes one "disabled" flag for each entry. Entries from other plugins can leave
            // something else in its place, which says nothing.
            var flag = MenuHeaderValues + count + i;
            isOff = flag < values.Length && values[flag].Type switch
            {
                AtkValueType.Bool => values[flag].Byte != 0,
                AtkValueType.Int or AtkValueType.UInt => values[flag].Int != 0,
                _ => false,
            };
            if (isOff)
                break;

            var args = stackalloc AtkValue[5];
            for (var j = 0; j < 5; j++)
            {
                args[j] = default;
                args[j].SetInt(j == 1 ? i : 0);
            }

            Go(Step.WaitingForPrompt, PromptTimeout, $"Inviting {target.Name}...");
            menu->FireCallback(5, args, true);
            return;
        }

        if (DateTime.UtcNow - menuSeen < MenuFillTime)
            return;

        // Only the game's own words, so there is nothing private in it.
        Plugin.Log.Warning("No usable \"{Label}\" in the menu (greyed out: {IsOff}). Entries: {Entries}", label, isOff, string.Join(" | ", entries));
        WaitForHand(target);
        Stop(isOff
            ? $"\"{label}\" is greyed out for {target.Name}. They may be in a Free Company already, or your rank cannot invite."
            : $"I could not find \"{label}\" in the menu. Invite {target.Name} by hand and I will do the rest. Menu: {string.Join(", ", entries)}");
    }

    private void WaitForHand(Prospect target)
    {
        byHand = target;
        byHandFollowUp = followUp;
        byHandUntil = DateTime.UtcNow + ByHandTime;
    }

    /// <summary>
    /// Marks players the user invited without the plugin. The instructions only follow when the user asked for the
    /// invite here first and the plugin could not finish it.
    /// </summary>
    public void OnChatMessage(IHandleableChatMessage message)
    {
        // Lines from the game have no sender, so no player can fake one.
        if (message.Sender.TextValue.Length > 0 || InvitePrompt.InvitedName(message.Message.TextValue) is not { } name)
            return;

        // The plugin's own invites are handled where it confirms them.
        if (confirmed == name && DateTime.UtcNow - confirmedAt < PromptTimeout)
            return;

        var target = byHand is { } asked && asked.Name == name && DateTime.UtcNow < byHandUntil ? asked : null;
        var key = target?.Key ?? $"{name}@{Plugin.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText()}";
        if (target == null && !history.WasContacted(key))
            return;
        history.Record(key, ContactStatus.Invited, string.Empty, DateTime.UtcNow);
        config.Save();
        if (target == null)
            return;
        byHand = null;
        if (player?.Key == key)
            Stop(string.Empty);
        Status = $"Invited {name}.";
        sender.SendFollowUp(target, byHandFollowUp);
    }

    private void Confirm(Prospect target)
    {
        var addon = Visible("SelectYesno");
        if (addon == null)
            return;

        var dialog = (AddonSelectYesno*)addon;
        if (dialog->PromptText == null || dialog->YesButton == null)
            return;
        var prompt = dialog->PromptText->NodeText.AsReadOnlySeString().ExtractText();
        if (prompt.Length == 0)
            return;

        if (!InvitePrompt.Matches(prompt, AddonText(InvitePromptRow), target.Name))
        {
            Plugin.Log.Warning("Unexpected prompt while inviting: {Prompt}", prompt);
            Stop("The game asked something unexpected, so nothing was confirmed. Answer the prompt yourself.");
            return;
        }

        if (!dialog->YesButton->IsEnabled)
            return;

        (confirmed, confirmedAt) = (target.Name, DateTime.UtcNow);
        addon->FireCallbackInt(0);
        history.Record(target.Key, ContactStatus.Invited, string.Empty, DateTime.UtcNow);
        config.Save();
        Stop($"Invited {target.Name}.");
        sender.SendFollowUp(target, followUp);
    }

    /// <summary>Right-clicks a row in the Player Search window.</summary>
    private static bool OpenRowMenu(int index, int count)
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Search);
        if (agent == null || !agent->IsAgentActive())
            return false;
        var window = RaptureAtkUnitManager.Instance()->GetAddonById((ushort)agent->GetAddonId());
        if (window == null || !window->IsVisible || !window->IsReady)
            return false;

        var node = window->GetNodeById(PlayerListNode);
        var list = node == null ? null : node->GetAsAtkComponentList();
        if (list == null || list->GetItemCount() != count)
            return false;
        var row = list->GetItemRenderer(index);
        if (row == null)
            return false;

        for (var e = node->AtkEventManager.Event; e != null; e = e->NextEvent)
        {
            if (e->State.EventType != AtkEventType.ListItemClick || e->Listener != (AtkEventListener*)window)
                continue;

            var click = *e;
            AtkEventData data = default;
            data.ListItemData.ListItemRenderer = row;
            data.ListItemData.SelectedIndex = index;
            data.ListItemData.HoveredItemIndex3 = (short)index;
            data.ListItemData.MouseButtonId = 1;
            window->ReceiveEvent(AtkEventType.ListItemClick, (int)e->Param, &click, &data);
            return true;
        }

        return false;
    }

    private static AtkUnitBase* Visible(string name)
    {
        var addon = Plugin.GameGui.GetAddonByName<AtkUnitBase>(name);
        return addon != null && addon->IsVisible && addon->IsReady ? addon : null;
    }

    private static string AddonText(uint row) =>
        Plugin.Data.GetExcelSheet<Addon>().GetRowOrDefault(row)?.Text.ExtractText() ?? string.Empty;
}
