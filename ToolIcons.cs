using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KZip;

internal static class ToolIcons
{
    public const int Size = 16;

    public const int ToolbarSize = 32;

    private const float BaseSize = 16f;

    private static readonly Dictionary<(ToolIcon Icon, int Argb, int Size, IconSet Set), Image> Cache = new();

    public enum ToolIcon
    {
        Open,
        New,
        Extract,
        Test,
        Repair,
        Key,
        Settings,
        Reveal,
        Cancel,
    }

    public static Image Get(ToolIcon icon, Color color, int size = Size, IconSet iconSet = IconSet.Line)
    {
        var key = (icon, color.ToArgb(), size, iconSet);
        if (Cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        if (iconSet == IconSet.Photo)
        {
            var photo = IconBitmap.Get(icon, color, size);

            if (photo is not null)
            {
                Cache[key] = photo;
                return photo;
            }
        }

        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Smooth;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Color.Transparent);

            var s = size / (float)BaseSize;
            g.ScaleTransform(s, s);

            IconSetRegistry.Paint(g, iconSet, icon, color, BaseSize);
        }

        Cache[key] = bmp;
        return bmp;
    }

    public static void ClearCache()
    {
        Cache.Clear();
        IconBitmap.ClearCache();
    }

    private static SmoothingMode Smooth => SmoothingMode.AntiAlias;

    internal static void PaintPhoto(Graphics g, ToolIcon icon, Color color, float baseSize) =>
        PaintLine(g, icon, color, baseSize);

    internal static void PaintLine(Graphics g, ToolIcon icon, Color c, float baseSize)
    {
        using var pen = new Pen(c, 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(c);

        switch (icon)
        {
            case ToolIcon.Open: DrawOpen(g, pen, brush); break;
            case ToolIcon.New: DrawNew(g, pen, brush); break;
            case ToolIcon.Extract: DrawExtract(g, pen, brush); break;
            case ToolIcon.Test: DrawTest(g, pen, brush); break;
            case ToolIcon.Repair: DrawRepair(g, pen, brush); break;
            case ToolIcon.Key: DrawKey(g, pen, brush); break;
            case ToolIcon.Settings: DrawSettings(g, pen, brush); break;
            case ToolIcon.Reveal: DrawReveal(g, pen, brush); break;
            case ToolIcon.Cancel: DrawCancel(g, pen); break;
        }
    }

    private static void DrawOpen(Graphics g, Pen pen, Brush brush)
    {
        g.DrawLine(pen, 2.5f, 6.5f, 5.5f, 3.5f);
        g.DrawLine(pen, 5.5f, 3.5f, 9.5f, 3.5f);
        g.DrawLine(pen, 9.5f, 3.5f, 13.5f, 6.5f);

        g.DrawLine(pen, 2.5f, 6.5f, 2.5f, 12.5f);
        g.DrawLine(pen, 13.5f, 6.5f, 13.5f, 12.5f);
        g.DrawLine(pen, 2.5f, 12.5f, 13.5f, 12.5f);
    }

    private static void DrawNew(Graphics g, Pen pen, Brush brush)
    {
        using var thin = new Pen(pen.Color, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawRectangle(thin, 2.5f, 4.5f, 11f, 8f);
        g.DrawLine(thin, 2.5f, 4.5f, 6.5f, 4.5f);
        g.DrawLine(thin, 6.5f, 4.5f, 8f, 6.5f);
        g.DrawLine(thin, 8f, 6.5f, 13.5f, 6.5f);

        g.DrawLine(pen, 8f, 7.5f, 8f, 10.5f);
        g.DrawLine(pen, 6.5f, 9f, 9.5f, 9f);
    }

    private static void DrawExtract(Graphics g, Pen pen, Brush brush)
    {
        g.DrawRectangle(pen, 2.5f, 7.5f, 11f, 6f);

        g.DrawLine(pen, 8f, 2.5f, 8f, 8.5f);
        g.FillPolygon(brush, new[]
        {
            new PointF(6f, 7.5f),
            new PointF(10f, 7.5f),
            new PointF(8f, 10f),
        });
    }

    private static void DrawTest(Graphics g, Pen pen, Brush brush)
    {
        g.DrawLine(pen, 3.5f, 3.5f, 12.5f, 3.5f);
        g.DrawArc(new Pen(pen.Color, pen.Width), 2.5f, 3.0f, 3f, 4f, 180f, 90f);
        g.DrawArc(new Pen(pen.Color, pen.Width), 10.5f, 3.0f, 3f, 4f, 270f, 90f);
        g.DrawLine(pen, 4f, 12.5f, 8f, 13.5f);
        g.DrawLine(pen, 12f, 12.5f, 8f, 13.5f);

        g.DrawLine(pen, 5.8f, 8.2f, 7.4f, 9.8f);
        g.DrawLine(pen, 7.4f, 9.8f, 10.4f, 6.4f);
    }

    private static void DrawRepair(Graphics g, Pen pen, Brush brush)
    {
        g.DrawArc(new Pen(pen.Color, pen.Width), 2.5f, 2.5f, 6f, 6f, 135f, 250f);

        g.DrawLine(pen, 7f, 7f, 13f, 13f);

        g.FillEllipse(brush, 11.6f, 11.6f, 2.8f, 2.8f);
    }

    private static void DrawKey(Graphics g, Pen pen, Brush brush)
    {
        g.DrawEllipse(pen, 2.5f, 3.5f, 6f, 6f);

        g.DrawLine(pen, 7.2f, 8.2f, 13.2f, 12.2f);

        g.DrawLine(pen, 10.2f, 9.6f, 11.6f, 11f);
        g.DrawLine(pen, 12f, 11f, 13.4f, 12.4f);
    }

    private static void DrawSettings(Graphics g, Pen pen, Brush brush)
    {
        var cx = 8f;
        var cy = 8f;

        for (var i = 0; i < 8; i++)
        {
            var a = i * Math.PI / 4;
            g.DrawLine(pen,
                cx + (float)Math.Cos(a) * 4.4f,
                cy + (float)Math.Sin(a) * 4.4f,
                cx + (float)Math.Cos(a) * 6.6f,
                cy + (float)Math.Sin(a) * 6.6f);
        }

        g.DrawEllipse(pen, cx - 4.4f, cy - 4.4f, 8.8f, 8.8f);

        g.DrawEllipse(new Pen(pen.Color, 1.2f), cx - 1.7f, cy - 1.7f, 3.4f, 3.4f);
    }

    private static void DrawReveal(Graphics g, Pen pen, Brush brush)
    {
        g.DrawEllipse(pen, 2.5f, 2.5f, 8f, 8f);

        g.DrawLine(pen, 9.2f, 9.2f, 13.5f, 13.5f);

        g.FillRectangle(brush, 4.6f, 5.6f, 4f, 3f);
        g.FillRectangle(brush, 4.6f, 4.9f, 1.8f, 0.9f);
    }

    private static void DrawCancel(Graphics g, Pen pen)
    {
        g.DrawLine(pen, 4f, 4f, 12f, 12f);
        g.DrawLine(pen, 12f, 4f, 4f, 12f);
    }
}
