using System;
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
        Searching,
        WaitingForMenu,
        WaitingForPrompt,
    }

    // Rows of the game's Addon text sheet, so labels match in the player's own language.
    private const uint InviteLabelRow = 2802;
    private const uint InvitePromptRow = 2872;

    private const uint PlayerListNode = 14;
    private const int MenuHeaderValues = 8;

    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan MenuTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1.5);

    private Step step;
    private Prospect? player;
    private string followUp = string.Empty;
    private ulong contentId;
    private uint lastCount;
    private DateTime lastChange;
    private DateTime deadline;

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

        var proxy = InfoProxySearch.Instance();
        if (proxy == null || Visible("SelectYesno") != null)
        {
            Status = "Close any open Yes/No prompt and try again.";
            return;
        }

        player = target;
        contentId = 0;
        lastCount = 0;
        proxy->ClearData();
        GameChat.Send(NameSearch.Command(target.Name));
        Go(Step.Searching, SearchTimeout, $"Looking up {target.Name}...");
    }

    public void ClearStatus() => Status = string.Empty;

    public void Stop(string reason)
    {
        if (!IsRunning)
            return;
        step = Step.Idle;
        player = null;
        Status = reason;
    }

    public void Update()
    {
        if (!IsRunning || player == null)
            return;

        if (DateTime.UtcNow >= deadline)
        {
            Stop(step switch
            {
                Step.Searching => $"{player.Name} was not found in Player Search. They may be offline.",
                Step.WaitingForMenu => $"The menu for {player.Name} did not open. No invite was sent.",
                _ => $"The invite prompt for {player.Name} did not appear. No invite was sent.",
            });
            return;
        }

        switch (step)
        {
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

        var label = AddonText(InviteLabelRow);
        var values = menu->AtkValuesSpan;
        var count = values.Length > MenuHeaderValues ? (int)values[0].UInt : 0;
        for (var i = 0; i < count && MenuHeaderValues + i < values.Length; i++)
        {
            if (label.Length == 0 || values[MenuHeaderValues + i].GetValueAsString() != label)
                continue;

            // After the labels comes one "disabled" flag for each entry.
            var flag = MenuHeaderValues + count + i;
            if (flag < values.Length && values[flag].Int != 0)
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

        Stop($"The game does not offer a Free Company invite for {target.Name}. Check that your rank can invite and that they are not in a Free Company.");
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
