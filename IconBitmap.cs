using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace KZip;

internal static class IconBitmap
{
    private static readonly Dictionary<ToolIcons.ToolIcon, string> Map = new()
    {
        [ToolIcons.ToolIcon.Open] = "open.png",
        [ToolIcons.ToolIcon.New] = "new.png",
        [ToolIcons.ToolIcon.Extract] = "extract.png",
        [ToolIcons.ToolIcon.Test] = "test.png",
        [ToolIcons.ToolIcon.Repair] = "repair.png",
        [ToolIcons.ToolIcon.Key] = "key.png",
        [ToolIcons.ToolIcon.Settings] = "settings.png",
        [ToolIcons.ToolIcon.Reveal] = "reveal.png",
        [ToolIcons.ToolIcon.Cancel] = "cancel.png",
    };

    private static readonly Dictionary<string, Bitmap?> Raw = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<(ToolIcons.ToolIcon, int Argb, int Size), Image> Cache = new();

    private static readonly Assembly Self = typeof(IconBitmap).Assembly;

    public static bool Available { get; private set; } = true;

    public static Image? Get(ToolIcons.ToolIcon icon, Color color, int size)
    {
        if (!Available)
        {
            return null;
        }

        var key = (icon, color.ToArgb(), size);

        if (Cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var source = LoadMask(icon);

        if (source is null)
        {
            return null;
        }

        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            var dest = new float[][]
            {
                new[] { color.R / 255f, 0f, 0f, 0f, 0f },
                new[] { 0f, color.G / 255f, 0f, 0f, 0f },
                new[] { 0f, 0f, color.B / 255f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f },
            };

            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix(dest));

            g.DrawImage(
                source,
                new Rectangle(0, 0, size, size),
                0, 0, source.Width, source.Height,
                GraphicsUnit.Pixel,
                attrs);
        }

        Cache[key] = bmp;
        return bmp;
    }

    public static void ClearCache() => Cache.Clear();

    private static Bitmap? LoadMask(ToolIcons.ToolIcon icon)
    {
        if (!Map.TryGetValue(icon, out var file))
        {
            return null;
        }

        if (Raw.TryGetValue(file, out var cached))
        {
            return cached;
        }

        Bitmap? bmp = null;

        try
        {
            var suffix = ".docs.icons.toolbar." + file;

            foreach (var name in Self.GetManifestResourceNames())
            {
                if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using var stream = Self.GetManifestResourceStream(name);

                if (stream is null)
                {
                    continue;
                }

                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;

                using var loaded = new Bitmap(ms);
                bmp = new Bitmap(loaded.Width, loaded.Height, PixelFormat.Format32bppArgb);

                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.DrawImage(loaded, 0, 0, loaded.Width, loaded.Height);
                }

                break;
            }
        }
        catch
        {
            bmp = null;
        }

        if (bmp is null)
        {
            Available = false;
        }

        Raw[file] = bmp;
        return bmp;
    }

    public static IReadOnlyList<string> ListResources()
    {
        var list = new List<string>();

        foreach (var name in Self.GetManifestResourceNames())
        {
            if (name.Contains("toolbar", StringComparison.OrdinalIgnoreCase))
            {
                list.Add(name);
            }
        }

        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }
}
