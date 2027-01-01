using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KZip;

public enum FillLayer
{
    Solid = 0,

    Gradient = 1,

    Outline = 2,

    Glass = 3,
}

public enum RimLayer
{
    None = 0,

    Solid = 1,

    Specular = 2,
}

public sealed record Material
{
    public string Name { get; init; } = "默认";

    public FillLayer Fill { get; init; } = FillLayer.Solid;

    public RimLayer Rim { get; init; } = RimLayer.Solid;

    public ShadowStyle Shadow { get; init; } = ShadowStyle.Edge;

    public int BlurSigma { get; init; }

    public int TintAlpha { get; init; } = 28;

    public bool InnerGlow { get; init; }

    public Color RimTop { get; init; } = Color.Empty;

    public Color RimBottom { get; init; } = Color.Empty;

    public static Material Default { get; } = new();

    public static Material Flat { get; } = new()
    {
        Name = "扁平化",
        Fill = FillLayer.Solid,
        Rim = RimLayer.None,
        Shadow = ShadowStyle.None,
    };

    public static Material LiquidGlass { get; } = new()
    {
        Name = "液态玻璃",
        Fill = FillLayer.Glass,
        Rim = RimLayer.Specular,
        Shadow = ShadowStyle.Soft,
        BlurSigma = 12,
        TintAlpha = 18,
        InnerGlow = true,
    };

    public static Material From(ButtonStyle style)
    {
        var fill = style.Fill switch
        {
            ButtonFill.Gradient => FillLayer.Gradient,
            ButtonFill.Outline => FillLayer.Outline,
            _ => FillLayer.Solid,
        };

        return new Material
        {
            Fill = fill,
            Rim = style.BorderWidth > 0 ? RimLayer.Solid : RimLayer.None,
            Shadow = style.Shadow,

            BlurSigma = 0,
        };
    }
}
