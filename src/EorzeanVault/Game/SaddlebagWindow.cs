using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace EorzeanVault.Game;

/// <summary>Opens the game's saddlebag while the vault is open, and closes it again afterwards.</summary>
public sealed unsafe class SaddlebagWindow(Scanner scanner, ICondition condition)
{
    private bool tried;
    private bool openedByUs;

    public void Update(bool wanted)
    {
        if (!wanted)
        {
            if (openedByUs && scanner.AnyVisible(["InventoryBuddy"]))
                Agent()->Hide();

            openedByUs = false;
            tried = false;
            return;
        }

        // One attempt per opening: if the player closes the saddlebag, it stays closed.
        if (tried || Busy())
            return;

        tried = true;
        if (scanner.AnyVisible(["InventoryBuddy"]))
            return;

        Agent()->Show();
        openedByUs = true;
    }

    private static AgentInterface* Agent() => AgentModule.Instance()->GetAgentByInternalId(AgentId.InventoryBuddy);

    private bool Busy() =>
        condition[ConditionFlag.InCombat] || condition[ConditionFlag.BoundByDuty]
        || condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.WatchingCutscene]
        || condition[ConditionFlag.Crafting] || condition[ConditionFlag.OccupiedSummoningBell]
        || condition[ConditionFlag.OccupiedInQuestEvent] || condition[ConditionFlag.TradeOpen];
}
