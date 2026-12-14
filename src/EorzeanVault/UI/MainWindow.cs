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
    private readonly HashSet<(StorageSource, ulong)> hidden = [];
    private string search = string.Empty;
    private uint category;
    private Sort sort = Sort.Name;
    private bool selectVaultTab;

    private int builtRevision = -1;
    private bool dirty = true;
    private List<VaultEntry> entries = [];
    private VaultEntry? menuEntry;
    private bool openMenu;
    private List<(uint Id, string Name)> categories = [];
    private List<MergeSuggestion> merges = [];

    public MainWindow(Plugin plugin)
        : base("Eorzean Vault###EorzeanVaultMain")
    {
        this.plugin = plugin;
        Size = new Vector2(820, 560);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(620, 360) };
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

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.vault")}###vault", vaultFlags))
        {
            if (tab)
                DrawVault();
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

    private void Rebuild(CharacterVault vault)
    {
        if (!dirty && builtRevision == plugin.Revision)
            return;

        dirty = false;
        builtRevision = plugin.Revision;

        var all = VaultLogic.Build(vault, c => !hidden.Contains((c.Source, c.OwnerId)), Config.CombineStacks);

        categories = all
            .Select(e => Catalog.Get(e.ItemId))
            .Where(i => i.CategoryId != 0)
            .Select(i => (i.CategoryId, i.Category))
            .Distinct()
            .OrderBy(c => c.Category, StringComparer.CurrentCulture)
            .ToList();

        var filtered = all.Where(e =>
        {
            var info = Catalog.Get(e.ItemId);
            return (category == 0 || info.CategoryId == category)
                   && (search.Length == 0 || info.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        });

        var byName = StringComparer.Create(Loc.Culture, true);
        entries = (sort switch
        {
            Sort.Quantity => filtered.OrderByDescending(e => e.Quantity),
            Sort.Level => filtered.OrderByDescending(e => Catalog.Get(e.ItemId).ItemLevel),
            Sort.Category => filtered.OrderBy(e => Catalog.Get(e.ItemId).Category, byName),
            _ => filtered.OrderBy(e => Catalog.Get(e.ItemId).Name, byName),
        }).ThenBy(e => Catalog.Get(e.ItemId).Name, byName).ThenBy(e => e.Hq).ToList();

        merges = VaultLogic.FindMerges(
            VaultLogic.Build(vault, _ => true, true),
            id => Catalog.Get(id).StackSize);
    }

    private void DrawVault()
    {
        var vault = plugin.Vault;
        if (vault == null)
        {
            ImGui.TextWrapped(Loc.T("login"));
            return;
        }

        Rebuild(vault);

        using (var side = ImRaii.Child("##sources", new Vector2(230 * ImGuiHelpers.GlobalScale, 0), true))
        {
            if (side)
                DrawSources(vault);
        }

        ImGui.SameLine();

        using var main = ImRaii.Child("##main", Vector2.Zero);
        if (!main)
            return;

        DrawToolbar();
        ImGui.TextDisabled(Loc.T("count", entries.Count));

        if (plugin.Mover.Status is { } status)
        {
            var color = status.Failed ? new Vector4(1f, 0.55f, 0.42f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f);
            ImGui.TextColored(color, Loc.T(status.Key));
        }

        using var list = ImRaii.Child("##items", Vector2.Zero);
        if (!list)
            return;

        if (entries.Count == 0)
            ImGui.TextWrapped(Loc.T("empty"));
        else if (Config.GridView)
            DrawGrid(vault);
        else
            DrawList(vault);

        DrawMoveMenu(vault);
    }

    private void DrawSources(CharacterVault vault)
    {
        ImGui.TextUnformatted(Loc.T("storage"));
        ImGui.Separator();

        var summaries = VaultLogic.Summarize(vault);
        foreach (var source in Enum.GetValues<StorageSource>())
        {
            var found = summaries.Where(s => s.Source == source).ToList();
            if (found.Count == 0)
            {
                ImGui.TextDisabled(Loc.T($"source.{source}"));
                Tooltip(Loc.T($"hint.{source}"));
                ImGui.TextDisabled($"   {Loc.T("never")}");
                continue;
            }

            foreach (var summary in found)
            {
                var key = (summary.Source, summary.OwnerId);
                var shown = !hidden.Contains(key);
                if (ImGui.Checkbox($"{SourceName(vault, source, summary.OwnerId)}##{source}{summary.OwnerId}", ref shown))
                {
                    if (shown)
                        hidden.Remove(key);
                    else
                        hidden.Add(key);
                    dirty = true;
                }

                Tooltip(Loc.T("updated", summary.UpdatedUtc.ToLocalTime()));
                ImGui.TextDisabled($"   {summary.Used}/{summary.Capacity}");
            }
        }
    }

    private void DrawToolbar()
    {
        var width = 180 * ImGuiHelpers.GlobalScale;

        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##search", Loc.T("search"), ref search, 100))
            dirty = true;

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

        var combineStacks = Config.CombineStacks;
        if (ImGui.Checkbox(Loc.T("combine"), ref combineStacks))
        {
            Config.CombineStacks = combineStacks;
            plugin.SaveConfig();
            dirty = true;
        }

        ImGui.SameLine();
        var grid = Config.GridView;
        if (ImGui.Checkbox(Loc.T("grid"), ref grid))
        {
            Config.GridView = grid;
            plugin.SaveConfig();
        }
    }

    private void DrawGrid(CharacterVault vault)
    {
        var size = new Vector2(Config.IconSize * ImGuiHelpers.GlobalScale);
        var spacing = ImGui.GetStyle().ItemSpacing;
        var columns = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing.X) / (size.X + spacing.X)));
        var rows = (entries.Count + columns - 1) / columns;

        // Only the visible rows are drawn, so very large vaults stay light.
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(rows, size.Y + spacing.Y);
        while (clipper.Step())
        {
            for (var row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var index = (row * columns) + column;
                    if (index >= entries.Count)
                        break;

                    if (column > 0)
                        ImGui.SameLine();

                    DrawTile(vault, entries[index], size);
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
        DrawIcon(info.Icon, entry.Hq, size);
        ItemInteraction(vault, entry, info);

        if (entry.Quantity > 1)
        {
            var text = entry.Quantity >= 10000 ? $"{entry.Quantity / 1000}k" : entry.Quantity.ToString();
            var corner = position + size - ImGui.CalcTextSize(text) - new Vector2(2, 0);
            var draw = ImGui.GetWindowDrawList();
            draw.AddText(corner + Vector2.One, 0xFF000000, text);
            draw.AddText(corner, 0xFFFFFFFF, text);
        }
    }

    private void DrawList(CharacterVault vault)
    {
        var size = new Vector2(ImGui.GetTextLineHeightWithSpacing());
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(entries.Count, size.Y + ImGui.GetStyle().ItemSpacing.Y);
        while (clipper.Step())
        {
            for (var row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var entry = entries[row];
                var info = Catalog.Get(entry.ItemId);
                DrawIcon(info.Icon, entry.Hq, size);
                ImGui.SameLine();
                ImGui.TextUnformatted($"{DisplayName(info, entry.Hq)}  x{entry.Quantity.ToString("N0", Loc.Culture)}");
                ItemInteraction(vault, entry, info);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private static void DrawIcon(uint icon, bool hq, Vector2 size)
    {
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon, hq)).GetWrapOrEmpty();
        ImGui.Image(texture.Handle, size);
    }

    private void ItemInteraction(CharacterVault vault, VaultEntry entry, ItemInfo info)
    {
        if (!ImGui.IsItemHovered())
            return;

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            menuEntry = entry;
            openMenu = true;
        }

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
        if (source is StorageSource.RetainerInventory or StorageSource.RetainerEquipment
            && vault.RetainerNames.TryGetValue(owner, out var retainer))
            return $"{name} ({retainer})";

        // Tells apart a personal house from an FC house.
        return source == StorageSource.Storeroom ? $"{name} #{owner % 10000}" : name;
    }

    private static string DisplayName(ItemInfo info, bool hq) => hq ? $"{info.Name} (HQ)" : info.Name;

    private static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(text);
    }
}
