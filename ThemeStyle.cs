using System;
using System.Drawing;

namespace KZip;

public enum ButtonFill
{
    Solid = 0,

    Gradient = 1,

    Outline = 2,
}

public enum ButtonGlyphTint
{
    FollowText = 0,

    FollowAccent = 1,

    Original = 2,
}

public enum RadiusMode
{
    Fixed = 0,

    Square = 1,

    Pill = 2,
}

public enum ShadowStyle
{
    None = 0,

    Edge = 1,

    Soft = 2,
}

public sealed record ButtonStyle
{
    public string Name { get; init; } = "默认";

    public int CornerRadius { get; init; } = 4;

    public RadiusMode Radius { get; init; } = RadiusMode.Fixed;

    public int BorderWidth { get; init; } = 1;

    public ButtonFill Fill { get; init; } = ButtonFill.Solid;

    public bool UseGradient { get; init; }

    public Color GradientTop { get; init; } = Color.Empty;

    public ButtonGlyphTint GlyphTint { get; init; } = ButtonGlyphTint.FollowText;

    public ShadowStyle Shadow { get; init; } = ShadowStyle.Edge;

    public int Spacing { get; init; } = 1;

    public int FocusRing { get; init; } = 1;

    public Material? Material { get; init; }

    public Material ResolveMaterial() => Material ?? Material.From(this);

    public int ResolveRadius(int height)
    {
        var h = Math.Max(0, height);

        return Radius switch
        {
            RadiusMode.Square => 0,
            RadiusMode.Pill => h / 2,
            _ => Math.Max(0, CornerRadius),
        };
    }

    public int HorizontalPadding => Spacing switch
    {
        <= 0 => 8,
        1 => 12,
        2 => 18,
        _ => 24,
    };

    public static ButtonStyle Default { get; } = new();

    public static ButtonStyle Flat { get; } = new()
    {
        Name = "扁平化",
        Radius = RadiusMode.Square,
        CornerRadius = 0,
        BorderWidth = 1,
        Fill = ButtonFill.Solid,
        UseGradient = false,
        Shadow = ShadowStyle.None,
        Spacing = 2,
        FocusRing = 1,
        Material = Material.Flat,
    };
}

public sealed record ToolbarStyle
{
    public string Name { get; init; } = "默认";

    public int IconSize { get; init; } = 32;

    public bool ShowText { get; init; } = true;

    public bool ShowSeparator { get; init; } = true;

    public int Height { get; init; } = 67;

    public Color BackgroundOverride { get; init; } = Color.Empty;

    public IconSet IconSet { get; init; } = IconSet.Line;

    public static ToolbarStyle Default { get; } = new();
}

public enum WallpaperMode
{
    Fill = 0,

    Fit = 1,

    Stretch = 2,

    Tile = 3,

    Center = 4,
}

public sealed record Wallpaper
{
    public string Path { get; init; } = "";

    public WallpaperMode Mode { get; init; } = WallpaperMode.Fill;

    public int Opacity { get; init; } = 100;

    public bool Blur { get; init; }

    public bool IsUsable =>
        Path.Length > 0 && System.IO.File.Exists(Path);
}

public sealed record WindowStyle
{
    public string Name { get; init; } = "系统边框";

    public bool Borderless { get; init; }

    public int TitleBarHeight { get; init; }

    public Color TitleBarBack { get; init; } = Color.Empty;

    public Color TitleBarText { get; init; } = Color.Empty;

    public int CornerRadius { get; init; }

    public bool ShowTitleText { get; init; } = true;

    public static WindowStyle Default { get; } = new();
}
