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

    private enum Show { All, Extractable, Ready, Marked }

    private readonly Plugin plugin;
    private const string Payload = "EVAULT_ITEM";

    private readonly HashSet<StorageSource> hidden = [];
    private (VaultEntry Entry, Location From)? dragged;
    private string search = string.Empty;
    private uint category;
    private Sort sort = Sort.Name;
    private Show show = Show.All;
    private List<Target> trashTargets = [];
    private List<Target> extractTargets = [];
    private int sellCount;
    private int sealsCount;
    private ItemMark? askConfirm;
    private (ItemMark Mark, List<Target> Targets)? confirming;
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
    private int extractMarked;

    public MainWindow(Plugin plugin)
        : base(
            "Eorzean Vault###EorzeanVaultMain",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoBackground)
    {
        this.plugin = plugin;
        Size = new Vector2(860, 780);
        Position = new Vector2(0, 0);
        PositionCondition = ImGuiCond.FirstUseEver;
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

    /// <summary>Steps aside only if a game window would be drawn under it.</summary>
    public override bool DrawConditions() =>
        !plugin.Ui.Overlaps(Rect.X, Rect.Y, Rect.Z, Rect.W);

    /// <summary>Where the window was last drawn: x, y, width, height.</summary>
    internal Vector4 Rect { get; private set; }

    public override void Draw()
    {
        using var theme = Theme.Push();
        using var font = plugin.Fonts.Body.Push();
        DrawChrome();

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

        var vault = plugin.Vault;
        var mainSlots = vault == null ? (Used: 0, Capacity: 0) : VaultLogic.Slots(vault, false);
        var remoteSlots = vault == null ? (Used: 0, Capacity: 0) : VaultLogic.Slots(vault, true);

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.vault")} {mainSlots.Used}/{mainSlots.Capacity}###vault", vaultFlags))
        {
            if (tab)
                DrawVault(false);
        }

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.remote")} {remoteSlots.Used}/{remoteSlots.Capacity}###remote", remoteFlags))
        {
            if (tab)
                DrawVault(true);
        }

        using (var tab = ImRaii.TabItem($"{Loc.T("tab.settings")}###settings"))
        {
            if (tab)
                DrawSettings();
        }
    }

    /// <summary>Game-style frame, title and close button.</summary>
    private void DrawChrome()
    {
        var position = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        Rect = new Vector4(position.X, position.Y, size.X, size.Y);
        Theme.Frame(ImGui.GetWindowDrawList(), position, position + size);

        var scale = ImGuiHelpers.GlobalScale;
        var top = ImGui.GetCursorPos();
        using (plugin.Fonts.Title.Push())
        {
            ImGui.SetCursorPos(top + new Vector2(6 * scale, 0));
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Gold);
            ImGui.TextUnformatted("Eorzean Vault");
            ImGui.PopStyleColor();
        }

        (int Used, int Capacity)? total = plugin.Vault is { } v ? Totals(v) : null;
        if (total is { } sum)
        {
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Muted);
            ImGui.TextUnformatted($"  {Loc.T("total.all")}: {sum.Used}/{sum.Capacity}");
            ImGui.PopStyleColor();
        }

        // The title doubles as the handle for moving the window.
        ImGui.SetCursorPos(top);
        ImGui.InvisibleButton("##drag", new Vector2(Math.Max(1, ImGui.GetContentRegionAvail().X - (34 * scale)), 26 * scale));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);

        ImGui.SameLine();
        if (ImGui.Button("X", new Vector2(26 * scale, 26 * scale)))
            IsOpen = false;

        ImGui.Separator();
    }

    private static (int Used, int Capacity) Totals(CharacterVault vault)
    {
        var a = VaultLogic.Slots(vault, false);
        var b = VaultLogic.Slots(vault, true);
        return (a.Used + b.Used, a.Capacity + b.Capacity);
    }

    private List<VaultEntry> Arrange(List<VaultEntry> all)
    {
        var filtered = all.Where(e =>
        {
            var info = Catalog.Get(e.ItemId);
            return (category == 0 || info.CategoryId == category)
                   && (search.Length == 0 || info.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                   && ShowEntry(e);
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

    private bool ShowEntry(VaultEntry e) => show switch
    {
        Show.Extractable => Catalog.Rules(e.ItemId).Extractable && e.Locations.Any(l => Marks.Actionable(l.Source)),
        Show.Ready => Catalog.Rules(e.ItemId).Extractable && e.Locations.Any(l => Marks.Actionable(l.Source) && l.FullySpiritbonded),
        Show.Marked => plugin.Vault != null && Marks.Of(plugin.Vault, e.ItemId, e.Hq) != ItemMark.None,
        _ => true,
    };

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
                Config.CombinePanelStacks,
                panel.Source == StorageSource.Armoury && Config.HideGearSetItems ? i => !i.GearSet : null)));

        trashTargets = plugin.Targets(ItemMark.Trash);
        extractTargets = plugin.Targets(ItemMark.Extract);
        sellCount = plugin.Targets(ItemMark.Sell).Count;
        sealsCount = plugin.Targets(ItemMark.Seals).Count;

        extractMarked = Marks.Count(vault, ItemMark.Extract);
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

        if (plugin.Bulk.Running)
        {
            ImGui.TextColored(new Vector4(0.55f, 0.9f, 0.55f, 1f), $"{Loc.T(plugin.Bulk.Message ?? "bulk.running")} {plugin.Bulk.Done}/{plugin.Bulk.Total}");
            ImGui.SameLine();
            if (ImGui.SmallButton(Loc.T("bulk.stop")))
                plugin.Bulk.Stop();
        }
        else if (plugin.Bulk.Message is { } bulkMessage)
        {
            ImGui.TextColored(
                plugin.Bulk.Failed ? new Vector4(1f, 0.55f, 0.42f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f),
                Loc.T(bulkMessage));
        }
        else if (plugin.Mover.Status is { } status)
        {
            var color = status.Failed ? new Vector4(1f, 0.55f, 0.42f, 1f) : new Vector4(0.55f, 0.9f, 0.55f, 1f);
            ImGui.TextColored(color, Loc.T(status.Key));
        }
        else
        {
            ImGui.TextDisabled(Loc.T(remoteTab ? "panel.help.remote" : "panel.help"));
        }

        var barHeight = remoteTab ? 0f : 40 * ImGuiHelpers.GlobalScale;
        using (var area = ImRaii.Child("##panels", new Vector2(0, -barHeight), false, ImGuiWindowFlags.NoBackground))
        {
            if (area)
                DrawPanels(vault);

            DrawMoveMenu(vault);
        }

        if (!remoteTab)
            DrawBulkBar();

        DrawConfirm();

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            dragged = null;
    }

    private void DrawBulkBar()
    {
        ImGui.Separator();
        using (ImRaii.Disabled(plugin.Bulk.Running))
        {
            if (ImGui.Button($"{Loc.T("bar.trash")} ({trashTargets.Count})"))
                askConfirm = ItemMark.Trash;
            Tooltip(Loc.T("bar.trash.tip"));

            ImGui.SameLine();
            if (ImGui.Button($"{Loc.T("bar.extract")} ({extractTargets.Count}/{extractMarked})"))
                askConfirm = ItemMark.Extract;
            Tooltip(Loc.T("bar.extract.tip"));
        }

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("bar.markready")) && plugin.Vault is { } v)
        {
            var added = Marks.MarkReady(v, id => Catalog.Rules(id).Extractable);
            plugin.MarksChanged();
            plugin.Mover.Reject(added == 0 ? "bar.markready.none" : "bar.markready.done");
        }

        Tooltip(Loc.T("bar.markready.tip"));

        ImGui.SameLine();
        ImGui.TextDisabled(Loc.T("bar.pending", sellCount, sealsCount));
    }

    private void DrawConfirm()
    {
        if (askConfirm is { } mark)
        {
            askConfirm = null;
            var list = mark == ItemMark.Trash ? trashTargets : extractTargets;
            if (list.Count == 0)
            {
                plugin.Mover.Reject($"bar.none.{mark}");
            }
            else
            {
                confirming = (mark, list.ToList());
                ImGui.OpenPopup("##confirm");
            }
        }

        using var modal = ImRaii.PopupModal("##confirm", ImGuiWindowFlags.AlwaysAutoResize);
        if (!modal || confirming is not { } ask)
            return;

        ImGui.TextUnformatted(Loc.T($"confirm.{ask.Mark}", ask.Targets.Count));
        using (var list = ImRaii.Child("##confirmlist", new Vector2(360 * ImGuiHelpers.GlobalScale, Math.Min(ask.Targets.Count, 10) * ImGui.GetTextLineHeightWithSpacing() + 8)))
        {
            if (list)
            {
                foreach (var target in ask.Targets)
                {
                    var info = Catalog.Get(target.ItemId);
                    ImGui.TextUnformatted(DisplayName(info, target.Hq));
                }
            }
        }

        if (ask.Mark == ItemMark.Trash)
            ImGui.TextColored(new Vector4(1f, 0.55f, 0.42f, 1f), Loc.T("confirm.irreversible"));

        if (ImGui.Button(Loc.T("confirm.yes")))
        {
            var mark2 = ask.Mark;
            var targets = ask.Targets;
            plugin.RunOnGame(() => plugin.Bulk.Start(mark2, targets));
            confirming = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("confirm.no")))
        {
            confirming = null;
            ImGui.CloseCurrentPopup();
        }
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
        ImGui.TextDisabled(summary == null ? Loc.T("never") : PanelCount(vault, panel, summary));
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

    private string PanelCount(CharacterVault vault, Panel panel, SourceSummary summary)
    {
        if (panel.Source != StorageSource.Armoury || !Config.HideGearSetItems)
            return $"{summary.Used}/{summary.Capacity}";

        // Gear set pieces are shown apart, so the rest is what the player can still fill.
        var sets = vault.Containers.Values
            .Where(c => c.Source == StorageSource.Armoury)
            .Sum(c => c.Items.Count(i => i.GearSet));
        return $"{summary.Used - sets}/{summary.Capacity}  |  {Loc.T("panel.sets", sets)}  |  {Loc.T("panel.free", summary.Capacity - summary.Used)}";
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
        ImGui.SetNextItemWidth(width);
        using (var combo = ImRaii.Combo($"{Loc.T("show")}##show", Loc.T($"show.{show}")))
        {
            if (combo)
            {
                foreach (var option in Enum.GetValues<Show>())
                {
                    if (ImGui.Selectable(Loc.T($"show.{option}"), option == show))
                    {
                        show = option;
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

        DrawBadges(vault, entry, draw, position, size);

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
            OpenGameMenu(entry);

        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(DisplayName(info, entry.Hq));
        ImGui.TextDisabled(info.Category);
        ImGui.TextUnformatted(Loc.T("tooltip.total", entry.Quantity));
        ImGui.TextUnformatted(Loc.T("tooltip.ilvl", info.ItemLevel));
        DrawDetails(entry);
        ImGui.Separator();
        foreach (var line in Where(vault, entry))
            ImGui.TextUnformatted(line);
        ImGui.Separator();
        ImGui.TextDisabled(Loc.T("tooltip.click"));
    }

    /// <summary>Marks and spiritbond over a tile.</summary>
    private void DrawBadges(CharacterVault vault, VaultEntry entry, ImDrawListPtr draw, Vector2 position, Vector2 size)
    {
        var marks = Marks.Of(vault, entry.ItemId, entry.Hq);
        var radius = Math.Max(5f, size.X * 0.14f);
        var anchor = position + new Vector2(radius + 1, radius + 1);
        var step = radius * 2.1f;

        void Next() => anchor.X += step;

        if ((marks & ItemMark.Sell) != 0)
        {
            Coin(draw, anchor, radius, Theme.Rgb(0xF2, 0xC8, 0x3C));
            Next();
        }

        if ((marks & ItemMark.Seals) != 0)
        {
            Coin(draw, anchor, radius, Theme.Rgb(0x6F, 0xB4, 0xFF));
            Next();
        }

        if ((marks & ItemMark.Trash) != 0)
        {
            Bin(draw, anchor, radius);
            Next();
        }

        if ((marks & ItemMark.Extract) != 0)
            Gem(draw, anchor, radius);

        // Spiritbond, for what can be extracted.
        var best = entry.Locations.Where(l => Marks.Actionable(l.Source)).Select(l => l.Spiritbond).DefaultIfEmpty(0).Max();
        if (best > 0 && Catalog.Rules(entry.ItemId).Extractable)
        {
            var ready = best >= 10000;
            var text = ready ? "100%" : $"{best / 100}%";
            var at = position + new Vector2(2, size.Y - ImGui.GetTextLineHeight());
            draw.AddText(at + Vector2.One, 0xFF000000, text);
            draw.AddText(at, ready ? Theme.Rgb(0xD9, 0x9B, 0xFF) : 0xFFC8C8C8, text);
            if (ready)
                draw.AddRect(position, position + size, Theme.Rgb(0xB0, 0x6B, 0xFF), 2f, ImDrawFlags.None, 2f);
        }
    }

    private static void Coin(ImDrawListPtr draw, Vector2 centre, float radius, uint colour)
    {
        draw.AddCircleFilled(centre, radius, 0xFF101010);
        draw.AddCircleFilled(centre, radius - 1.5f, colour);
        draw.AddCircle(centre, radius * 0.55f, Theme.Rgb(0x80, 0x5A, 0x10), 12, 1.2f);
    }

    private static void Bin(ImDrawListPtr draw, Vector2 centre, float radius)
    {
        draw.AddCircleFilled(centre, radius, 0xFF101010);
        var w = radius * 0.62f;
        var h = radius * 0.7f;
        var grey = Theme.Rgb(0xD0, 0xD4, 0xDC);
        draw.AddRectFilled(centre + new Vector2(-w, -h * 0.35f), centre + new Vector2(w, h), grey, 1.5f);
        draw.AddRectFilled(centre + new Vector2(-w - 1, -h * 0.75f), centre + new Vector2(w + 1, -h * 0.45f), grey);
        draw.AddRectFilled(centre + new Vector2(-w * 0.35f, -h), centre + new Vector2(w * 0.35f, -h * 0.75f), grey);
    }

    private static void Gem(ImDrawListPtr draw, Vector2 centre, float radius)
    {
        draw.AddCircleFilled(centre, radius, 0xFF101010);
        var r = radius * 0.8f;
        draw.AddQuadFilled(
            centre + new Vector2(0, -r), centre + new Vector2(r, 0), centre + new Vector2(0, r), centre + new Vector2(-r, 0),
            Theme.Rgb(0xB0, 0x6B, 0xFF));
    }

    /// <summary>The game's own right-click menu where the game can open it, ours elsewhere.</summary>
    private void OpenGameMenu(VaultEntry entry)
    {
        foreach (var from in entry.Locations)
        {
            uint? addon = from.Source switch
            {
                StorageSource.Inventory or StorageSource.Armoury => 0u,
                StorageSource.Saddlebag or StorageSource.PremiumSaddlebag => plugin.Ui.AgentAddon(FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentId.InventoryBuddy),
                StorageSource.RetainerInventory when plugin.ActiveRetainer == from.OwnerId =>
                    plugin.Ui.AgentAddon(FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentId.Retainer),
                _ => null,
            };

            if (addon != null && plugin.Ui.OpenItemMenu(from.Container, from.Slot, entry.ItemId, addon.Value))
                return;
        }

        OpenMenu(entry);
    }

    /// <summary>What the game's own item window would show: description, requirements, stats.</summary>
    private void DrawDetails(VaultEntry entry)
    {
        var detail = Catalog.Details(entry.ItemId);
        var wrap = 380 * ImGuiHelpers.GlobalScale;
        ImGui.Separator();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);

        if (detail.Description.Length > 0)
        {
            ImGui.TextUnformatted(detail.Description);
            ImGui.Spacing();
        }

        foreach (var (key, args) in detail.Lines)
            ImGui.TextUnformatted(Loc.T(key, args));

        foreach (var (name, value, bonus) in detail.Stats)
        {
            var extra = entry.Hq && bonus != 0 ? $"  (+{bonus} HQ)" : string.Empty;
            ImGui.TextUnformatted($"{name} +{value}{extra}");
        }

        var bond = entry.Locations.Where(l => Marks.Actionable(l.Source)).Select(l => l.Spiritbond).DefaultIfEmpty(0).Max();
        if (bond > 0 && Catalog.Rules(entry.ItemId).Extractable)
            ImGui.TextUnformatted(Loc.T("detail.spiritbond", bond / 100));

        ImGui.PopTextWrapPos();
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

        var rules = Catalog.Rules(entry.ItemId);
        var marked = Marks.Of(vault, entry.ItemId, entry.Hq);
        foreach (var (mark, applies) in new[]
                 {
                     (ItemMark.Sell, rules.Sellable), (ItemMark.Seals, rules.SealsEligible),
                     (ItemMark.Trash, rules.Discardable), (ItemMark.Extract, rules.Extractable),
                 })
        {
            var on = (marked & mark) != 0;
            if ((applies || on) && ImGui.MenuItem(Loc.T($"{(on ? "unmark" : "mark")}.{mark}")))
                plugin.ToggleMark(entry.ItemId, entry.Hq, mark);
        }

        ImGui.Separator();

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

        var inventoryKey = Config.ReplaceInventoryKey;
        if (ImGui.Checkbox(Loc.T("settings.inventorykey"), ref inventoryKey))
        {
            Config.ReplaceInventoryKey = inventoryKey;
            plugin.SaveConfig();
        }

        ImGui.TextDisabled(Loc.T("settings.inventorykey.note"));

        var hideSets = Config.HideGearSetItems;
        if (ImGui.Checkbox(Loc.T("settings.hidesets"), ref hideSets))
        {
            Config.HideGearSetItems = hideSets;
            plugin.SaveConfig();
            dirty = true;
        }

        ImGui.TextDisabled(Loc.T("settings.hidesets.note"));

        var autoTrash = Config.AutoTrashMaterials;
        if (ImGui.Checkbox(Loc.T("settings.autotrash"), ref autoTrash))
        {
            Config.AutoTrashMaterials = autoTrash;
            plugin.SaveConfig();
            plugin.RecheckAuto();
        }

        ImGui.TextDisabled(Loc.T("settings.autotrash.note"));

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
