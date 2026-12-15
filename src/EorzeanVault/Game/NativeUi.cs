using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>Small helpers over the game's own windows.</summary>
public sealed unsafe class NativeUi(IGameGui gameGui, IFramework framework)
{
    /// <summary>Game windows that pop up over a menu choice; the vault gets out of their way.</summary>
    private static readonly string[] Popups =
    [
        "ContextMenu", "AddonContextSub", "ContextIconMenu", "SelectYesno", "InputNumeric",
        "MaterializeDialog", "GrandCompanySupplyReward", "MateriaAttachDialog", "MateriaRetrieveDialog",
        "SalvageDialog", "ColorantColorPicker",
    ];

    private readonly Dictionary<string, (short X, short Y)> placed = [];
    private DateTime menuWanted = DateTime.MinValue;

    /// <summary>Game windows that overlap the given screen rectangle.</summary>
    public bool Overlaps(float x, float y, float width, float height)
    {
        var skipMenus = DateTime.UtcNow < menuWanted; // those are about to be moved aside
        foreach (var name in Popups.Append("Tryon"))
        {
            if (skipMenus && name is "ContextMenu" or "AddonContextSub")
                continue;

            var addon = Visible(name);
            if (addon == null)
                continue;

            var w = addon->GetScaledWidth(true);
            var h = addon->GetScaledHeight(true);
            if (addon->X < x + width && addon->X + w > x && addon->Y < y + height && addon->Y + h > y)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The item menu opened from the vault always goes to the right of the vault window (or to the
    /// left when there is no room), so the vault never draws over it.
    /// </summary>
    public void KeepMenusAside(float x, float y, float width, float height, float screenWidth, float screenHeight)
    {
        foreach (var name in new[] { "ContextMenu", "AddonContextSub" })
        {
            var addon = Visible(name);
            if (addon == null)
            {
                placed.Remove(name);
                continue;
            }

            if (DateTime.UtcNow > menuWanted || (placed.TryGetValue(name, out var at) && addon->X == at.X && addon->Y == at.Y))
                continue;

            var w = addon->GetScaledWidth(true);
            var h = addon->GetScaledHeight(true);
            var overlaps = addon->X < x + width && addon->X + w > x && addon->Y < y + height && addon->Y + h > y;
            if (name == "AddonContextSub" && !overlaps)
                continue;

            var left = x + width + 6 + w <= screenWidth ? x + width + 6 : Math.Max(0, x - w - 6);
            var top = Math.Clamp(addon->Y, 0, Math.Max(0, screenHeight - h));
            addon->SetPosition((short)left, (short)top);
            placed[name] = ((short)left, (short)top);
        }
    }

    /// <summary>The window if it is on screen and built, otherwise null.</summary>
    public AtkUnitBase* Visible(string name)
    {
        var addon = (AtkUnitBase*)gameGui.GetAddonByName(name).Address;
        return addon != null && addon->IsVisible && addon->IsReady ? addon : null;
    }

    /// <summary>Opens the menu the game shows when right-clicking this slot.</summary>
    public bool OpenItemMenu(int container, int slot, uint expectedItem, uint addonId)
    {
        var item = Slot(container, slot);
        if (item == null || item->ItemId != expectedItem)
            return false;

        menuWanted = DateTime.UtcNow.AddSeconds(3);
        placed.Remove("ContextMenu");

        framework.RunOnTick(
            () =>
            {
                var agent = AgentInventoryContext.Instance();
                if (agent != null)
                    agent->OpenForItemSlot((InventoryType)container, slot, 0, addonId == 0 ? agent->AddonId : addonId);
            },
            delayTicks: 1);
        return true;
    }

    public uint AgentAddon(AgentId id)
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(id);
        return agent == null ? 0 : agent->GetAddonId();
    }

    public static InventoryItem* Slot(int container, int slot)
    {
        var manager = InventoryManager.Instance();
        if (manager == null)
            return null;

        var bag = manager->GetInventoryContainer((InventoryType)container);
        return bag == null || !bag->IsLoaded || slot < 0 || slot >= bag->Size ? null : bag->GetInventorySlot(slot);
    }

    /// <summary>Every item used by a saved gear set.</summary>
    public static HashSet<uint> GearSetItems()
    {
        var result = new HashSet<uint>();
        var module = RaptureGearsetModule.Instance();
        if (module == null)
            return result;

        for (var index = 0; index < 100; index++)
        {
            if (!module->IsValidGearset(index))
                continue;

            var set = module->GetGearset(index);
            if (set == null)
                continue;

            foreach (ref var item in set->Items)
            {
                if (item.ItemId != 0)
                    result.Add(item.ItemId % 1_000_000);
            }
        }

        return result;
    }

    public static void Click(AtkUnitBase* addon, AtkComponentButton* button)
    {
        if (addon == null || button == null || !button->IsEnabled)
            return;

        var node = button->AtkComponentBase.OwnerNode;
        if (node == null)
            return;

        var registered = node->AtkResNode.AtkEventManager.Event;
        if (registered == null)
            return;

        var data = new AtkEventData();
        addon->ReceiveEvent(registered->State.EventType, (int)registered->Param, registered, &data);
    }

    public static void Callback(AtkUnitBase* addon, bool close, params int[] numbers)
    {
        var values = stackalloc AtkValue[numbers.Length];
        for (var index = 0; index < numbers.Length; index++)
            values[index].SetInt(numbers[index]);

        addon->FireCallback((uint)numbers.Length, values, close);
    }

    /// <summary>Letters and digits only, so icons, soft hyphens and punctuation don't matter.</summary>
    public static string Plain(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
                result.Append(char.ToLowerInvariant(character));
        }

        return result.ToString();
    }

    public static string Text(AtkTextNode* node) =>
        node == null ? string.Empty : SeString.Parse(node->NodeText.AsSpan()).TextValue;

    /// <summary>All strings a window was given when it was filled, in order.</summary>
    public static List<string> Values(AtkUnitBase* addon)
    {
        var result = new List<string>();
        for (var index = 0; index < addon->AtkValuesCount; index++)
        {
            var value = addon->AtkValues[index];
            if (value.Type is AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString
                && value.String.Value != null)
                result.Add(SeString.Parse(value.String.AsSpan()).TextValue);
        }

        return result;
    }

    /// <summary>True when the window shows this item's name anywhere.</summary>
    public static bool Mentions(AtkUnitBase* addon, string itemName)
    {
        var wanted = Plain(itemName);
        if (wanted.Length == 0)
            return false;

        if (Values(addon).Any(v => Plain(v).Contains(wanted)))
            return true;

        for (var index = 0; index < addon->UldManager.NodeListCount; index++)
        {
            var node = addon->UldManager.NodeList[index];
            if (node != null && node->Type == NodeType.Text && Plain(Text((AtkTextNode*)node)).Contains(wanted))
                return true;
        }

        return false;
    }
}
