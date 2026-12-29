using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Recruiter.Core;
using Recruiter.Game;
using Recruiter.Windows;

namespace Recruiter;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/recruit";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider Interop { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("Recruiter");
    private readonly PlayerSearch search;
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly ReplyInbox inbox;
    private readonly JoinTracker joins;
    private readonly AiDrafter ai;
    private readonly MainWindow mainWindow;

    public Plugin()
    {
        var config = Configuration.Load();
        var history = new ContactHistory(config.Contacts, config.Scoreboard, config.Unavailable);
        search = new PlayerSearch(config, history);
        sender = new MessageSender(config, history);
        inviter = new CompanyInviter(config, history, sender);
        inbox = new ReplyInbox(config, history);
        joins = new JoinTracker(config, history);
        ai = new AiDrafter(config, history);
        var messages = new MessagePanel(config, history, search, sender, inviter);
        var toolsWindow = new ToolsWindow(config, history, ai);
        var guide = new GuideWindow();
        mainWindow = new MainWindow(config, history, search, sender, inviter, ai, messages, toolsWindow, guide);
        windows.AddWindow(mainWindow);
        windows.AddWindow(toolsWindow);
        windows.AddWindow(guide);

        Commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open or close Recruiter.",
        });

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        Framework.Update += OnUpdate;
        Chat.ChatMessage += sender.OnChatMessage;
        Chat.ChatMessage += inbox.OnChatMessage;
        Chat.ChatMessage += joins.OnChatMessage;
        Chat.ChatMessage += inviter.OnChatMessage;
        inbox.ReplyReceived += OnReply;
        joins.Joined += OnJoined;
        ClientState.Logout += OnLogout;
    }

    public void Dispose()
    {
        ClientState.Logout -= OnLogout;
        joins.Joined -= OnJoined;
        inbox.ReplyReceived -= OnReply;
        Chat.ChatMessage -= inviter.OnChatMessage;
        Chat.ChatMessage -= joins.OnChatMessage;
        Chat.ChatMessage -= inbox.OnChatMessage;
        Chat.ChatMessage -= sender.OnChatMessage;
        Framework.Update -= OnUpdate;
        ai.Dispose();
        search.Dispose();
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        Commands.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
    }

    private void OnUpdate(IFramework framework)
    {
        // Both use the game's Player Search, so a search pauses for an invite.
        search.Hold = inviter.IsRunning;
        search.Update();
        inviter.Update(search.IsFree);

        // An invite pauses the messages, because both use the chat box. They go on once it is done.
        if (!inviter.IsRunning)
            sender.Update();
        joins.Update();
        ai.Update();
    }

    private void OnCommand(string command, string arguments) => mainWindow.Toggle();

    private static void OnJoined(string name) =>
        Chat.Print($"{name} joined your Free Company! Type {CommandName} to welcome them.", "Recruiter");

    private void OnReply(string name)
    {
        if (!mainWindow.IsOpen)
            Chat.Print($"{name} replied. Type {CommandName} to answer.", "Recruiter");
    }

    private void OnLogout(int type, int code)
    {
        search.Cancel("Search stopped: logged out.");
        inviter.Stop("Stopped: logged out.");
        sender.Stop("Stopped: logged out.");
    }
}
