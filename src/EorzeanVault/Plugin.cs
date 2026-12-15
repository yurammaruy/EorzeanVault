using System;
using Dalamud.Game;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using EorzeanVault.Game;
using EorzeanVault.Localization;
using EorzeanVault.UI;

namespace EorzeanVault;

public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/evault";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IPlayerState Player { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("EorzeanVault");
    private readonly MainWindow mainWindow;
    private readonly Scanner scanner;
    private readonly SaddlebagWindow saddlebag;
    private readonly VaultStore store;

    private ulong contentId;
    private DateTime nextScan = DateTime.MinValue;
    private DateTime? saveAt;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Catalog = new ItemCatalog(Data);
        scanner = new Scanner(Condition, GameGui);
        store = new VaultStore(PluginInterface.GetPluginConfigDirectory());
        Mover = new Mover(scanner, Catalog, Condition, SigScanner, Log);

        saddlebag = new SaddlebagWindow(scanner, Condition, GameGui);
        mainWindow = new MainWindow(this);
        windows.AddWindow(mainWindow);
        ApplyLanguage();

        Commands.AddHandler(Command, new CommandInfo(OnCommand) { HelpMessage = Loc.T("command.help") });
        PluginInterface.UiBuilder.Draw += windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi += mainWindow.Toggle;
        Framework.Update += OnUpdate;
    }

    public Configuration Configuration { get; }

    internal ItemCatalog Catalog { get; }

    internal Mover Mover { get; }

    /// <summary>Retainer whose window is open right now, or null.</summary>
    internal ulong? ActiveRetainer => scanner.ActiveRetainer();

    /// <summary>Vault of the logged-in character, or null.</summary>
    internal CharacterVault? Vault { get; private set; }

    /// <summary>Increases whenever the vault changes, so the UI knows to rebuild.</summary>
    internal int Revision { get; private set; }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        Framework.RunOnFrameworkThread(() => saddlebag.Update(false));
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.Toggle;
        windows.RemoveAllWindows();
        Commands.RemoveHandler(Command);
        Flush();
    }

    internal void SaveConfig() => PluginInterface.SavePluginConfig(Configuration);

    internal void SetLanguage(string code)
    {
        Configuration.Language = code;
        SaveConfig();
        ApplyLanguage();
    }

    internal void Forget(StorageSource source, ulong ownerId)
    {
        if (Vault == null)
            return;

        VaultLogic.Forget(Vault, source, ownerId);
        MarkChanged();
    }

    private void ApplyLanguage()
    {
        Loc.Load(Configuration.Language);
        Catalog.SetLanguage(Configuration.Language switch
        {
            "ja" => ClientLanguage.Japanese,
            "en" => ClientLanguage.English,
            "de" => ClientLanguage.German,
            "fr" => ClientLanguage.French,
            _ => Data.Language, // the game has no Portuguese item names
        });
        mainWindow.Invalidate();
    }

    private void OnCommand(string command, string args)
    {
        if (string.IsNullOrWhiteSpace(args))
            mainWindow.Toggle();
        else
            mainWindow.Search(args.Trim());
    }

    private void OnUpdate(IFramework framework)
    {
        saddlebag.Update(mainWindow.IsOpen && Configuration.OpenSaddlebag && Player.IsLoaded);

        var now = DateTime.UtcNow;
        if (Mover.Update())
            nextScan = DateTime.MinValue; // show the result right away

        if (now < nextScan)
            return;

        nextScan = now.AddSeconds(1);

        var id = Player.IsLoaded ? Player.ContentId : 0;
        if (id != contentId)
        {
            Flush();
            contentId = id;
            Vault = id == 0 ? null : store.Load(id);
            Mover.Reset();
            Revision++;
        }

        if (Vault != null && scanner.Scan(Vault))
            MarkChanged();

        if (saveAt <= now)
            Flush();
    }

    private void MarkChanged()
    {
        Revision++;
        saveAt ??= DateTime.UtcNow.AddSeconds(5);
    }

    private void Flush()
    {
        if (Vault == null || contentId == 0)
            return;

        try
        {
            store.Save(contentId, Vault);
            saveAt = null;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not save the vault; will try again.");
            saveAt = DateTime.UtcNow.AddSeconds(30);
        }
    }
}
