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

    private DateTime popupExpected = DateTime.MinValue;

    public bool PopupOpen => DateTime.UtcNow < popupExpected || Popups.Any(name => Visible(name) != null);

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

        popupExpected = DateTime.UtcNow.AddMilliseconds(400);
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
