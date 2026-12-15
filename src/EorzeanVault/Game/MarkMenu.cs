using System;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Plugin.Services;
using EorzeanVault.Core;
using EorzeanVault.Localization;

namespace EorzeanVault.Game;

/// <summary>Adds the mark choices to the game's own item menu, wherever it is opened.</summary>
public sealed class MarkMenu : IDisposable
{
    private readonly IContextMenu contextMenu;
    private readonly ItemCatalog catalog;
    private readonly Func<CharacterVault?> vault;
    private readonly Action changed;

    public MarkMenu(IContextMenu contextMenu, ItemCatalog catalog, Func<CharacterVault?> vault, Action changed)
    {
        this.contextMenu = contextMenu;
        this.catalog = catalog;
        this.vault = vault;
        this.changed = changed;
        contextMenu.OnMenuOpened += OnMenuOpened;
    }

    public void Dispose() => contextMenu.OnMenuOpened -= OnMenuOpened;

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (args.MenuType != ContextMenuType.Inventory
            || args.Target is not MenuTargetInventory { TargetItem: { } item }
            || vault() is not { } current)
            return;

        var id = item.BaseItemId;
        var hq = item.IsHq;
        var rules = catalog.Rules(id);
        var marked = Marks.Of(current, id, hq);

        Add(ItemMark.Sell, rules.Sellable);
        Add(ItemMark.Seals, rules.SealsEligible);
        Add(ItemMark.Trash, rules.Discardable);
        Add(ItemMark.Extract, rules.Extractable);

        void Add(ItemMark mark, bool applies)
        {
            var on = (marked & mark) != 0;
            if (!applies && !on)
                return;

            args.AddMenuItem(new MenuItem
            {
                Name = Loc.T($"{(on ? "unmark" : "mark")}.{mark}"),
                PrefixChar = 'V',
                PrefixColor = 541,
                OnClicked = _ =>
                {
                    Marks.Toggle(current, id, hq, mark);
                    changed();
                },
            });
        }
    }
}
