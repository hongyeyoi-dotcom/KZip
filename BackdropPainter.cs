using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace KZip;

internal sealed class BackdropPainter
{
    private static readonly Dictionary<string, Image?> ImageCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, Bitmap> ScaledCache = new(StringComparer.OrdinalIgnoreCase);

    private const int MaxCacheEntries = 8;

    public static void Paint(Graphics g, Form form, Theme theme)
        => Paint(g, WindowChromeLayout.BackdropArea(form), theme);

    public static bool InResizeLoop { get; set; }

    public static void Paint(Graphics g, Rectangle bounds, Theme theme)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var oldMode = g.InterpolationMode;
        var oldPixel = g.PixelOffsetMode;

        try
        {
            g.InterpolationMode = InResizeLoop
                ? InterpolationMode.Bilinear
                : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var brush = new SolidBrush(WithOpacity(theme.Back, theme.Opacity)))
            {
                g.FillRectangle(brush, bounds);
            }

            var wp = theme.Wallpaper;
            if (wp is not null && wp.IsUsable && wp.Opacity > 0)
            {
                DrawWallpaper(g, bounds, wp);
            }

            if (theme.TintStrength > 0)
            {
                var tintBase = IsDark(theme.Text) ? Color.White : Color.Black;
                var alpha = (int)Math.Round(255 * Math.Clamp(theme.TintStrength, 0, 100) / 100.0 * 0.55);

                using var tint = new SolidBrush(Color.FromArgb(alpha, tintBase));
                g.FillRectangle(tint, bounds);
            }
        }
        finally
        {
            g.InterpolationMode = oldMode;
            g.PixelOffsetMode = oldPixel;
        }
    }

    private const int MaxScaledCache = 4;

    private static Bitmap? GetScaledWallpaper(Image source, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var key = $"{source.Width}x{source.Height}|{width}x{height}";

        if (ScaledCache.TryGetValue(key, out var hit))
        {
            return hit;
        }

        try
        {
            if (ScaledCache.Count >= MaxScaledCache)
            {
                foreach (var v in ScaledCache.Values)
                {
                    v.Dispose();
                }

                ScaledCache.Clear();
            }

            var bmp = new Bitmap(width, height);

            using (var g2 = Graphics.FromImage(bmp))
            {
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g2.DrawImage(source, new Rectangle(0, 0, width, height));
            }

            ScaledCache[key] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static void DrawWallpaper(Graphics g, Rectangle bounds, Wallpaper wp)
    {
        var image = LoadImage(wp.Path);
        if (image is null)
        {
            return;
        }

        var alpha = (int)Math.Round(255 * Math.Clamp(wp.Opacity, 0, 100) / 100.0);

        using var attrs = new ImageAttributes();
        var matrix = new ColorMatrix { Matrix33 = alpha / 255f };
        attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);

        switch (wp.Mode)
        {
            case WallpaperMode.Stretch:
            {
                if (InResizeLoop)
                {
                    g.DrawImage(image, bounds, 0, 0, image.Width, image.Height,
                        GraphicsUnit.Pixel, attrs);
                    break;
                }

                var scaled = GetScaledWallpaper(image, bounds.Width, bounds.Height);
                if (scaled is not null)
                {
                    g.DrawImage(scaled, bounds.Location);
                }

                break;
            }

            case WallpaperMode.Tile:
            {
                for (var y = bounds.Top; y < bounds.Bottom; y += image.Height)
                {
                    for (var x = bounds.Left; x < bounds.Right; x += image.Width)
                    {
                        g.DrawImage(image, new Rectangle(x, y, image.Width, image.Height),
                            0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                    }
                }

                break;
            }

            case WallpaperMode.Center:
            {
                var cx = bounds.Left + (bounds.Width - image.Width) / 2;
                var cy = bounds.Top + (bounds.Height - image.Height) / 2;
                g.DrawImage(image, new Rectangle(cx, cy, image.Width, image.Height),
                    0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                break;
            }

            case WallpaperMode.Fit:
            {
                var scale = Math.Min(bounds.Width / (double)image.Width, bounds.Height / (double)image.Height);
                var w = Math.Max(1, (int)Math.Round(image.Width * scale));
                var h = Math.Max(1, (int)Math.Round(image.Height * scale));
                var x = bounds.Left + (bounds.Width - w) / 2;
                var y = bounds.Top + (bounds.Height - h) / 2;
                g.DrawImage(image, new Rectangle(x, y, w, h), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                break;
            }

            default:
            {
                var scale = Math.Max(bounds.Width / (double)image.Width, bounds.Height / (double)image.Height);
                var w = Math.Max(1, (int)Math.Round(image.Width * scale));
                var h = Math.Max(1, (int)Math.Round(image.Height * scale));
                var x = bounds.Left + (bounds.Width - w) / 2;
                var y = bounds.Top + (bounds.Height - h) / 2;
                g.DrawImage(image, new Rectangle(x, y, w, h), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                break;
            }
        }
    }

    internal static string? ResolveWallpaperPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (Path.IsPathRooted(path))
        {
            return File.Exists(path) ? path : null;
        }

        var fromCwd = Path.GetFullPath(path);

        if (File.Exists(fromCwd))
        {
            return fromCwd;
        }

        var fromApp = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));

        return File.Exists(fromApp) ? fromApp : null;
    }

    private static Image? LoadImage(string path)
    {
        var resolved = ResolveWallpaperPath(path);

        if (resolved is null)
        {
            return null;
        }

        path = resolved;

        if (ImageCache.TryGetValue(path, out var cached))
        {
            return cached;
        }

        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);

            if (ImageCache.Count >= MaxCacheEntries)
            {
                ImageCache.Clear();
                ScaledCache.Clear();
            }

            ImageCache[path] = image;
            return image;
        }
        catch
        {
            ImageCache[path] = null;
            return null;
        }
    }

    private static readonly System.Collections.Generic.Dictionary<Control, Bitmap> Snapshots = new();

    private static readonly System.Collections.Generic.HashSet<Control> SnapshotHooked = new();

    [ThreadStatic]
    private static bool _capturing;

    public static Bitmap? GetSnapshot(Control container)
    {
        if (container.IsDisposed || container.Width <= 0 || container.Height <= 0)
        {
            return null;
        }

        if (!SnapshotHooked.Contains(container))
        {
            SnapshotHooked.Add(container);

            container.SizeChanged += (_, _) => InvalidateSnapshot(container);

            container.Paint += (_, _) =>
            {
                if (_capturing)
                {
                    return;
                }

                _capturing = true;

                try
                {
                    var r = container.RectangleToScreen(container.ClientRectangle);
                    if (r.Width <= 0 || r.Height <= 0)
                    {
                        return;
                    }

                    var bmp = new Bitmap(r.Width, r.Height);

                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    }

                    if (Snapshots.TryGetValue(container, out var old))
                    {
                        old.Dispose();
                    }

                    Snapshots[container] = bmp;
                }
                catch
                {
                }
                finally
                {
                    _capturing = false;
                }
            };
        }

        if (Snapshots.TryGetValue(container, out var existing))
        {
            return existing;
        }

        try
        {
            if (_capturing)
            {
                return null;
            }

            _capturing = true;

            var r = container.RectangleToScreen(container.ClientRectangle);
            if (r.Width <= 0 || r.Height <= 0)
            {
                return null;
            }

            var bmp = new Bitmap(r.Width, r.Height);

            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            }

            Snapshots[container] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
        finally
        {
            _capturing = false;
        }
    }

    public static void InvalidateSnapshot(Control container)
    {
        if (Snapshots.TryGetValue(container, out var old))
        {
            old.Dispose();
            Snapshots.Remove(container);
        }
    }

    internal static int SnapshotCount() => Snapshots.Count;

    public static void ClearCache()
    {
        foreach (var img in ImageCache.Values)
        {
            img?.Dispose();
        }

        ImageCache.Clear();

        foreach (var bmp in ScaledCache.Values)
        {
            bmp.Dispose();
        }

        ScaledCache.Clear();
    }

    private static Color WithOpacity(Color c, int opacity)
    {
        var a = (int)Math.Round(255 * Math.Clamp(opacity, 0, 100) / 100.0);
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    private static bool IsDark(Color c) => c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128;
}
