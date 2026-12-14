using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace EorzeanVault.Game;

public sealed record MoveStatus(string Key, bool Failed);

/// <summary>
/// Moves one stack per request, only on a user click. Before sending it re-reads the live slot,
/// and afterwards it waits for the game to confirm. Nothing is queued or retried.
/// </summary>
public sealed unsafe class Mover
{
    // Retainers only take their own item command. Signature and argument layout as used by
    // AutoRetainer (https://github.com/PunishXIV/AutoRetainer). May break with a game patch.
    private const string RetainerCommandSignature =
        "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 30 48 8B 5C 24 ?? 41 8B F0";

    private const long RetrieveFromRetainer = 0;
    private const long EntrustToRetainer = 1;

    private readonly Scanner scanner;
    private readonly ItemCatalog catalog;
    private readonly ICondition condition;
    private readonly IPluginLog log;
    private readonly nint retainerCommand;

    private SlotState? pending;
    private DateTime sentAt;

    public Mover(Scanner scanner, ItemCatalog catalog, ICondition condition, ISigScanner sigScanner, IPluginLog log)
    {
        this.scanner = scanner;
        this.catalog = catalog;
        this.condition = condition;
        this.log = log;
        if (!sigScanner.TryScanText(RetainerCommandSignature, out retainerCommand))
            log.Warning("Retainer item command not found; retainer moves are disabled.");
    }

    public MoveStatus? Status { get; private set; }

    /// <summary>Translation key explaining why the move cannot be done now, or null if it can.</summary>
    public string? Blocked(Location from, StorageSource to, ulong toOwner)
    {
        if (pending != null)
            return "move.busy";
        if (condition[ConditionFlag.InCombat] || condition[ConditionFlag.Crafting]
            || condition[ConditionFlag.TradeOpen] || condition[ConditionFlag.BetweenAreas])
            return "move.notnow";

        return Closed(from.Source, from.OwnerId) ?? Closed(to, toOwner);
    }

    public void Move(Location from, ItemStack expected, StorageSource to, ulong toOwner)
    {
        if (Blocked(from, to, toOwner) is { } reason)
        {
            Status = new MoveStatus(reason, true);
            return;
        }

        var manager = InventoryManager.Instance();
        var source = Live((InventoryType)from.Container, from.Slot);
        if (manager == null || source == null || source.ItemId != expected.ItemId
            || source.Hq != expected.Hq || source.Quantity != from.Quantity)
        {
            Status = new MoveStatus("move.stale", true);
            return;
        }

        var traits = catalog.Traits(source.ItemId);
        var destination = Destination(to, traits);
        var slot = MoveRules.PickSlot(destination, source, traits.StackSize);
        if (slot == null)
        {
            Status = new MoveStatus("move.full", true);
            return;
        }

        var sourceType = (InventoryType)from.Container;
        if (from.Source == StorageSource.RetainerInventory)
        {
            RetainerCommand(sourceType, from.Slot, RetrieveFromRetainer);
        }
        else if (to == StorageSource.RetainerInventory)
        {
            RetainerCommand(sourceType, from.Slot, EntrustToRetainer);
        }
        else
        {
            var result = manager->MoveItemSlot(
                sourceType, (ushort)from.Slot, (InventoryType)slot.Container, (ushort)slot.Slot, true);
            if (result != 0)
            {
                log.Information("MoveItemSlot refused {Item} to {Target}: {Result}", source.ItemId, to, result);
                Status = new MoveStatus("move.refused", true);
                return;
            }
        }

        pending = source;
        sentAt = DateTime.UtcNow;
        Status = new MoveStatus("move.sending", false);
    }

    /// <summary>Call every frame. Returns true once the game has confirmed a move.</summary>
    public bool Update()
    {
        if (pending is not { } before)
            return false;

        // Give the game a moment, so an optimistic client-side change can be rolled back first.
        var waited = DateTime.UtcNow - sentAt;
        if (waited < TimeSpan.FromMilliseconds(600))
            return false;

        var now = Live((InventoryType)before.Container, before.Slot);
        if (now != null && MoveRules.HasLeft(before, now))
        {
            pending = null;
            Status = new MoveStatus("move.done", false);
            return true;
        }

        if (waited > TimeSpan.FromSeconds(5))
        {
            pending = null;
            Status = new MoveStatus("move.refused", true);
        }

        return false;
    }

    public void Reject(string reason) => Status = new MoveStatus(reason, true);

    public void Reset()
    {
        pending = null;
        Status = null;
    }

    private string? Closed(StorageSource source, ulong owner)
    {
        switch (source)
        {
            case StorageSource.Saddlebag:
            case StorageSource.PremiumSaddlebag:
                return scanner.AnyVisible(["InventoryBuddy"]) ? null : "move.open.saddlebag";

            case StorageSource.RetainerInventory:
                if (retainerCommand == 0)
                    return "move.unavailable";
                return scanner.ActiveRetainer() is { } active && (owner == 0 || owner == active)
                    ? null
                    : "move.open.retainer";

            case StorageSource.Storeroom:
                return scanner.CurrentHouse() is { } house && (owner == 0 || owner == house)
                       && scanner.AnyVisible(["HousingGoods"])
                    ? null
                    : "move.open.storeroom";

            default:
                return null;
        }
    }

    private void RetainerCommand(InventoryType type, int slot, long command)
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Retainer);
        var call = (delegate* unmanaged<nint, uint, InventoryType, uint, long, void>)retainerCommand;
        call((nint)agent + 40, (uint)slot, type, 0, command);
    }

    private List<SlotState> Destination(StorageSource target, ItemTraits traits)
    {
        InventoryType[] types = target switch
        {
            StorageSource.Inventory => Scanner.Inventory,
            StorageSource.Armoury when traits.ArmouryContainer is { } armoury => [(InventoryType)armoury],
            StorageSource.Saddlebag => Scanner.Saddlebag,
            StorageSource.PremiumSaddlebag => Scanner.PremiumSaddlebag,
            StorageSource.RetainerInventory => Scanner.RetainerPages,
            StorageSource.Storeroom when scanner.IsIndoors == (traits.Furnishing == FurnishingKind.Indoor) =>
                scanner.IsIndoors ? Scanner.IndoorStoreroom : Scanner.OutdoorStoreroom,
            _ => [],
        };

        return types.SelectMany(Slots).ToList();
    }

    private static List<SlotState> Slots(InventoryType type)
    {
        var result = new List<SlotState>();
        var manager = InventoryManager.Instance();
        var container = manager == null ? null : manager->GetInventoryContainer(type);
        if (container == null || !container->IsLoaded)
            return result;

        for (var index = 0; index < container->Size; index++)
        {
            if (Live(type, index) is { } slot)
                result.Add(slot);
        }

        return result;
    }

    private static SlotState? Live(InventoryType type, int index)
    {
        var manager = InventoryManager.Instance();
        var container = manager == null ? null : manager->GetInventoryContainer(type);
        if (container == null || !container->IsLoaded || index < 0 || index >= container->Size)
            return null;

        var item = container->GetInventorySlot(index);
        if (item == null)
            return null;

        var empty = item->ItemId == 0 || item->Quantity <= 0;
        return new SlotState(
            (int)type,
            index,
            empty ? 0 : item->ItemId,
            !empty && item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality),
            !empty && item->Flags.HasFlag(InventoryItem.ItemFlags.Collectable),
            empty ? 0 : item->Quantity);
    }
}
