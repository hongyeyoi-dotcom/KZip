using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

internal static class AppFont
{
    private static string _family = "Microsoft YaHei UI";
    private static float _size = 10f;

    private static Font? _baseMaster;

    private static Font Master => _baseMaster ??= new Font(_family, _size);

    public static Font Base
    {
        get
        {
            return (Font)Master.Clone();
        }
    }

    public static Font Title => new Font(_family, _size + 1.5f, FontStyle.Bold);

    public static Font Mono => new Font("Consolas", _size);

    public const string DefaultFamily = "Microsoft YaHei UI";

    public const float DefaultSize = 10f;

    public static string Family => _family;

    public static float Size => _size;

    public static int LineHeight => MeasureLine(0);

    public static int RowHeight => MeasureLine(6);

    public static int InputHeight => MeasureLine(7);

    public static int ButtonHeight => MeasureLine(10);

    public static int Gap => Math.Max(4, (int)Math.Round(_size * 0.8f));

    public static int Pad => Math.Max(6, (int)Math.Round(_size * 1.2f));

    public static int MinGap => 4;

    public static int FullWidthChar => TextRenderer.MeasureText("国", Master).Width;

    private static int MeasureLine(int extra) =>
        TextRenderer.MeasureText(
            "Ag国",
            Master,
            new Size(4000, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + extra;

    public static void Reload(string? family, float size)
    {
        _baseMaster?.Dispose();
        _baseMaster = null;
        if (!string.IsNullOrWhiteSpace(family))
        {
            _family = family;
        }

        if (size >= 6f && size <= 24f)
        {
            _size = size;
        }
    }

    public static string[] ChineseFontFamilies()
    {
        try
        {
            using var col = new InstalledFontCollection();
            using var fallback = new Font(FontFamily.GenericSansSerif, 12f);
            var fallbackW = TextRenderer.MeasureText("国", fallback).Width;

            return col.Families
                .Select(f => f.Name)
                .Where(name =>
                {
                    try
                    {
                        using var probe = new Font(name, 12f);
                        var w = TextRenderer.MeasureText("国", probe).Width;
                        return Math.Abs(w - fallbackW) > 2;
                    }
                    catch
                    {
                        return false;
                    }
                })
                .OrderBy(n => n, StringComparer.CurrentCulture)
                .ToArray();
        }
        catch
        {
            return new[] { _family };
        }
    }
}
