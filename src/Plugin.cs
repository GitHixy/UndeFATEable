using System;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using UndeFATEable.Engine;
using UndeFATEable.Models;
using UndeFATEable.Services;
using UndeFATEable.Windows;

namespace UndeFATEable;

public sealed class Plugin : IDalamudPlugin
{
    public const string InternalName = "UndeFATEable";
    private const string Command = "/undefateable", ShortCommand = "/uf";

    [PluginService] public static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] public static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] public static IClientState ClientState { get; private set; } = null!;
    [PluginService] public static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] public static IDataManager DataManager { get; private set; } = null!;
    [PluginService] public static IPluginLog DalamudLog { get; private set; } = null!;
    [PluginService] public static ICondition Condition { get; private set; } = null!;
    [PluginService] public static IFramework Framework { get; private set; } = null!;
    [PluginService] public static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] public static IPartyList PartyList { get; private set; } = null!;
    [PluginService] public static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] public static IKeyState KeyState { get; private set; } = null!;
    [PluginService] public static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] public static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] public static IUnlockState UnlockState { get; private set; } = null!;
    [PluginService] public static IGameInteropProvider GameInterop { get; private set; } = null!;

    public static DiagnosticsLog Log { get; } = new(() => DalamudLog);

    public ConfigurationService ConfigService { get; }
    public Runner Runner { get; }
    public MainWindow MainWindow { get; }
    public StatusOverlay Overlay { get; }
    public Cinema.Cinema Cinema { get; }
    public Configuration Configuration => ConfigService.Configuration;

    /// <summary>The same error at every frame would fill the log.</summary>
    private int errors;

    public Plugin()
    {
        ConfigService = new ConfigurationService();
        Runner = new Runner(this);
        Overlay = new StatusOverlay(this);
        Cinema = new Cinema.Cinema(this);
        MainWindow = new MainWindow(this) { IsOpen = ConfigService.IsNewConfiguration };

        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = $"Open UndeFATEable\n→ {Command} start | stop - Start or stop farming\n→ {Command} skip - Leave this FATE for another\n→ {Command} film - Cinematic view",
        });
        CommandManager.AddHandler(ShortCommand, new CommandInfo(OnCommand) { ShowInHelp = false });
        Framework.Update += Update;
        ClientState.Logout += LoggedOut;
        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += Open;
        PluginInterface.UiBuilder.OpenConfigUi += Open;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= Open;
        PluginInterface.UiBuilder.OpenConfigUi -= Open;
        Framework.Update -= Update;
        ClientState.Logout -= LoggedOut;
        CommandManager.RemoveHandler(Command);
        CommandManager.RemoveHandler(ShortCommand);
        Cinema.Dispose();
        Runner.Dispose();
        ConfigService.Dispose();
    }

    private void LoggedOut(int type, int code)
    {
        Runner.Stop("you logged out");
        Runner.Ranks.Forget();
    }

    private void Draw()
    {
        // Nothing else belongs in the picture.
        if (Cinema.On)
        {
            Cinema.Draw();
            return;
        }
        Overlay.Draw();
        MainWindow.Draw();
    }

    private void Open() => MainWindow.IsOpen = true;

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "start":
                Runner.Start();
                if (!Runner.Running) ChatGui.PrintError(Runner.Ended ?? "It can't start now", InternalName);
                break;
            case "stop": Runner.Stop("you asked"); break;
            case "skip": Runner.Skip(); break;
            case "film": Cinema.Toggle(); break;
            default: MainWindow.IsOpen = !MainWindow.IsOpen; break;
        }
    }

    private void Update(IFramework framework)
    {
        try
        {
            Runner.Update();
            Cinema.Update();
            errors = 0;
        }
        catch (Exception ex)
        {
            if (++errors <= 5) Log.Error(ex, "Error during a run");
            // One bad read passes. An error that stays would leave the character standing with nobody at the wheel.
            if (errors == 100) Runner.Stop("an error keeps coming back, see the log", badly: true);
        }
    }
}
