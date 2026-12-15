using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace EorzeanVault.UI;

/// <summary>Colours, fonts and frames that follow the look of the game's own windows.</summary>
public sealed class Theme : IDisposable
{
    public static readonly uint Gold = Rgb(0xE8, 0xD5, 0x9A);
    public static readonly uint GoldDim = Rgb(0x8C, 0x7A, 0x4E);
    public static readonly uint Text = Rgb(0xEE, 0xEE, 0xF0);
    public static readonly uint Muted = Rgb(0x9C, 0xA6, 0xB8);
    public static readonly uint FrameOuter = Rgb(0x06, 0x0A, 0x14);
    public static readonly uint FrameInner = Rgb(0x6F, 0x7E, 0x9E);
    private static readonly uint Top = Rgb(0x2B, 0x3A, 0x5C);
    private static readonly uint Bottom = Rgb(0x12, 0x19, 0x2B);

    public Theme(IDalamudPluginInterface pluginInterface)
    {
        var atlas = pluginInterface.UiBuilder.FontAtlas;
        Body = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis14));
        Title = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.TrumpGothic23));
    }

    public IFontHandle Body { get; }

    public IFontHandle Title { get; }

    public void Dispose()
    {
        Body.Dispose();
        Title.Dispose();
    }

    public static uint Rgb(byte r, byte g, byte b, byte a = 255) =>
        ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

    /// <summary>A colour with the current window transparency applied, for hand drawing.</summary>
    public static uint Fade(uint colour) => ImGui.GetColorU32(colour);

    /// <summary>Widget colours and shapes. Dispose to restore.</summary>
    public static IDisposable Push()
    {
        var colours = ImRaii.PushColor(ImGuiCol.Text, Text)
            .Push(ImGuiCol.TextDisabled, Muted)
            .Push(ImGuiCol.ChildBg, Rgb(0x0B, 0x10, 0x1D, 0xB0))
            .Push(ImGuiCol.PopupBg, Rgb(0x14, 0x1C, 0x30, 0xF8))
            .Push(ImGuiCol.Border, Rgb(0x4A, 0x58, 0x78))
            .Push(ImGuiCol.FrameBg, Rgb(0x0A, 0x0F, 0x1C))
            .Push(ImGuiCol.FrameBgHovered, Rgb(0x1C, 0x28, 0x44))
            .Push(ImGuiCol.FrameBgActive, Rgb(0x24, 0x34, 0x58))
            .Push(ImGuiCol.Button, Rgb(0x35, 0x45, 0x6B))
            .Push(ImGuiCol.ButtonHovered, Rgb(0x4A, 0x61, 0x94))
            .Push(ImGuiCol.ButtonActive, Rgb(0x28, 0x35, 0x54))
            .Push(ImGuiCol.Header, Rgb(0x35, 0x45, 0x6B))
            .Push(ImGuiCol.HeaderHovered, Rgb(0x4A, 0x61, 0x94))
            .Push(ImGuiCol.HeaderActive, Rgb(0x28, 0x35, 0x54))
            .Push(ImGuiCol.CheckMark, Gold)
            .Push(ImGuiCol.SliderGrab, GoldDim)
            .Push(ImGuiCol.SliderGrabActive, Gold)
            .Push(ImGuiCol.Separator, GoldDim)
            .Push(ImGuiCol.ScrollbarBg, Rgb(0x08, 0x0C, 0x16, 0x80))
            .Push(ImGuiCol.ScrollbarGrab, Rgb(0x57, 0x66, 0x8A))
            .Push(ImGuiCol.TitleBgActive, Top);
        var shapes = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, 4f)
            .Push(ImGuiStyleVar.ChildRounding, 4f)
            .Push(ImGuiStyleVar.PopupRounding, 4f)
            .Push(ImGuiStyleVar.GrabRounding, 4f)
            .Push(ImGuiStyleVar.ScrollbarRounding, 6f)
            .Push(ImGuiStyleVar.FrameBorderSize, 1f);
        return new Pushed(colours, shapes);
    }

    /// <summary>Blue gradient with a double edge, like a game window.</summary>
    public static void Frame(ImDrawListPtr draw, Vector2 min, Vector2 max)
    {
        var inset = new Vector2(1, 1);
        draw.AddRectFilled(min, max, Fade(Bottom), 8f);
        draw.AddRectFilledMultiColor(
            min + (inset * 4), new Vector2(max.X - 4, min.Y + ((max.Y - min.Y) * 0.55f)),
            Fade(Top), Fade(Top), Fade(Bottom), Fade(Bottom));
        draw.AddRect(min, max, Fade(FrameOuter), 8f, ImDrawFlags.None, 2f);
        draw.AddRect(min + (inset * 2), max - (inset * 2), Fade(FrameInner), 7f, ImDrawFlags.None, 1f);
    }

    private sealed class Pushed(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose()
        {
            second.Dispose();
            first.Dispose();
        }
    }
}
