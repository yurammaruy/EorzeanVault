using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>
/// Applies one confirmed action to a list of marked items, one at a time, through the game's own
/// windows. It stops at the first thing it does not expect, and never confirms a dialog it cannot
/// match to the item at hand.
/// </summary>
public sealed unsafe class BulkRunner
{
    // Selling to a vendor: signature and arguments as used by AutoRetainer
    // (https://github.com/PunishXIV/AutoRetainer). May break with a game patch.
    private const string SellSignature = "48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 20 8B F2 8B E9";

    private const uint MateriaExtractionAction = 14;
    private const uint MateriaExtractionQuest = 66174; // Forging the Spirit
    private const int ExtractCategories = 7;
    private const int ExpertDeliveryTab = 2;

    private enum Step { Next, Dialog, Result, Category }

    private readonly NativeUi ui;
    private readonly ItemCatalog catalog;
    private readonly ICondition condition;
    private readonly IPluginLog log;
    private readonly nint sell;

    private readonly List<Target> queue = [];
    private readonly List<Target> pull = [];
    private (Target From, InventoryType Type, int Slot)? pulling;
    private ItemMark action;
    private Target? current;
    private ItemStack? before;
    private Step step;
    private DateTime since;
    private DateTime wait;
    private bool sawDialog;
    private bool refused;
    private int category;
    private int attempt;
    private int skipped;

    public BulkRunner(NativeUi ui, ItemCatalog catalog, ICondition condition, ISigScanner sigScanner, IPluginLog log)
    {
        this.ui = ui;
        this.catalog = catalog;
        this.condition = condition;
        this.log = log;
        if (!sigScanner.TryScanText(SellSignature, out sell))
            log.Warning("Vendor sale function not found; selling is disabled.");
    }

    public bool Running { get; private set; }

    public int Done { get; private set; }

    public int Total { get; private set; }

    /// <summary>Translation key of the last thing worth telling the player.</summary>
    public string? Message { get; private set; }

    public bool Failed { get; private set; }

    /// <summary>A vendor's sell window is open.</summary>
    public bool VendorOpen => sell != 0 && ui.Visible("Shop") != null;

    /// <summary>The Grand Company's expert delivery list is open.</summary>
    public bool DeliveryOpen
    {
        get
        {
            if (ui.Visible("GrandCompanySupplyList") == null)
                return false;

            var agent = AgentGrandCompanySupply.Instance();
            return agent != null && agent->SelectedTab == ExpertDeliveryTab;
        }
    }

    public void Start(ItemMark mark, IReadOnlyList<Target> targets)
    {
        if (Running || targets.Count == 0)
            return;

        var problem = mark switch
        {
            _ when condition[ConditionFlag.InCombat] || condition[ConditionFlag.Crafting]
                   || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.TradeOpen] => "move.notnow",
            ItemMark.Sell when !VendorOpen => "bulk.open.vendor",
            ItemMark.Seals when !DeliveryOpen => "bulk.open.delivery",
            ItemMark.Extract when !QuestManager.IsQuestComplete(MateriaExtractionQuest) => "bulk.quest",
            ItemMark.Extract when InventoryManager.Instance()->GetEmptySlotsInBag() == 0 => "move.full",
            _ => null,
        };
        if (problem != null)
        {
            Report(problem, true);
            return;
        }

        queue.Clear();
        pull.Clear();
        pulling = null;
        foreach (var target in targets)
        {
            if (target.Source is StorageSource.Saddlebag or StorageSource.PremiumSaddlebag)
                pull.Add(target);
            else
                queue.Add(target);
        }

        action = mark;
        Done = 0;
        skipped = 0;
        Total = targets.Count;
        current = null;
        step = Step.Next;
        category = 0;
        wait = DateTime.MinValue;
        Running = true;
        Report("bulk.running", false);
    }

    public void Stop(string message = "bulk.stopped", bool failed = false)
    {
        if (!Running)
            return;

        Running = false;
        queue.Clear();
        pull.Clear();
        pulling = null;
        Report(message, failed);
    }

    public void Reset()
    {
        Running = false;
        queue.Clear();
        pull.Clear();
        pulling = null;
        Message = null;
    }

    /// <summary>Call every frame on the framework thread.</summary>
    public void Update()
    {
        if (!Running || DateTime.UtcNow < wait)
            return;

        try
        {
            if (condition[ConditionFlag.InCombat] || condition[ConditionFlag.BetweenAreas])
            {
                Stop("move.notnow", true);
                return;
            }

            // Saddlebag items come over one at a time, as each earlier one has been dealt with.
            if (pulling != null || (pull.Count > 0 && queue.Count == 0 && step == Step.Next))
            {
                Pull();
                return;
            }

            switch (action)
            {
                case ItemMark.Trash:
                    Discard();
                    break;
                case ItemMark.Sell:
                    Sell();
                    break;
                case ItemMark.Seals:
                    Deliver();
                    break;
                case ItemMark.Extract:
                    Extract();
                    break;
            }
        }
        catch (Exception e)
        {
            log.Error(e, "Bulk action failed");
            Stop("bulk.error", true);
        }
    }

    /// <summary>Brings saddlebag items into the bags, one at a time; the game only acts on those.</summary>
    private void Pull()
    {
        var manager = InventoryManager.Instance();
        if (pulling is not { } moving)
        {
            if (ui.Visible("InventoryBuddy") == null)
            {
                Stop("move.open.saddlebag", true);
                return;
            }

            var target = pull[0];
            pull.RemoveAt(0);
            var item = NativeUi.Slot(target.Container, target.Slot);
            if (item == null || item->ItemId != target.ItemId)
            {
                Total--; // the saddlebag is not open or the item moved
                return;
            }

            foreach (var type in Scanner.Inventory)
            {
                for (var slot = 0; slot < 35; slot++)
                {
                    var spot = NativeUi.Slot((int)type, slot);
                    if (spot == null || spot->ItemId != 0)
                        continue;

                    var result = manager->MoveItemSlot((InventoryType)target.Container, (ushort)target.Slot, type, (ushort)slot, true);
                    if (result != 0)
                    {
                        Stop("move.refused", true);
                        return;
                    }

                    pulling = (target, type, slot);
                    since = DateTime.UtcNow;
                    wait = since.AddMilliseconds(500);
                    return;
                }
            }

            Stop("move.full", true);
            return;
        }

        var landed = NativeUi.Slot((int)moving.Type, moving.Slot);
        if (landed != null && landed->ItemId == moving.From.ItemId)
        {
            queue.Add(new Target(StorageSource.Inventory, (int)moving.Type, moving.Slot, moving.From.ItemId, moving.From.Hq));
            pulling = null;
            wait = DateTime.UtcNow.AddMilliseconds(250);
        }
        else if ((DateTime.UtcNow - since).TotalSeconds > 5)
        {
            Stop("move.refused", true);
        }
    }

    private void Report(string message, bool failed)
    {
        Message = message;
        Failed = failed;
    }

    private void Go(Step next, int delay = 0)
    {
        step = next;
        since = DateTime.UtcNow;
        wait = since.AddMilliseconds(delay);
    }

    private bool Waited(int milliseconds) => (DateTime.UtcNow - since).TotalMilliseconds > milliseconds;

    /// <summary>Takes the next target whose slot still holds what was confirmed.</summary>
    private bool Take()
    {
        var gearSets = NativeUi.GearSetItems();
        while (queue.Count > 0)
        {
            var target = queue[0];
            queue.RemoveAt(0);
            var item = NativeUi.Slot(target.Container, target.Slot);
            if (item == null || item->ItemId != target.ItemId)
                continue;

            var stack = Scanner.Stack(item, target.Slot);
            if (stack.Hq != target.Hq || !Marks.Allowed(stack, action, gearSets.Contains))
                continue;

            current = target;
            before = stack;
            sawDialog = false;
            refused = false;
            attempt = 0;
            return true;
        }

        Running = false;
        Report(skipped > 0 ? "bulk.notlisted" : "bulk.done", skipped > 0);
        return false;
    }

    /// <summary>The slot no longer holds what it did.</summary>
    private bool Gone()
    {
        var item = NativeUi.Slot(current!.Container, current.Slot);
        return item != null && (item->ItemId != before!.ItemId || item->Quantity < before.Quantity);
    }

    private void Finished(int delay)
    {
        Done++;
        Report("bulk.running", false);
        Go(Step.Next, delay);
    }

    private void Discard()
    {
        var dialog = ui.Visible("SelectYesno");
        switch (step)
        {
            case Step.Next:
                if (dialog != null || !Take())
                    return;

                var agent = AgentInventoryContext.Instance();
                agent->DiscardItem(
                    NativeUi.Slot(current!.Container, current.Slot), (InventoryType)current.Container,
                    current.Slot, agent->AddonId);
                Go(Step.Dialog, 250);
                return;

            case Step.Dialog:
                if (dialog != null)
                {
                    sawDialog = true;
                    var yesNo = (AddonSelectYesno*)dialog;
                    if (NativeUi.Plain(NativeUi.Text(yesNo->PromptText))
                        .Contains(NativeUi.Plain(catalog.ClientName(current!.ItemId))))
                    {
                        NativeUi.Click(dialog, yesNo->YesButton);
                        Go(Step.Result, 400);
                    }
                    else
                    {
                        // Could not be sure what it asks: the player answers it.
                        Report("bulk.answer", false);
                        Go(Step.Result, 100);
                    }
                }
                else if (Gone())
                {
                    Finished(400);
                }
                else if (Waited(3000))
                {
                    Stop("bulk.refused", true);
                }

                return;

            case Step.Result:
                if (Gone())
                    Finished(400);
                else if (dialog == null && Waited(3000))
                    Stop();

                return;
        }
    }

    private void Sell()
    {
        if (!VendorOpen)
        {
            Stop();
            return;
        }

        if (ui.Visible("SelectYesno") != null)
        {
            Report("bulk.answer", false);
            since = DateTime.UtcNow;
            return;
        }

        if (step == Step.Next)
        {
            if (!Take())
                return;

            var call = (delegate* unmanaged<uint, InventoryType, uint, void>)sell;
            call((uint)current!.Slot, (InventoryType)current.Container, 0);
            Go(Step.Result, 500);
        }
        else if (Gone())
        {
            Finished(300);
        }
        else if (Waited(4000))
        {
            Stop("bulk.refused", true);
        }
    }

    private void Deliver()
    {
        var list = ui.Visible("GrandCompanySupplyList");
        var reward = ui.Visible("GrandCompanySupplyReward");
        var yesNo = ui.Visible("SelectYesno");

        switch (step)
        {
            case Step.Next:
                if (reward != null || yesNo != null)
                    return;
                if (list == null || !DeliveryOpen)
                {
                    Stop();
                    return;
                }

                if (current == null && !Take())
                    return;

                var indices = DeliveryIndices(list, current!);
                if (attempt >= indices.Count)
                {
                    log.Information("Could not find {Item} in the delivery list", current!.ItemId);
                    current = null; // not listed (or not safely identified): leave it
                    skipped++;
                    return;
                }

                NativeUi.Callback(list, true, 1, indices[attempt], 0);
                Go(Step.Dialog, 500);
                return;

            case Step.Dialog:
                if (reward == null)
                {
                    if (Waited(4000))
                        Stop("bulk.refused", true);
                    return;
                }

                var window = (AddonGrandCompanySupplyReward*)reward;
                if (!NativeUi.Mentions(reward, catalog.ClientName(current!.ItemId)))
                {
                    // Not the expected item: back out, never deliver it.
                    NativeUi.Click(reward, window->CancelButton);
                    attempt++;
                    if (attempt >= 2)
                        Stop("bulk.unsure", true);
                    else
                        Go(Step.Next, 700);
                    return;
                }

                if (!window->DeliverButton->IsEnabled)
                {
                    if (Waited(3000))
                    {
                        NativeUi.Click(reward, window->CancelButton);
                        Stop("bulk.seals", true);
                    }

                    return;
                }

                NativeUi.Click(reward, window->DeliverButton);
                Go(Step.Result, 600);
                return;

            case Step.Result:
                if (yesNo != null)
                {
                    Report("bulk.answer", false); // e.g. trading a high quality item
                    since = DateTime.UtcNow;
                }
                else if (Gone())
                {
                    current = null;
                    Finished(1200);
                }
                else if (Waited(5000))
                {
                    Stop("bulk.refused", true);
                }

                return;
        }
    }

    /// <summary>
    /// Where the item probably is in the delivery list. The reward window is checked afterwards,
    /// so a wrong guess delivers nothing.
    /// </summary>
    private List<int> DeliveryIndices(AtkUnitBase* list, Target target)
    {
        var agent = AgentGrandCompanySupply.Instance();
        var result = new List<int>();
        if (agent == null || agent->ItemArray == null)
            return result;

        var names = new HashSet<string>();
        foreach (ref var entry in agent->ItemArraySpan)
        {
            if (entry.Tab == ExpertDeliveryTab)
                names.Add(NativeUi.Plain(catalog.ClientName(entry.ItemId)));
        }

        var wanted = NativeUi.Plain(catalog.ClientName(target.ItemId));
        var shown = NativeUi.Values(list).Select(NativeUi.Plain).Where(names.Contains).ToList();
        var fromWindow = shown.IndexOf(wanted);
        if (fromWindow >= 0)
            result.Add(fromWindow);

        var position = 0;
        foreach (var index in agent->OrderedItemArrayIndexesSpan)
        {
            if (index < 0 || index >= agent->NumItems || agent->ItemArraySpan[index].Tab != ExpertDeliveryTab)
                continue;

            if (agent->ItemArraySpan[index].ItemId == target.ItemId)
            {
                if (!result.Contains(position))
                    result.Add(position);
                break;
            }

            position++;
        }

        return result;
    }

    private void Extract()
    {
        var window = ui.Visible("Materialize");
        var dialog = ui.Visible("MaterializeDialog");

        switch (step)
        {
            case Step.Next:
                if (dialog != null)
                    return;
                if (queue.Count == 0 || InventoryManager.Instance()->GetEmptySlotsInBag() == 0)
                {
                    if (window != null)
                        window->Close(true);
                    Running = false;
                    Report(queue.Count == 0 ? "bulk.done" : "move.full", queue.Count != 0);
                    return;
                }

                if (window == null)
                {
                    ActionManager.Instance()->UseAction(ActionType.GeneralAction, MateriaExtractionAction);
                    Go(Step.Next, 1000);
                    if (++attempt > 5)
                        Stop("bulk.refused", true);
                    return;
                }

                attempt = 0;
                NativeUi.Callback(window, false, 1, category);
                Go(Step.Category, 500);
                return;

            case Step.Category:
                if (window == null)
                {
                    Stop();
                    return;
                }

                var agent = AgentMaterialize.Instance();
                for (var index = 0; agent != null && index < agent->ItemCount && index < 140; index++)
                {
                    var entry = agent->ItemsSorted[index].Value;
                    if (entry == null || entry->Item == null)
                        continue;

                    var item = entry->Item;
                    var target = queue.Find(t => t.Container == (int)item->Container && t.Slot == item->Slot
                                                 && t.ItemId == item->ItemId);
                    if (target == null || item->SpiritbondOrCollectability < 10000)
                        continue;

                    current = target;
                    before = Scanner.Stack(item, item->Slot);
                    sawDialog = false;
                    NativeUi.Callback(window, true, 2, index);
                    Go(Step.Dialog, 400);
                    return;
                }

                log.Debug("Materialize category {Category}: {Count} entries, {Wanted} marked", category, agent == null ? -1 : agent->ItemCount, queue.Count);

                // Nothing marked in this list: look at the next one.
                if (++category >= ExtractCategories)
                {
                    window->Close(true);
                    queue.Clear();
                    Running = false;
                    Report("bulk.done", false);
                    return;
                }

                Go(Step.Next);
                return;

            case Step.Dialog:
                if (dialog != null)
                {
                    var confirm = (AddonMaterializeDialog*)dialog;
                    var name = NativeUi.Plain(catalog.ClientName(current!.ItemId));
                    if (NativeUi.Plain(NativeUi.Text(confirm->ItemName)).Contains(name))
                        NativeUi.Click(dialog, confirm->YesButton);
                    else
                        Report("bulk.answer", false);

                    Go(Step.Result, 500);
                }
                else if (Waited(4000))
                {
                    Stop("bulk.refused", true);
                }

                return;

            case Step.Result:
                if (dialog != null)
                {
                    since = DateTime.UtcNow;
                    return;
                }

                var after = NativeUi.Slot(current!.Container, current.Slot);
                if (after != null && (after->ItemId != current.ItemId || after->SpiritbondOrCollectability < 10000))
                {
                    queue.Remove(current);
                    Finished(2500); // the extraction animation
                }
                else if (Waited(6000))
                {
                    Stop("bulk.refused", true);
                }

                return;
        }
    }
}
