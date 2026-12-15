using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>
/// With the option on, opening the game's inventory by key press opens the vault instead: the
/// inventory window that just appeared is closed again. Opening it from a menu is left alone.
/// </summary>
public sealed unsafe class InventoryKey : IDisposable
{
    private static readonly string[] Windows = ["Inventory", "InventoryLarge", "InventoryExpansion"];

    private readonly IAddonLifecycle lifecycle;
    private readonly IKeyState keys;
    private readonly IGameGui gameGui;
    private readonly IFramework framework;
    private readonly Func<bool> enabled;
    private readonly Action toggle;

    public InventoryKey(
        IAddonLifecycle lifecycle, IKeyState keys, IGameGui gameGui, IFramework framework,
        Func<bool> enabled, Action toggle)
    {
        this.lifecycle = lifecycle;
        this.keys = keys;
        this.gameGui = gameGui;
        this.framework = framework;
        this.enabled = enabled;
        this.toggle = toggle;
        lifecycle.RegisterListener(AddonEvent.PostSetup, Windows, OnOpened);
    }

    public void Dispose() => lifecycle.UnregisterListener(OnOpened);

    private void OnOpened(AddonEvent type, AddonArgs args)
    {
        if (!enabled() || !keys[VirtualKey.I])
            return;

        var name = args.AddonName;
        framework.RunOnTick(
            () =>
            {
                var addon = (AtkUnitBase*)gameGui.GetAddonByName(name).Address;
                if (addon != null && addon->IsVisible)
                    addon->Close(true);

                toggle();
            },
            delayTicks: 1);
    }
}
