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
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("Recruiter");
    private readonly PlayerSearch search = new();
    private readonly MessageSender sender;
    private readonly CompanyInviter inviter;
    private readonly ReplyInbox inbox;
    private readonly JoinTracker joins;
    private readonly NextUpPanel nextUp;
    private readonly WorkflowPanel workflow;
    private readonly AiDrafter ai;
    private readonly MainWindow mainWindow;
    private readonly MiniWindow miniWindow;

    public Plugin()
    {
        var config = Configuration.Load();
        var history = new ContactHistory(config.Contacts, config.Scoreboard);
        sender = new MessageSender(config, history);
        inviter = new CompanyInviter(config, history, sender);
        inbox = new ReplyInbox(config, history);
        joins = new JoinTracker(config, history);
        nextUp = new NextUpPanel(config, history, search, sender, inviter);
        ai = new AiDrafter(config, history);
        workflow = new WorkflowPanel(config, history, nextUp, sender, inviter, ai);
        var toolsWindow = new ToolsWindow(config, history, ai);
        miniWindow = new MiniWindow(config, history, nextUp, sender, inviter, () => mainWindow!.IsOpen = true);
        mainWindow = new MainWindow(config, history, search, sender, inviter, joins, nextUp, workflow, miniWindow, toolsWindow);
        windows.AddWindow(mainWindow);
        windows.AddWindow(miniWindow);
        windows.AddWindow(toolsWindow);

        Commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open or close Recruiter. \"/recruit mini\" does the same for the small window.",
        });

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        Framework.Update += OnUpdate;
        Chat.ChatMessage += sender.OnChatMessage;
        Chat.ChatMessage += inbox.OnChatMessage;
        Chat.ChatMessage += joins.OnChatMessage;
        inbox.ReplyReceived += OnReply;
        joins.Joined += OnJoined;
        nextUp.ReadRequested += mainWindow.ShowPlayer;
        workflow.AddStepRequested += mainWindow.AddStep;
        ClientState.Logout += OnLogout;
    }

    public void Dispose()
    {
        ClientState.Logout -= OnLogout;
        workflow.AddStepRequested -= mainWindow.AddStep;
        nextUp.ReadRequested -= mainWindow.ShowPlayer;
        joins.Joined -= OnJoined;
        inbox.ReplyReceived -= OnReply;
        Chat.ChatMessage -= joins.OnChatMessage;
        Chat.ChatMessage -= inbox.OnChatMessage;
        Chat.ChatMessage -= sender.OnChatMessage;
        Framework.Update -= OnUpdate;
        ai.Dispose();
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        Commands.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
    }

    private void OnUpdate(IFramework framework)
    {
        search.Update();
        inviter.Update();
        sender.Update();
        joins.Update();
        ai.Update();
    }

    private void OnCommand(string command, string arguments)
    {
        if (arguments.Trim().Equals("mini", StringComparison.OrdinalIgnoreCase))
            miniWindow.Toggle();
        else
            mainWindow.Toggle();
    }

    private static void OnJoined(string name) =>
        Chat.Print($"{name} joined your Free Company! Type {CommandName} to welcome them.", "Recruiter");

    private void OnReply(string name)
    {
        if (!mainWindow.IsOpen && !miniWindow.IsOpen)
            Chat.Print($"{name} replied. Type {CommandName} to answer.", "Recruiter");
    }

    private void OnLogout(int type, int code)
    {
        search.Cancel("Search stopped: logged out.");
        inviter.Stop("Stopped: logged out.");
        sender.Stop("Stopped: logged out.");
    }
}
