using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace EorzeanVault.Game;

/// <summary>
/// Keeps the game's saddlebag open but not drawn while the vault is open. The game still has it
/// open, so its items can be read and moved. A saddlebag the player opened is left alone.
/// </summary>
public sealed unsafe class SaddlebagWindow(Scanner scanner, ICondition condition, IGameGui gameGui)
{
    private const string Name = "InventoryBuddy";

    private bool tried;
    private bool openedByUs;
    private bool appeared;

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
            KeepHidden();
            return;
        }

        // One attempt per opening: if the player closes the saddlebag, it stays closed.
        if (tried || Busy())
            return;

        tried = true;
        if (scanner.AnyVisible([Name]))
            return;

        Agent()->Show();
        openedByUs = true;
        appeared = false;
    }

    private void KeepHidden()
    {
        if (scanner.AnyVisible([Name]))
        {
            appeared = true;
            Draw(false);
        }
        else if (appeared)
        {
            // Closed from outside, for instance with the saddlebag key.
            Draw(true);
            openedByUs = false;
        }
    }

    private void Release()
    {
        if (!openedByUs)
            return;

        // Make it drawable again before closing, so the next normal opening shows it.
        Draw(true);
        if (scanner.AnyVisible([Name]))
            Agent()->Hide();

        openedByUs = false;
    }

    private void Draw(bool visible)
    {
        var addon = (AtkUnitBase*)gameGui.GetAddonByName(Name).Address;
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
