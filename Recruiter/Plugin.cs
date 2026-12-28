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
    private readonly MainWindow mainWindow;

    public Plugin()
    {
        var config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        var history = new ContactHistory(config.Contacts);
        sender = new MessageSender(config, history);
        inviter = new CompanyInviter(config, history, sender);
        mainWindow = new MainWindow(config, history, search, sender, inviter);
        windows.AddWindow(mainWindow);

        Commands.AddHandler(CommandName, new CommandInfo((_, _) => mainWindow.Toggle())
        {
            HelpMessage = "Open or close Recruiter.",
        });

        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        Framework.Update += OnUpdate;
        Chat.ChatMessage += sender.OnChatMessage;
        ClientState.Logout += OnLogout;
    }

    public void Dispose()
    {
        ClientState.Logout -= OnLogout;
        Chat.ChatMessage -= sender.OnChatMessage;
        Framework.Update -= OnUpdate;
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
    }

    private void OnLogout(int type, int code)
    {
        search.Cancel("Search stopped: logged out.");
        inviter.Stop("Stopped: logged out.");
        sender.Stop("Stopped: logged out.");
    }
}
