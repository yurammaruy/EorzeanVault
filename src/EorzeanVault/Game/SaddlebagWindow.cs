using System;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>
/// Keeps the game's saddlebag open but not drawn while the vault is open. The game still has it
/// open, so its items can be read and moved. A saddlebag the player opened is left alone.
/// </summary>
public sealed unsafe class SaddlebagWindow : IDisposable
{
    private const string Name = "InventoryBuddy";

    private readonly Scanner scanner;
    private readonly ICondition condition;
    private readonly IGameGui gameGui;
    private readonly IAddonLifecycle lifecycle;

    private bool tried;
    private bool openedByUs;
    private bool appeared;

    public SaddlebagWindow(Scanner scanner, ICondition condition, IGameGui gameGui, IAddonLifecycle lifecycle)
    {
        this.scanner = scanner;
        this.condition = condition;
        this.gameGui = gameGui;
        this.lifecycle = lifecycle;

        // Right before the game draws it, so it never shows, not even for the first frame.
        lifecycle.RegisterListener(AddonEvent.PreDraw, Name, OnPreDraw);
    }

    public void Dispose() => lifecycle.UnregisterListener(OnPreDraw);

    public void Update(bool wanted)
    {
        if (!wanted)
        {
            Release();
            tried = false;
            return;
        }

        if (openedByUs)
        {
            Watch();
            return;
        }

        // One attempt per opening: if the player closes the saddlebag, it stays closed.
        if (tried || Busy())
            return;

        tried = true;
        if (scanner.AnyVisible([Name]))
            return;

        openedByUs = true;
        appeared = false;
        Agent()->Show();
    }

    private void OnPreDraw(AddonEvent type, AddonArgs args)
    {
        if (openedByUs)
            Draw((AtkUnitBase*)args.Addon.Address, false);
    }

    private void Watch()
    {
        if (scanner.AnyVisible([Name]))
        {
            appeared = true;
        }
        else if (appeared)
        {
            // Closed from outside, for instance with the saddlebag key.
            openedByUs = false;
            Draw(Addon(), true);
        }
    }

    private void Release()
    {
        if (!openedByUs)
            return;

        // Make it drawable again before closing, so the next normal opening shows it.
        openedByUs = false;
        Draw(Addon(), true);
        if (scanner.AnyVisible([Name]))
            Agent()->Hide();
    }

    private AtkUnitBase* Addon() => (AtkUnitBase*)gameGui.GetAddonByName(Name).Address;

    private static void Draw(AtkUnitBase* addon, bool visible)
    {
        if (addon != null && addon->RootNode != null)
            addon->RootNode->ToggleVisibility(visible);
    }

    private static AgentInterface* Agent() => AgentModule.Instance()->GetAgentByInternalId(AgentId.InventoryBuddy);

    private bool Busy() =>
        condition[ConditionFlag.InCombat] || condition[ConditionFlag.BoundByDuty]
        || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.WatchingCutscene]
        || condition[ConditionFlag.Crafting] || condition[ConditionFlag.OccupiedSummoningBell]
        || condition[ConditionFlag.OccupiedInQuestEvent] || condition[ConditionFlag.TradeOpen];
}
