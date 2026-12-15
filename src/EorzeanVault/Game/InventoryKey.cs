using System;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>
/// With the option on, opening the game's inventory with the I key opens the vault instead: the
/// inventory window that just appeared is closed again. Opening it from a menu is left alone.
/// </summary>
public sealed unsafe class InventoryKey(IKeyState keys, IGameGui gameGui, Func<bool> enabled, Action toggle)
{
    private static readonly string[] Windows = ["Inventory", "InventoryLarge", "InventoryExpansion"];

    private DateTime lastDown = DateTime.MinValue;
    private bool wasOpen;

    /// <summary>Call every frame.</summary>
    public void Update()
    {
        var open = false;
        foreach (var name in Windows)
        {
            var addon = gameGui.GetAddonByName(name);
            open |= !addon.IsNull && addon.IsVisible;
        }

        if (keys[VirtualKey.I])
            lastDown = DateTime.UtcNow;

        if (enabled() && open && !wasOpen && (DateTime.UtcNow - lastDown).TotalMilliseconds < 600)
        {
            foreach (var name in Windows)
            {
                var addon = (AtkUnitBase*)gameGui.GetAddonByName(name).Address;
                if (addon != null && addon->IsVisible)
                    addon->Close(true);
            }

            toggle();
        }

        wasOpen = open;
    }
}
