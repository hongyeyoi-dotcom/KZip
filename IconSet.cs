using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KZip;

public enum IconSet
{
    Line = 0,

    Solid = 1,

    Badge = 2,

    Photo = 3,
}

internal static class IconSetRegistry
{
    internal delegate void Painter(Graphics g, ToolIcons.ToolIcon icon, Color color, float baseSize);

    private sealed record Entry(string DisplayName, Painter Paint);

    private static readonly Dictionary<IconSet, Entry> Entries = new()
    {
        [IconSet.Line] = new Entry("经典线条", ToolIcons.PaintLine),
        [IconSet.Solid] = new Entry("实心线条 A 版", ToolIconsExtra.PaintLineA),
        [IconSet.Badge] = new Entry("双色实心 C 版", ToolIconsExtra.PaintFilled),
        [IconSet.Photo] = new Entry("美术资源（AI 位图）", ToolIcons.PaintPhoto),
    };

    public static IReadOnlyList<(IconSet Value, string Name)> All { get; } =
        new List<(IconSet, string)>
        {
            (IconSet.Line, Entries[IconSet.Line].DisplayName),
            (IconSet.Solid, Entries[IconSet.Solid].DisplayName),
            (IconSet.Badge, Entries[IconSet.Badge].DisplayName),
            (IconSet.Photo, Entries[IconSet.Photo].DisplayName),
        };

    public static IconSet Parse(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return IconSet.Line;
        }

        foreach (var (value, display) in All)
        {
            if (string.Equals(display, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return IconSet.Line;
    }

    public static string NameOf(IconSet set) =>
        Entries.TryGetValue(set, out var e) ? e.DisplayName : "经典线条";

    public static void Paint(Graphics g, IconSet set, ToolIcons.ToolIcon icon, Color color, float baseSize)
    {
        var painter = Entries.TryGetValue(set, out var e) ? e.Paint : ToolIcons.PaintLine;
        painter(g, icon, color, baseSize);
    }
}
