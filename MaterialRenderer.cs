using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace KZip;

internal static class MaterialRenderer
{
    private static readonly System.Collections.Generic.Dictionary<string, Bitmap> BlurCache = new();

    private const int MaxBlurCache = 16;

    private static readonly System.Collections.Generic.Dictionary<string, int> DumpCount = new();

    public static void PaintBackground(
        Graphics g,
        Rectangle rect,
        int radius,
        Material material,
        Color baseFill,
        Color textColor,
        Color borderColor,
        Color parentBg,
        bool primary,
        bool pressed,
        bool focused,
        Control? owner = null)
    {
        LastPaintInfo = $"Fill={material.Fill} Rim={material.Rim} Shadow={material.Shadow} " +
                        $"Blur={material.BlurSigma} Glow={material.InnerGlow} owner={(owner is null ? "null" : "有")}";

        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        using (var erase = new SolidBrush(parentBg))
        {
            g.FillRectangle(erase, rect);
        }

        using var path = RoundedRect(rect, radius);

        DrawFill(g, rect, path, radius, material, baseFill, parentBg, owner);

        if (material.InnerGlow)
        {
            DrawInnerGlow(g, rect, path, radius);
        }

        DrawRim(g, rect, path, radius, material, borderColor, primary, pressed);

        if (material.Shadow == ShadowStyle.Soft)
        {
            DrawSoftShadow(g, rect, radius);
        }
        else if (material.Shadow == ShadowStyle.Edge)
        {
            DrawEdgeShadow(g, rect, radius, borderColor, textColor, pressed, primary);
        }

        if (focused)
        {
            DrawFocusRing(g, rect, radius, borderColor);
        }
    }

    private static void DrawFill(
        Graphics g, Rectangle rect, GraphicsPath path, int radius,
        Material material, Color baseFill, Color parentBg, Control? owner)
    {
        switch (material.Fill)
        {
            case FillLayer.Outline:
                using (var back = new SolidBrush(parentBg))
                {
                    g.FillPath(back, path);
                }

                break;

            case FillLayer.Glass:
            {
                if (material.BlurSigma > 0)
                {
                    var blurred = GetBlurredBackdrop(owner, rect, material.BlurSigma);
                    if (blurred is not null)
                    {
                        using var clip = new Region(path);
                        var saved = g.Save();
                        g.SetClip(clip, CombineMode.Intersect);
                        g.DrawImageUnscaled(blurred, rect.Location);
                        g.Restore(saved);
                    }
                }

                var alpha = (int)Math.Round(255 * Math.Clamp(material.TintAlpha, 0, 100) / 100.0);
                using (var tint = new SolidBrush(Color.FromArgb(alpha, baseFill)))
                {
                    g.FillPath(tint, path);
                }

                break;
            }

            case FillLayer.Gradient:
            {
                var top = Skin.Blend(baseFill, Color.White, 0.22f);
                using var brush = new LinearGradientBrush(rect, top, baseFill, LinearGradientMode.Vertical);
                g.FillPath(brush, path);
                break;
            }

            default:
                using (var brush = new SolidBrush(baseFill))
                {
                    g.FillPath(brush, path);
                }

                break;
        }
    }

    private static void DrawRim(
        Graphics g, Rectangle rect, GraphicsPath path, int radius,
        Material material, Color borderColor, bool primary, bool pressed)
    {
        switch (material.Rim)
        {
            case RimLayer.None:
                return;

            case RimLayer.Specular:
            {
                var top = material.RimTop.IsEmpty
                    ? Skin.Blend(borderColor, Color.White, 0.65f)
                    : material.RimTop;

                var bottom = material.RimBottom.IsEmpty
                    ? Skin.Blend(borderColor, Color.Black, 0.35f)
                    : material.RimBottom;

                var inRect = new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
                if (inRect.Width <= 0 || inRect.Height <= 0)
                {
                    return;
                }

                using var innerPath = RoundedRect(inRect, Math.Max(0, radius - 1));

                using (var dark = new Pen(bottom, 1.4f))
                {
                    g.DrawPath(dark, innerPath);
                }

                var saved = g.Save();
                g.SetClip(new Rectangle(rect.X, rect.Y, rect.Width, Math.Max(1, rect.Height / 2)));
                using (var light = new Pen(top, 1.4f))
                {
                    g.DrawPath(light, innerPath);
                }

                g.Restore(saved);
                break;
            }

            default:
            {
                var inRect = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
                if (inRect.Width <= 0 || inRect.Height <= 0)
                {
                    return;
                }

                using var pen = new Pen(borderColor, 1f);
                using var innerPath = RoundedRect(inRect, Math.Max(0, radius - 1));
                g.DrawPath(pen, innerPath);
                break;
            }
        }
    }

    private static void DrawInnerGlow(Graphics g, Rectangle rect, GraphicsPath path, int radius)
    {
        var w = Math.Clamp(Math.Min(rect.Width, rect.Height) / 8, 1, 3);

        var saved = g.Save();
        g.SetClip(path, CombineMode.Intersect);

        var inner = new Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width - 1), Math.Max(1, rect.Height - 1));
        using var innerPath = RoundedRect(inner, Math.Max(0, radius - 1));
        for (var i = 0; i < w; i++)
        {
            var alpha = (int)(70 * (1.0 - i / (double)w));
            using var pen = new Pen(Color.FromArgb(alpha, Color.White), 1f);
            var r = new RectangleF(
                inner.X + i + 0.5f,
                inner.Y + i + 0.5f,
                Math.Max(0, inner.Width - i * 2 - 1),
                Math.Max(0, inner.Height - i * 2 - 1));
            if (r.Width > 0 && r.Height > 0)
            {
                using var p2 = RoundedRectF(r, Math.Max(0, radius - i));
                g.DrawPath(pen, p2);
            }
        }

        g.Restore(saved);
    }

    private static void DrawEdgeShadow(
        Graphics g, Rectangle rect, int radius, Color borderColor, Color textColor,
        bool pressed, bool primary)
    {
        if (primary || rect.Height <= radius * 2 + 2)
        {
            return;
        }

        var shade = Skin.Blend(borderColor, textColor, pressed ? 0.05f : 0.18f);
        var shadeRect = new Rectangle(
            rect.X + radius / 2,
            rect.Bottom - 2,
            Math.Max(1, rect.Width - radius),
            2);

        using var brush = new SolidBrush(Color.FromArgb(pressed ? 90 : 60, shade));
        g.FillRectangle(brush, shadeRect);
    }

    private static void DrawSoftShadow(Graphics g, Rectangle rect, int radius)
    {
        for (var i = 3; i >= 1; i--)
        {
            var alpha = 14 - i * 3;
            if (alpha <= 0)
            {
                continue;
            }

            var r = new Rectangle(
                rect.X - i,
                rect.Y + i,
                rect.Width + i * 2,
                rect.Height + i * 2);

            using var path = RoundedRect(r, radius + i);
            using var brush = new SolidBrush(Color.FromArgb(alpha, Color.Black));
            g.FillPath(brush, path);
        }
    }

    private static void DrawFocusRing(Graphics g, Rectangle rect, int radius, Color color)
    {
        var r = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4);
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        using var path = RoundedRect(r, Math.Max(0, radius - 2));
        using var pen = new Pen(Color.FromArgb(180, color), 1.6f) { DashStyle = DashStyle.Dot };
        g.DrawPath(pen, path);
    }

    public static Bitmap? LastBlurredBackdrop { get; private set; }

    public static Bitmap? LastSharpBackdrop { get; private set; }

    public static string LastPaintInfo { get; private set; } = "未调用";

    public static string LastBlurFailReason { get; private set; } = "未调用";

    private static Bitmap? GetBlurredBackdrop(Control? owner, Rectangle rect, int sigma)
    {
        LastBlurFailReason = "进入";
        if (owner?.Parent is null || sigma <= 0)
        {
            LastBlurFailReason = owner?.Parent is null ? "owner.Parent 为 null" : "sigma <= 0";
            return null;
        }

        var parent = owner.Parent;

        var pos = owner.Location;

        var key = $"{parent.GetType().Name}|{parent.Width}x{parent.Height}|" +
                  $"{pos.X},{pos.Y},{rect.Width}x{rect.Height}|{sigma}";

        if (BlurCache.TryGetValue(key, out var hit))
        {
            LastBlurFailReason = "ok(缓存)";
            return hit;
        }

        try
        {
            if (parent.Width <= 0 || parent.Height <= 0)
            {
                LastBlurFailReason = $"父容器尺寸无效 {parent.Width}x{parent.Height}";
                return null;
            }

            const int MaxDimension = 2400;
            if (parent.Width > MaxDimension || parent.Height > MaxDimension)
            {
                LastBlurFailReason = $"父容器过大 {parent.Width}x{parent.Height} > {MaxDimension}";
                return null;
            }

            var parentSnapshot = BackdropPainter.GetSnapshot(parent);
            if (parentSnapshot is null)
            {
                LastBlurFailReason = "父容器快照未就绪（等待首次 PostPaint）";
                return null;
            }

            using var shot = new Bitmap(parent.Width, parent.Height);
            using (var sg = Graphics.FromImage(shot))
            {
                sg.DrawImageUnscaled(parentSnapshot, 0, 0);
            }

            var pad = Math.Max(2, sigma);
            var cropRect = Rectangle.Intersect(
                new Rectangle(pos.X - pad, pos.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2),
                new Rectangle(0, 0, shot.Width, shot.Height));

            if (cropRect.Width <= 0 || cropRect.Height <= 0)
            {
                LastBlurFailReason = $"裁剪区无效 {cropRect}";
                return null;
            }

            using var crop = shot.Clone(cropRect, shot.PixelFormat);
            using var blurredFull = BoxBlur(crop, sigma);

            var innerRect = new Rectangle(
                Math.Max(0, cropRect.X - (pos.X - pad)),
                Math.Max(0, cropRect.Y - (pos.Y - pad)),
                Math.Min(rect.Width, blurredFull.Width),
                Math.Min(rect.Height, blurredFull.Height));

            if (innerRect.Width <= 0 || innerRect.Height <= 0
                || innerRect.Right > blurredFull.Width
                || innerRect.Bottom > blurredFull.Height)
            {
                LastBlurFailReason = $"内层裁剪越界 inner={innerRect} full={blurredFull.Width}x{blurredFull.Height}";
                return null;
            }

            var blurred = blurredFull.Clone(innerRect, blurredFull.PixelFormat);

            if (LastSharpBackdrop is not null)
            {
                LastSharpBackdrop.Dispose();
            }

            LastSharpBackdrop = crop.Clone(
                new Rectangle(
                    Math.Max(0, innerRect.X - (cropRect.X - pos.X + pad)),
                    Math.Max(0, innerRect.Y - (cropRect.Y - pos.Y + pad)),
                    innerRect.Width,
                    innerRect.Height),
                crop.PixelFormat);
            LastBlurredBackdrop = blurred;

            try
            {
                var dumpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kzip-blur");
                System.IO.Directory.CreateDirectory(dumpDir);
                if (!DumpCount.ContainsKey(dumpDir))
                {
                    DumpCount[dumpDir] = 0;
                }

                if (DumpCount[dumpDir] < 3)
                {
                    DumpCount[dumpDir]++;
                    blurred.Save(
                        System.IO.Path.Combine(dumpDir, $"blur-dump-{DumpCount[dumpDir]}.png"),
                        System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch
            {
            }

            if (BlurCache.Count >= MaxBlurCache)
            {
                foreach (var v in BlurCache.Values)
                {
                    v.Dispose();
                }

                BlurCache.Clear();
            }

            BlurCache[key] = blurred;

            LastBlurFailReason = "ok";
            return blurred;
        }
        catch (Exception ex)
        {
            LastBlurFailReason = ex.GetType().Name + ": " + ex.Message;
            return null;
        }
    }

    private static Bitmap BoxBlur(Bitmap source, int sigma)
    {
        var w = source.Width;
        var h = source.Height;
        var dst = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        var maxRadius = Math.Max(1, Math.Min(w, h) / 4);
        var radius = Math.Clamp((int)Math.Round(sigma * 1.2), 1, maxRadius);

        LastBlurFailReason = $"ok(blur r={radius})";

        var rect = new Rectangle(0, 0, w, h);
        BitmapData? srcData = null;
        BitmapData? dstData = null;

        try
        {
            srcData = source.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            dstData = dst.LockBits(rect, ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            var srcStride = srcData.Stride;
            var dstStride = dstData.Stride;
            var srcBytes = new byte[srcStride * h];
            var dstBytes = new byte[dstStride * h];
            System.Runtime.InteropServices.Marshal.Copy(srcData.Scan0, srcBytes, 0, srcBytes.Length);

            var cur = srcBytes;
            var tmp = dstBytes;

            for (var pass = 0; pass < 3; pass++)
            {
                HorizontalBox(cur, tmp, w, h, srcStride, dstStride, radius);
                VerticalBox(tmp, cur, w, h, dstStride, srcStride, radius);
            }

            System.Runtime.InteropServices.Marshal.Copy(cur, 0, dstData.Scan0, dstBytes.Length);
            return dst;
        }
        catch
        {
            dst.Dispose();
            throw;
        }
        finally
        {
            if (srcData is not null) source.UnlockBits(srcData);
            if (dstData is not null) dst.UnlockBits(dstData);
        }
    }

    private static void HorizontalBox(byte[] src, byte[] dst, int w, int h, int srcStride, int dstStride, int radius)
    {
        var window = radius * 2 + 1;

        for (var y = 0; y < h; y++)
        {
            var row = y * srcStride;
            var outRow = y * dstStride;

            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;

            for (var x = -radius; x <= radius; x++)
            {
                var cx = Math.Clamp(x, 0, w - 1);
                var i = row + cx * 4;
                sumB += src[i];
                sumG += src[i + 1];
                sumR += src[i + 2];
                sumA += src[i + 3];
            }

            for (var x = 0; x < w; x++)
            {
                var o = outRow + x * 4;
                dst[o] = (byte)(sumB / window);
                dst[o + 1] = (byte)(sumG / window);
                dst[o + 2] = (byte)(sumR / window);
                dst[o + 3] = (byte)(sumA / window);

                var addX = Math.Clamp(x + radius + 1, 0, w - 1);
                var remX = Math.Clamp(x - radius, 0, w - 1);
                var addI = row + addX * 4;
                var remI = row + remX * 4;

                sumB += src[addI] - src[remI];
                sumG += src[addI + 1] - src[remI + 1];
                sumR += src[addI + 2] - src[remI + 2];
                sumA += src[addI + 3] - src[remI + 3];
            }
        }
    }

    private static void VerticalBox(byte[] src, byte[] dst, int w, int h, int srcStride, int dstStride, int radius)
    {
        var window = radius * 2 + 1;

        for (var x = 0; x < w; x++)
        {
            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;

            for (var y = -radius; y <= radius; y++)
            {
                var cy = Math.Clamp(y, 0, h - 1);
                var i = cy * srcStride + x * 4;
                sumB += src[i];
                sumG += src[i + 1];
                sumR += src[i + 2];
                sumA += src[i + 3];
            }

            for (var y = 0; y < h; y++)
            {
                var o = y * dstStride + x * 4;
                dst[o] = (byte)(sumB / window);
                dst[o + 1] = (byte)(sumG / window);
                dst[o + 2] = (byte)(sumR / window);
                dst[o + 3] = (byte)(sumA / window);

                var addY = Math.Clamp(y + radius + 1, 0, h - 1);
                var remY = Math.Clamp(y - radius, 0, h - 1);
                var addI = addY * srcStride + x * 4;
                var remI = remY * srcStride + x * 4;

                sumB += src[addI] - src[remI];
                sumG += src[addI + 1] - src[remI + 1];
                sumR += src[addI + 2] - src[remI + 2];
                sumA += src[addI + 3] - src[remI + 3];
            }
        }
    }

    public static void ClearCache()
    {
        foreach (var b in BlurCache.Values)
        {
            b.Dispose();
        }

        BlurCache.Clear();
    }

    public static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();

        if (radius <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        var d = radius * 2;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;
        if (d <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static GraphicsPath RoundedRectF(RectangleF rect, int radius)
    {
        var path = new GraphicsPath();

        if (radius <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        var d = radius * 2f;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
