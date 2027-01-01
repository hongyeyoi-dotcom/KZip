using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KZip;

internal static class ToolIconsExtra
{
    private const float Stroke = 1.5f;

    internal static void PaintLineA(Graphics g, ToolIcons.ToolIcon icon, Color c, float baseSize)
    {
        using var pen = new Pen(c, 1.9f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };

        switch (icon)
        {
            case ToolIcons.ToolIcon.Open:
                g.DrawLine(pen, 3f, 6.2f, 6f, 3.2f);
                g.DrawLine(pen, 6f, 3.2f, 10f, 3.2f);
                g.DrawLine(pen, 10f, 3.2f, 13f, 6.2f);
                g.DrawLines(pen, new[]
                {
                    new PointF(3f, 6.2f), new PointF(3f, 12.6f),
                    new PointF(13f, 12.6f), new PointF(13f, 6.2f),
                });
                g.DrawLine(pen, 3f, 6.2f, 13f, 6.2f);
                break;

            case ToolIcons.ToolIcon.New:
                g.DrawLines(pen, new[]
                {
                    new PointF(2.6f, 5f), new PointF(6.4f, 5f),
                    new PointF(8f, 6.6f), new PointF(13.4f, 6.6f),
                    new PointF(13.4f, 12.6f), new PointF(2.6f, 12.6f),
                    new PointF(2.6f, 5f),
                });
                g.DrawLine(pen, 8f, 7.9f, 8f, 11.1f);
                g.DrawLine(pen, 6.4f, 9.5f, 9.6f, 9.5f);
                break;

            case ToolIcons.ToolIcon.Extract:
                g.DrawLines(pen, new[]
                {
                    new PointF(2.6f, 8.8f), new PointF(2.6f, 12.6f),
                    new PointF(13.4f, 12.6f), new PointF(13.4f, 8.8f),
                });
                g.DrawLine(pen, 8f, 2.4f, 8f, 7.6f);
                g.DrawLine(pen, 5.2f, 5f, 8f, 7.8f);
                g.DrawLine(pen, 10.8f, 5f, 8f, 7.8f);
                break;

            case ToolIcons.ToolIcon.Test:
                g.DrawLines(pen, new[]
                {
                    new PointF(2.8f, 3.4f), new PointF(13.2f, 3.4f),
                    new PointF(13.2f, 8.6f), new PointF(8f, 13.2f),
                    new PointF(2.8f, 8.6f), new PointF(2.8f, 3.4f),
                });
                g.DrawLine(pen, 5.6f, 7.6f, 7.4f, 9.4f);
                g.DrawLine(pen, 7.4f, 9.4f, 10.6f, 5.8f);
                break;

            case ToolIcons.ToolIcon.Repair:
                g.DrawArc(pen, 2.4f, 2.4f, 6f, 6f, 120f, 250f);
                g.DrawLine(pen, 7.2f, 7.2f, 13f, 13f);
                break;

            case ToolIcons.ToolIcon.Key:
                g.DrawEllipse(pen, 2.4f, 2.4f, 6f, 6f);
                g.DrawLine(pen, 7.2f, 7.2f, 13.2f, 11.4f);
                g.DrawLine(pen, 10.4f, 9.4f, 11.8f, 11.2f);
                g.DrawLine(pen, 12f, 10.4f, 13.4f, 12.2f);
                break;

            case ToolIcons.ToolIcon.Settings:
                for (var i = 0; i < 8; i++)
                {
                    var a = i * Math.PI / 4 + Math.PI / 8;
                    g.DrawLine(pen,
                        8f + (float)Math.Cos(a) * 4.2f, 8f + (float)Math.Sin(a) * 4.2f,
                        8f + (float)Math.Cos(a) * 6.6f, 8f + (float)Math.Sin(a) * 6.6f);
                }

                g.DrawEllipse(pen, 3.6f, 3.6f, 8.8f, 8.8f);
                g.DrawEllipse(pen, 6.3f, 6.3f, 3.4f, 3.4f);
                break;

            case ToolIcons.ToolIcon.Reveal:
                using (var thin = new Pen(c, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawEllipse(thin, 2.4f, 2.4f, 8.6f, 8.6f);
                    g.DrawLine(thin, 9.6f, 9.6f, 13.4f, 13.4f);
                }

                break;

            case ToolIcons.ToolIcon.Cancel:
                g.DrawLine(pen, 4f, 4f, 12f, 12f);
                g.DrawLine(pen, 12f, 4f, 4f, 12f);
                break;
        }
    }

    internal static void PaintFilled(Graphics g, ToolIcons.ToolIcon icon, Color c, float baseSize)
    {
        var badge = Blend(c, Color.White, 0.86f);

        using (var badgeBrush = new SolidBrush(badge))
        using (var badgePath = RoundedRect(0.4f, 0.4f, 15.2f, 15.2f, 3.8f))
        {
            g.FillPath(badgeBrush, badgePath);
        }

        var fill = Blend(c, Color.White, 0.72f);

        using var fillBrush = new SolidBrush(fill);
        using var pen = new Pen(c, Stroke)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };

        var st = g.Save();
        g.TranslateTransform(8f, 8f);
        g.ScaleTransform(0.88f, 0.88f);
        g.TranslateTransform(-8f, -8f);

        switch (icon)
        {
            case ToolIcons.ToolIcon.Open:
                DrawOpenBox(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.New:
                DrawFolderPlus(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Extract:
                DrawExtract(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Test:
                DrawShield(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Repair:
                DrawWrench(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Key:
                DrawKey(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Settings:
                DrawGear(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Reveal:
                DrawMagnifier(g, pen, fillBrush);
                break;

            case ToolIcons.ToolIcon.Cancel:
                DrawCross(g, pen);
                break;
        }

        g.Restore(st);
    }

    private static void DrawOpenBox(Graphics g, Pen pen, Brush fill)
    {
        var body = new[]
        {
            new PointF(3.2f, 6.4f), new PointF(12.8f, 6.4f),
            new PointF(12.8f, 12.4f), new PointF(3.2f, 12.4f),
        };

        g.FillPolygon(fill, body);
        g.DrawPolygon(pen, body);

        var leftLid = new[]
        {
            new PointF(3.2f, 6.4f), new PointF(5.4f, 3f),
            new PointF(8f, 4.2f), new PointF(6.2f, 6.4f),
        };

        g.FillPolygon(fill, leftLid);
        g.DrawPolygon(pen, leftLid);

        var rightLid = new[]
        {
            new PointF(12.8f, 6.4f), new PointF(10.6f, 3f),
            new PointF(8f, 4.2f), new PointF(9.8f, 6.4f),
        };

        g.FillPolygon(fill, rightLid);
        g.DrawPolygon(pen, rightLid);
    }

    private static void DrawFolderPlus(Graphics g, Pen pen, Brush fill)
    {
        using var path = new GraphicsPath();

        path.AddLine(2.6f, 12.4f, 2.6f, 4.6f);
        path.AddLine(2.6f, 4.6f, 6.2f, 4.6f);
        path.AddLine(6.2f, 4.6f, 7.6f, 6.2f);
        path.AddLine(7.6f, 6.2f, 13.4f, 6.2f);
        path.AddLine(13.4f, 6.2f, 13.4f, 12.4f);
        path.CloseFigure();

        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        g.DrawLine(pen, 8f, 7.8f, 8f, 10.8f);
        g.DrawLine(pen, 6.5f, 9.3f, 9.5f, 9.3f);
    }

    private static void DrawExtract(Graphics g, Pen pen, Brush fill)
    {
        var arrow = new[]
        {
            new PointF(6.4f, 2.6f), new PointF(9.6f, 2.6f),
            new PointF(9.6f, 6.2f), new PointF(11.4f, 6.2f),
            new PointF(8f, 9.4f), new PointF(4.6f, 6.2f),
            new PointF(6.4f, 6.2f),
        };

        g.FillPolygon(fill, arrow);
        g.DrawPolygon(pen, arrow);

        using var tray = new GraphicsPath();

        tray.AddLine(2.8f, 9.2f, 2.8f, 12.6f);
        tray.AddLine(2.8f, 12.6f, 13.2f, 12.6f);
        tray.AddLine(13.2f, 12.6f, 13.2f, 9.2f);
        g.DrawPath(pen, tray);
    }

    private static void DrawShield(Graphics g, Pen pen, Brush fill)
    {
        using var path = new GraphicsPath();

        path.AddLine(3f, 3.6f, 13f, 3.6f);
        path.AddLine(13f, 3.6f, 13f, 8.4f);
        path.AddBezier(13f, 8.4f, 13f, 11f, 10.4f, 12.6f, 8f, 13.4f);
        path.AddBezier(8f, 13.4f, 5.6f, 12.6f, 3f, 11f, 3f, 8.4f);
        path.CloseFigure();

        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        g.DrawLine(pen, 5.6f, 7.8f, 7.4f, 9.6f);
        g.DrawLine(pen, 7.4f, 9.6f, 10.6f, 5.8f);
    }

    private static void DrawWrench(Graphics g, Pen pen, Brush fill)
    {
        using var head = new GraphicsPath();

        head.AddArc(2.2f, 2.2f, 6.4f, 6.4f, 115f, 265f);
        g.FillPath(fill, head);
        g.DrawPath(pen, head);

        using var shaft = new Pen(pen.Color, 2.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        g.DrawLine(shaft, 7.4f, 7.4f, 13f, 13f);

        g.FillEllipse(fill, 11.4f, 11.4f, 2.6f, 2.6f);
        g.DrawEllipse(pen, 11.4f, 11.4f, 2.6f, 2.6f);
    }

    private static void DrawKey(Graphics g, Pen pen, Brush fill)
    {
        g.FillEllipse(fill, 2.6f, 2.2f, 6.2f, 6.2f);
        g.DrawEllipse(pen, 2.6f, 2.2f, 6.2f, 6.2f);

        using (var hole = new SolidBrush(Color.White))
        {
            g.FillEllipse(hole, 4.4f, 4f, 2.6f, 2.6f);
        }

        g.DrawEllipse(new Pen(pen.Color, 0.9f), 4.4f, 4f, 2.6f, 2.6f);

        using var shaft = new Pen(pen.Color, 2.4f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        g.DrawLine(shaft, 7.6f, 7.6f, 13.2f, 11.8f);

        g.DrawLine(pen, 10.2f, 9.2f, 11.6f, 11.2f);
        g.DrawLine(pen, 12f, 10.4f, 13.4f, 12.4f);
    }

    private static void DrawGear(Graphics g, Pen pen, Brush fill)
    {
        const float cx = 8f, cy = 8f, teeth = 8;
        var outer = 6.6f;
        var inner = 4.4f;

        using var path = new GraphicsPath();

        for (var i = 0; i < teeth; i++)
        {
            var a0 = (float)(i * 2 * Math.PI / teeth - Math.PI / teeth * 0.42);
            var a1 = (float)(i * 2 * Math.PI / teeth + Math.PI / teeth * 0.42);
            var a2 = (float)((i + 1) * 2 * Math.PI / teeth - Math.PI / teeth * 0.42);

            var p0 = Polar(cx, cy, inner, a0);
            var p1 = Polar(cx, cy, outer, a0);
            var p2 = Polar(cx, cy, outer, a1);
            var p3 = Polar(cx, cy, inner, a2);

            if (i == 0)
            {
                path.AddLine(p0, p1);
            }
            else
            {
                path.AddLine(p0, p1);
            }

            path.AddLine(p1, p2);
            path.AddLine(p2, p3);
        }

        path.CloseFigure();

        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        using (var hole = new SolidBrush(Color.White))
        {
            g.FillEllipse(hole, cx - 2.1f, cy - 2.1f, 4.2f, 4.2f);
        }

        g.DrawEllipse(new Pen(pen.Color, 1f), cx - 2.1f, cy - 2.1f, 4.2f, 4.2f);
    }

    private static void DrawMagnifier(Graphics g, Pen pen, Brush fill)
    {
        g.FillEllipse(fill, 2.6f, 2.4f, 8.4f, 8.4f);
        g.DrawEllipse(pen, 2.6f, 2.4f, 8.4f, 8.4f);

        using var handle = new Pen(pen.Color, 2.4f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        g.DrawLine(handle, 9.8f, 9.8f, 13.1f, 13.1f);

        using (var inner = new SolidBrush(Blend(pen.Color, Color.White, 0.55f)))
        {
            g.FillRectangle(inner, 4.9f, 6.4f, 3.8f, 2.8f);
        }

        using var thin = new Pen(pen.Color, 0.9f);

        g.DrawRectangle(thin, 4.9f, 6.4f, 3.8f, 2.8f);
        g.DrawLine(thin, 4.9f, 6.4f, 4.9f, 5.7f);
        g.DrawLine(thin, 4.9f, 5.7f, 6.3f, 5.7f);
        g.DrawLine(thin, 6.3f, 5.7f, 6.9f, 6.4f);
    }

    private static void DrawCross(Graphics g, Pen pen)
    {
        using var thick = new Pen(pen.Color, 2.4f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        g.DrawLine(thick, 4.2f, 4.2f, 11.8f, 11.8f);
        g.DrawLine(thick, 11.8f, 4.2f, 4.2f, 11.8f);
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var path = new GraphicsPath();
        var radius = Math.Min(r, Math.Min(w, h) / 2f);

        path.AddArc(x, y, radius * 2, radius * 2, 180, 90);
        path.AddArc(x + w - radius * 2, y, radius * 2, radius * 2, 270, 90);
        path.AddArc(x + w - radius * 2, y + h - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(x, y + h - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();

        return path;
    }

    private static PointF Polar(float cx, float cy, float r, float angle) =>
        new(cx + (float)Math.Cos(angle) * r, cy + (float)Math.Sin(angle) * r);

    private static Color Blend(Color a, Color b, float t)
    {
        var k = Math.Clamp(t, 0f, 1f);

        return Color.FromArgb(
            255,
            (int)(a.R + (b.R - a.R) * k),
            (int)(a.G + (b.G - a.G) * k),
            (int)(a.B + (b.B - a.B) * k));
    }
}
