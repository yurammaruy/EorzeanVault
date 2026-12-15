using System;
using System.Collections.Generic;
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
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IKeyState KeyState { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;

    private readonly WindowSystem windows = new("EorzeanVault");
    private readonly MainWindow mainWindow;
    private readonly Scanner scanner;
    private readonly SaddlebagWindow saddlebag;
    private readonly VaultStore store;
    private readonly MarkMenu markMenu;
    private readonly OfferWindow offerWindow;
    private readonly InventoryKey inventoryKey;

    private ulong contentId;
    private int autoRevision = -1;
    private DateTime nextScan = DateTime.MinValue;
    private DateTime? saveAt;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Catalog = new ItemCatalog(Data);
        scanner = new Scanner(Condition, GameGui);
        store = new VaultStore(PluginInterface.GetPluginConfigDirectory());
        Mover = new Mover(scanner, Catalog, Condition, SigScanner, Log);

        Ui = new NativeUi(GameGui, Framework);
        Bulk = new BulkRunner(Ui, Catalog, Condition, SigScanner, Log);
        saddlebag = new SaddlebagWindow(scanner, Condition, GameGui, AddonLifecycle);
        markMenu = new MarkMenu(ContextMenu, Catalog, () => Vault, MarkChanged);
        Fonts = new Theme(PluginInterface);
        inventoryKey = new InventoryKey(KeyState, GameGui, () => Configuration.ReplaceInventoryKey, () => mainWindow.Toggle());
        mainWindow = new MainWindow(this);
        offerWindow = new OfferWindow(this) { IsOpen = true };
        windows.AddWindow(mainWindow);
        windows.AddWindow(offerWindow);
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

    internal NativeUi Ui { get; }

    internal BulkRunner Bulk { get; }

    internal Theme Fonts { get; }

    internal void MarksChanged() => MarkChanged();

    internal void ToggleMark(uint itemId, bool hq, ItemMark mark)
    {
        if (Vault == null)
            return;

        Marks.Toggle(Vault, itemId, hq, mark);
        MarkChanged();
    }

    /// <summary>Marked items an action would reach right now.</summary>
    internal List<Target> Targets(ItemMark mark) =>
        Vault == null ? [] : Marks.Targets(Vault, mark, NativeUi.GearSetItems().Contains);

    /// <summary>Retainer whose window is open right now, or null.</summary>
    internal ulong? ActiveRetainer => scanner.ActiveRetainer();

    /// <summary>Vault of the logged-in character, or null.</summary>
    internal CharacterVault? Vault { get; private set; }

    /// <summary>Increases whenever the vault changes, so the UI knows to rebuild.</summary>
    internal int Revision { get; private set; }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        markMenu.Dispose();
        Framework.RunOnFrameworkThread(() =>
        {
            Bulk.Reset();
            saddlebag.Update(false);
            saddlebag.Dispose();
        });
        PluginInterface.UiBuilder.Draw -= windows.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.Toggle;
        windows.RemoveAllWindows();
        Commands.RemoveHandler(Command);
        Fonts.Dispose();
        Flush();
    }

    /// <summary>Looks again for loot to auto-mark, for instance after the option is switched on.</summary>
    internal void RecheckAuto() => autoRevision = -1;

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

    /// <summary>Game actions started from a button run on the game's own thread, next tick.</summary>
    internal void RunOnGame(Action action) => Framework.RunOnTick(action, delayTicks: 1);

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
        saddlebag.Update(
            (mainWindow.IsOpen || Bulk.VendorOpen || Bulk.DeliveryOpen) && Configuration.OpenSaddlebag && Player.IsLoaded);

        var now = DateTime.UtcNow;
        Bulk.Update();
        inventoryKey.Update();
        var rect = mainWindow.Rect;
        if (mainWindow.IsOpen)
        {
            var screen = Dalamud.Bindings.ImGui.ImGui.GetIO().DisplaySize;
            Ui.KeepMenusAside(rect.X, rect.Y, rect.Z, rect.W, screen.X, screen.Y);
        }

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
            Bulk.Reset();
            Revision++;
        }

        if (Vault != null && scanner.Scan(Vault))
            MarkChanged();

        if (Vault != null && Configuration.AutoTrashMaterials && autoRevision != Revision)
        {
            autoRevision = Revision;
            if (Marks.AutoTrash(Vault, Catalog.IsCommonDrop))
                MarkChanged();
        }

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
