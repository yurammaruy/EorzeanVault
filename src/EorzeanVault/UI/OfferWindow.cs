using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using EorzeanVault.Core;
using EorzeanVault.Game;
using EorzeanVault.Localization;

namespace EorzeanVault.UI;

/// <summary>
/// Appears by itself at a vendor or at expert delivery when there is something marked for it,
/// lists the items and acts only when told to.
/// </summary>
public sealed class OfferWindow : Window
{
    private readonly Plugin plugin;
    private ItemMark offer;
    private bool dismissed;
    private System.Collections.Generic.List<Target> targets = [];

    public OfferWindow(Plugin plugin)
        : base("Eorzean Vault###EorzeanVaultOffer", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        Position = new Vector2(320, 220);
        PositionCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = false;
        ShowCloseButton = false;
    }

    public override void PreOpenCheck() => IsOpen = true;

    public override bool DrawConditions()
    {
        var bulk = plugin.Bulk;
        var now = bulk.VendorOpen ? ItemMark.Sell : bulk.DeliveryOpen ? ItemMark.Seals : ItemMark.None;

        // Delivering opens other windows on top of the list; keep showing progress meanwhile.
        if (bulk.Running && offer != ItemMark.None)
            return true;

        if (now != offer)
        {
            offer = now;
            dismissed = false;
        }

        if (offer == ItemMark.None || dismissed)
            return false;

        targets = plugin.Targets(offer);
        return targets.Count > 0;
    }

    public override void Draw()
    {
        var bulk = plugin.Bulk;
        if (bulk.Running)
        {
            ImGui.TextUnformatted(Loc.T(bulk.Message ?? "bulk.running"));
            ImGui.TextDisabled($"{bulk.Done}/{bulk.Total}");
            if (ImGui.Button(Loc.T("bulk.stop")))
                bulk.Stop();
            return;
        }

        ImGui.TextUnformatted(Loc.T($"offer.{offer}", targets.Count));
        var height = System.Math.Min(targets.Count, 8) * ImGui.GetTextLineHeightWithSpacing();
        using (var list = ImRaii.Child("##offered", new Vector2(320 * ImGuiHelpers.GlobalScale, height + 8)))
        {
            if (list)
            {
                foreach (var target in targets)
                {
                    var name = plugin.Catalog.Get(target.ItemId).Name;
                    ImGui.TextUnformatted(target.Hq ? $"{name} (HQ)" : name);
                }
            }
        }

        if (bulk.Message is { } message)
            ImGui.TextDisabled(Loc.T(message));

        using (ImRaii.Disabled(targets.Count == 0))
        {
            if (ImGui.Button(Loc.T($"bulk.{offer}")))
                plugin.RunOnGame(() => bulk.Start(offer, targets.ToList()));
        }

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("offer.later")))
            dismissed = true;
    }
}
