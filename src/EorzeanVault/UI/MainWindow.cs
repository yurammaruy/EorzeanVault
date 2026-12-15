using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using EorzeanVault.Core;
using EorzeanVault.Game;
using EorzeanVault.Localization;

namespace EorzeanVault.UI;

public sealed class MainWindow : Window
{
    private enum Sort { Name, Quantity, Level, Category }

    private readonly Plugin plugin;
    private const string Payload = "EVAULT_ITEM";

    private readonly HashSet<StorageSource> hidden = [];
    private (VaultEntry Entry, Location From)? dragged;
    private string search = string.Empty;
    private uint category;
    private Sort sort = Sort.Name;
    private bool selectVaultTab;
    private bool remoteTab;
    private ulong? seenRetainer;

    private int builtRevision = -1;
    private bool dirty = true;
    private Dictionary<Panel, List<VaultEntry>> entries = [];
    private List<Panel> panels = [];
    private VaultEntry? menuEntry;
    private bool openMenu;
    private List<(uint Id, string Name)> categories = [];
    private List<MergeSuggestion> merges = [];

    public MainWindow(Plugin plugin)
        : base("Eorzean Vault###EorzeanVaultMain")
    {
        this.plugin = plugin;
        Size = new Vector2(1180, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(640, 420) };
    }

    private Configuration Config => plugin.Configuration;

    private ItemCatalog Catalog => plugin.Catalog;

    public void Search(string text)
    {
        search = text;
        dirty = true;
        selectVaultTab = true;
        IsOpen = true;
    }

    public void Invalidate() => dirty = true;

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("##tabs");
        if (!tabs)
            return;

        var vaultFlags = selectVaultTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        selectVaultTab = false;

        // Calling a retainer brings the second tab to the front, once.
        var retainer = plugin.ActiveRetainer;
        var remoteFlags = retainer != null && retainer != seenRetainer
            ? ImGuiTabItemFlags.SetSelected
            : ImGuiTabItemFlags.None;
        seenRetainer = retainer;

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.vault")}###vault", vaultFlags))
        {
            if (tab)
                DrawVault(false);
        }

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.remote")}###remote", remoteFlags))
        {
            if (tab)
                DrawVault(true);
        }

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.organize")}###organize"))
        {
            if (tab)
                DrawOrganize();
        }

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.settings")}###settings"))
        {
            if (tab)
                DrawSettings();
        }
    }

    private List<VaultEntry> Arrange(List<VaultEntry> all)
    {
        var filtered = all.Where(e =>
        {
            var info = Catalog.Get(e.ItemId);
            return (category == 0 || info.CategoryId == category)
                   && (search.Length == 0 || info.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        });

        var byName = StringComparer.Create(Loc.Culture, true);
        return (sort switch
        {
            Sort.Quantity => filtered.OrderByDescending(e => e.Quantity),
            Sort.Level => filtered.OrderByDescending(e => Catalog.Get(e.ItemId).ItemLevel),
            Sort.Category => filtered.OrderBy(e => Catalog.Get(e.ItemId).Category, byName),
            _ => filtered.OrderBy(e => Catalog.Get(e.ItemId).Name, byName),
        }).ThenBy(e => Catalog.Get(e.ItemId).Name, byName).ThenBy(e => e.Hq).ToList();
    }

    private void Rebuild(CharacterVault vault)
    {
        if (!dirty && builtRevision == plugin.Revision)
            return;

        dirty = false;
        builtRevision = plugin.Revision;

        var everything = VaultLogic.Build(vault, _ => true, true);
        categories = everything
            .Select(e => Catalog.Get(e.ItemId))
            .Where(i => i.CategoryId != 0)
            .Select(i => (i.CategoryId, i.Category))
            .Distinct()
            .OrderBy(c => c.Category, StringComparer.CurrentCulture)
            .ToList();

        panels = VaultLogic.Panels(vault);
        entries = panels.ToDictionary(
            panel => panel,
            panel => Arrange(VaultLogic.Build(
                vault,
                c => c.Source == panel.Source && c.OwnerId == panel.OwnerId,
                Config.CombinePanelStacks)));

        merges = VaultLogic.FindMerges(
            VaultLogic.Build(vault, _ => true, true),
            id => Catalog.Get(id).StackSize);
    }

    private void DrawVault(bool remote)
    {
        remoteTab = remote;
        var vault = plugin.Vault;
        if (vault == null)
        {
            ImGui.TextWrapped(Loc.T("login"));
            return;
        }

        Rebuild(vault);
        DrawToolbar();

        if (plugin.Mover.Status is { } status)
        {
            var color = status.Failed ? new Vector4(1f, 0.55f, 0.42f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f);
            ImGui.TextColored(color, Loc.T(status.Key));
        }
        else
        {
            ImGui.TextDisabled(Loc.T(remoteTab ? "panel.help.remote" : "panel.help"));
        }

        using (var area = ImRaii.Child("##panels", Vector2.Zero))
        {
            if (area)
                DrawPanels(vault);

            DrawMoveMenu(vault);
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            dragged = null;
    }

    private void DrawPanels(CharacterVault vault)
    {
        // Bags first, then whichever retainer is open.
        var shown = panels
            .Where(p => VaultLogic.ShownInTab(p.Source, remoteTab) && !hidden.Contains(p.Source))
            .OrderBy(p => p.Source != StorageSource.Inventory)
            .ThenBy(p => p.OwnerId != plugin.ActiveRetainer)
            .ToList();
        if (shown.Count == 0)
            return;

        var spacing = ImGui.GetStyle().ItemSpacing;
        var available = ImGui.GetContentRegionAvail();
        var columns = Math.Clamp((int)(available.X / (320 * ImGuiHelpers.GlobalScale)), 1, shown.Count);
        var rows = (shown.Count + columns - 1) / columns;

        // Up to two rows share the window; more than that scrolls.
        var width = ((available.X - (spacing.X * (columns - 1))) / columns) - (rows > 2 ? ImGui.GetStyle().ScrollbarSize / columns : 0);
        var height = Math.Max(230 * ImGuiHelpers.GlobalScale, (available.Y - spacing.Y) / Math.Min(rows, 2));

        for (var index = 0; index < shown.Count; index++)
        {
            if (index % columns != 0)
                ImGui.SameLine();

            DrawPanel(vault, shown[index], new Vector2(width, height));
        }
    }

    private void DrawPanel(CharacterVault vault, Panel panel, Vector2 size)
    {
        var id = $"##panel{panel.Source}{panel.OwnerId}";
        var accepts = dragged is { } drag && Accepts(drag, panel);

        // While dragging, the panels that can take the item light up.
        using (ImRaii.PushColor(ImGuiCol.Border, accepts ? 0xFF6BE68Cu : ImGui.GetColorU32(ImGuiCol.Border)))
        using (var child = ImRaii.Child(id, size, true, ImGuiWindowFlags.NoScrollbar))
        {
            if (child)
                DrawPanelContents(vault, panel);
        }

        using var target = ImRaii.DragDropTarget();
        if (!target)
            return;

        var payload = ImGui.AcceptDragDropPayload(Payload);
        if (!payload.IsNull && dragged is { } dropped)
        {
            Drop(dropped, panel);
            dragged = null;
        }
    }

    private void DrawPanelContents(CharacterVault vault, Panel panel)
    {
        var icon = new Vector2(34 * ImGuiHelpers.GlobalScale);
        ImGui.Image(SourceIcon(panel.Source), icon);
        ImGui.SameLine();

        var summary = VaultLogic.Summarize(vault)
            .FirstOrDefault(s => s.Source == panel.Source && s.OwnerId == panel.OwnerId);
        ImGui.BeginGroup();
        ImGui.TextUnformatted(SourceName(vault, panel.Source, panel.OwnerId));
        ImGui.TextDisabled(summary == null ? Loc.T("never") : $"{summary.Used}/{summary.Capacity}");
        ImGui.EndGroup();
        if (summary != null)
            Tooltip(Loc.T("updated", summary.UpdatedUtc.ToLocalTime()));

        ImGui.Separator();

        if (summary == null)
        {
            using var wrap = ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            if (panel.Source == StorageSource.RetainerInventory
                && vault.RetainerItemCounts.TryGetValue(panel.OwnerId, out var count))
                ImGui.TextWrapped(Loc.T("panel.retainercount", count));

            ImGui.TextWrapped(Loc.T($"hint.{panel.Source}"));
            return;
        }

        using var grid = ImRaii.Child("##grid", Vector2.Zero);
        if (grid)
            DrawGrid(vault, entries[panel]);
    }

    private void DrawToolbar()
    {
        var button = new Vector2(30 * ImGuiHelpers.GlobalScale);
        foreach (var source in panels.Select(p => p.Source)
                     .Where(s => VaultLogic.ShownInTab(s, remoteTab))
                     .Distinct()
                     .ToList())
        {
            var visible = !hidden.Contains(source);
            ImGui.Image(
                SourceIcon(source), button, Vector2.Zero, Vector2.One,
                visible ? Vector4.One : new Vector4(0.35f, 0.35f, 0.35f, 0.6f));
            Tooltip(Loc.T($"source.{source}"));
            if (ImGui.IsItemClicked())
            {
                if (visible)
                    hidden.Add(source);
                else
                    hidden.Remove(source);
            }

            ImGui.SameLine();
        }

        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##search", Loc.T("search"), ref search, 100))
            dirty = true;

        var width = 180 * ImGuiHelpers.GlobalScale;
        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo($"{Loc.T("sort")}##sort", Loc.T($"sort.{sort.ToString().ToLowerInvariant()}")))
        {
            if (combo)
            {
                foreach (var option in Enum.GetValues<Sort>())
                {
                    if (ImGui.Selectable(Loc.T($"sort.{option.ToString().ToLowerInvariant()}"), option == sort))
                    {
                        sort = option;
                        dirty = true;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(width);
        var selected = categories.FirstOrDefault(c => c.Id == category).Name ?? Loc.T("category.all");
        using (var combo = ImRaii.Combo($"{Loc.T("category")}##category", selected))
        {
            if (combo)
            {
                if (ImGui.Selectable(Loc.T("category.all"), category == 0))
                {
                    category = 0;
                    dirty = true;
                }

                foreach (var (id, name) in categories)
                {
                    if (ImGui.Selectable($"{name}##{id}", id == category))
                    {
                        category = id;
                        dirty = true;
                    }
                }
            }
        }

        ImGui.SameLine();
        var combine = Config.CombinePanelStacks;
        if (ImGui.Checkbox(Loc.T("combine"), ref combine))
        {
            Config.CombinePanelStacks = combine;
            plugin.SaveConfig();
            dirty = true;
        }
    }

    private void DrawGrid(CharacterVault vault, List<VaultEntry> items)
    {
        var size = new Vector2(Config.IconSize * ImGuiHelpers.GlobalScale);
        var spacing = new Vector2(4 * ImGuiHelpers.GlobalScale);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, spacing);

        var columns = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing.X) / (size.X + spacing.X)));
        var rows = (items.Count + columns - 1) / columns;

        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows, size.Y + spacing.Y);
        while (clipper.Step())
        {
            for (var row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var index = (row * columns) + column;
                    if (index >= items.Count)
                        break;

                    if (column > 0)
                        ImGui.SameLine();

                    using var id = ImRaii.PushId(index);
                    DrawTile(vault, items[index], size);
                }
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private void DrawTile(CharacterVault vault, VaultEntry entry, Vector2 size)
    {
        var info = Catalog.Get(entry.ItemId);
        var position = ImGui.GetCursorScreenPos();

        // A button rather than a plain image, so dragging it does not drag the window.
        if (ImGui.InvisibleButton("##item", size))
            OpenMenu(entry);

        var hovered = ImGui.IsItemHovered();
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(info.Icon, entry.Hq)).GetWrapOrEmpty();
        var draw = ImGui.GetWindowDrawList();
        draw.AddImage(texture.Handle, position, position + size);
        if (hovered)
            draw.AddRect(position, position + size, 0xFFFFFFFF);

        if (entry.Quantity > 1)
        {
            var text = entry.Quantity >= 10000 ? $"{entry.Quantity / 1000}k" : entry.Quantity.ToString();
            var corner = position + size - ImGui.CalcTextSize(text) - new Vector2(2, 0);
            draw.AddText(corner + Vector2.One, 0xFF000000, text);
            draw.AddText(corner, 0xFFFFFFFF, text);
        }

        using (var source = ImRaii.DragDropSource())
        {
            if (source)
            {
                // A drag carries one stack: the first one when identical items are combined.
                dragged = (entry, entry.Locations[0]);
                ImGui.SetDragDropPayload(Payload, new byte[] { 1 });
                ImGui.Image(texture.Handle, size);
                ImGui.SameLine();
                ImGui.TextUnformatted($"{DisplayName(info, entry.Hq)} x{entry.Locations[0].Quantity.ToString("N0", Loc.Culture)}");
                return;
            }
        }

        if (!hovered || dragged != null)
            return;

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            OpenMenu(entry);

        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(DisplayName(info, entry.Hq));
        ImGui.TextDisabled(info.Category);
        ImGui.TextUnformatted(Loc.T("tooltip.total", entry.Quantity));
        ImGui.TextUnformatted(Loc.T("tooltip.ilvl", info.ItemLevel));
        ImGui.Separator();
        foreach (var line in Where(vault, entry))
            ImGui.TextUnformatted(line);
        ImGui.Separator();
        ImGui.TextDisabled(Loc.T("tooltip.click"));
    }

    private void OpenMenu(VaultEntry entry)
    {
        menuEntry = entry;
        openMenu = true;
    }

    private bool Accepts((VaultEntry Entry, Location From) drag, Panel panel) =>
        (drag.From.Source != panel.Source || drag.From.OwnerId != panel.OwnerId)
        && MoveRules.Targets(drag.From.Source, Catalog.Traits(drag.Entry.ItemId), Config.StoreroomMoves)
            .Contains(panel.Source);

    private void Drop((VaultEntry Entry, Location From) drag, Panel panel)
    {
        if (drag.From.Source == panel.Source && drag.From.OwnerId == panel.OwnerId)
            return;

        if (!Accepts(drag, panel))
        {
            plugin.Mover.Reject("move.none");
            return;
        }

        var stack = new ItemStack(drag.Entry.ItemId, drag.Entry.Hq, drag.Entry.Collectable, 0, 0);
        plugin.Mover.Move(drag.From, stack, panel.Source, panel.OwnerId);
    }

    private ImTextureID SourceIcon(StorageSource source) =>
        Plugin.Textures
            .GetFromManifestResource(typeof(MainWindow).Assembly, $"EorzeanVault.Icons.{source}.png")
            .GetWrapOrEmpty()
            .Handle;

    private void DrawMoveMenu(CharacterVault vault)
    {
        if (openMenu)
        {
            ImGui.OpenPopup("##move");
            openMenu = false;
        }

        using var popup = ImRaii.Popup("##move");
        if (!popup || menuEntry is not { } entry)
            return;

        var info = Catalog.Get(entry.ItemId);
        ImGui.TextUnformatted(DisplayName(info, entry.Hq));
        if (ImGui.Selectable(Loc.T("menu.copy")))
            ImGui.SetClipboardText(info.Name);

        var traits = Catalog.Traits(entry.ItemId);
        var stack = new ItemStack(entry.ItemId, entry.Hq, entry.Collectable, 0, 0);

        // One submenu per stack, so each click moves exactly one.
        for (var index = 0; index < entry.Locations.Count; index++)
        {
            var from = entry.Locations[index];
            var label = $"{SourceName(vault, from.Source, from.OwnerId)}: {from.Quantity.ToString("N0", Loc.Culture)}##{index}";
            using var menu = ImRaii.Menu(label);
            if (!menu)
                continue;

            var targets = MoveRules.Targets(from.Source, traits, Config.StoreroomMoves);
            if (targets.Count == 0)
                ImGui.TextDisabled(Loc.T("move.none"));

            foreach (var target in targets)
            {
                var reason = plugin.Mover.Blocked(from, target, 0);
                if (ImGui.MenuItem(Loc.T("menu.moveto", Loc.T($"source.{target}")), string.Empty, false, reason == null))
                {
                    plugin.Mover.Move(from, stack, target, 0);
                    ImGui.CloseCurrentPopup();
                }

                if (reason != null)
                    ImGui.TextDisabled($"   {Loc.T(reason)}");
            }
        }
    }

    private void DrawOrganize()
    {
        var vault = plugin.Vault;
        if (vault == null)
        {
            ImGui.TextWrapped(Loc.T("login"));
            return;
        }

        Rebuild(vault);

        if (merges.Count == 0)
        {
            ImGui.TextWrapped(Loc.T("organize.none"));
            return;
        }

        ImGui.TextWrapped(Loc.T("organize.intro", merges.Sum(m => m.FreedSlots)));

        using var table = ImRaii.Table("##merges", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupColumn(Loc.T("organize.item"), ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn(Loc.T("organize.stacks"), ImGuiTableColumnFlags.WidthStretch, 0.7f);
        ImGui.TableSetupColumn(Loc.T("organize.where"), ImGuiTableColumnFlags.WidthStretch, 2.5f);
        ImGui.TableHeadersRow();

        foreach (var merge in merges)
        {
            var info = Catalog.Get(merge.Entry.ItemId);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextWrapped(DisplayName(info, merge.Entry.Hq));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{merge.CurrentStacks} → {merge.NeededStacks}");
            ImGui.TableNextColumn();
            foreach (var line in Where(vault, merge.Entry))
                ImGui.TextWrapped(line);
        }
    }

    private void DrawSettings()
    {
        var current = Loc.Languages.FirstOrDefault(l => l.Code == Config.Language).Name ?? Config.Language;
        using (var combo = ImRaii.Combo(Loc.T("settings.language"), current))
        {
            if (combo)
            {
                foreach (var (code, name) in Loc.Languages)
                {
                    if (ImGui.Selectable(name, code == Config.Language))
                        plugin.SetLanguage(code);
                }
            }
        }

        ImGui.TextWrapped(Loc.T("settings.note"));

        var openSaddlebag = Config.OpenSaddlebag;
        if (ImGui.Checkbox(Loc.T("settings.saddlebag"), ref openSaddlebag))
        {
            Config.OpenSaddlebag = openSaddlebag;
            plugin.SaveConfig();
        }

        var iconSize = Config.IconSize;
        if (ImGui.SliderFloat(Loc.T("settings.iconsize"), ref iconSize, 28, 72, "%.0f"))
        {
            Config.IconSize = iconSize;
            plugin.SaveConfig();
        }

        ImGui.Separator();
        var storeroom = Config.StoreroomMoves;
        if (ImGui.Checkbox(Loc.T("settings.storeroom"), ref storeroom))
        {
            Config.StoreroomMoves = storeroom;
            plugin.SaveConfig();
        }

        ImGui.TextWrapped(Loc.T("settings.storeroom.note"));

        var vault = plugin.Vault;
        if (vault == null)
            return;

        ImGui.Separator();
        ImGui.TextUnformatted(Loc.T("settings.cache"));
        foreach (var summary in VaultLogic.Summarize(vault))
        {
            if (ImGui.SmallButton($"{Loc.T("settings.forget")}##{summary.Source}{summary.OwnerId}"))
                plugin.Forget(summary.Source, summary.OwnerId);

            ImGui.SameLine();
            ImGui.TextUnformatted(SourceName(vault, summary.Source, summary.OwnerId));
        }
    }

    private static IEnumerable<string> Where(CharacterVault vault, VaultEntry entry) =>
        entry.Locations
            .GroupBy(l => (l.Source, l.OwnerId))
            .OrderBy(g => g.Key.Source)
            .Select(g => $"{SourceName(vault, g.Key.Source, g.Key.OwnerId)}: " +
                         string.Join(" + ", g.Select(l => l.Quantity.ToString("N0", Loc.Culture))));

    private static string SourceName(CharacterVault vault, StorageSource source, ulong owner)
    {
        var name = Loc.T($"source.{source}");
        if (source == StorageSource.RetainerInventory
            && vault.RetainerNames.TryGetValue(owner, out var retainer))
            return $"{name} ({retainer})";

        // Tells apart a personal house from an FC house.
        return source == StorageSource.Storeroom && owner != 0 ? $"{name} #{owner % 10000}" : name;
    }

    private static string DisplayName(ItemInfo info, bool hq) => hq ? $"{info.Name} (HQ)" : info.Name;

    private static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }
}
