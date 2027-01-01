using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KZip;

internal static class ShellIcons
{
    private const uint SHGFI_ICON = 0x00000100;
    private const uint SHGFI_SMALLICON = 0x00000001;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x00000010;

    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;

    private const string FolderKey = "<dir>";

    private const string ArchiveKey = "<archive>";

    private static readonly Dictionary<string, int> Indexes = new(StringComparer.OrdinalIgnoreCase);

    private static ImageList? _images;
    private static Size _targetSize;
    private static bool _initialised;

    internal static ImageList Images
    {
        get
        {
            EnsureInitialised();
            return _images!;
        }
    }

    internal static int CachedCount
    {
        get
        {
            EnsureInitialised();
            return Indexes.Count;
        }
    }

    internal static int ForFile(string? name)
    {
        EnsureInitialised();
        return Lookup(KeyForExtension(name), () => ExtractFileIcon(name));
    }

    internal static int ForFolder()
    {
        EnsureInitialised();
        return Lookup(FolderKey, () => ExtractFolderIcon());
    }

    internal static int ForArchive(string? name)
    {
        EnsureInitialised();

        return Lookup(ArchiveKey, () => AppIcon.Render(_targetSize.Width));
    }

    private static string KeyForExtension(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }

        var extension = Path.GetExtension(name);
        return extension.Length == 0 ? "" : extension.ToLowerInvariant();
    }

    private static int Lookup(string key, Func<Bitmap?> factory)
    {
        if (Indexes.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var bitmap = factory();
        if (bitmap is null)
        {
            return 0;
        }

        var index = _images!.Images.Count;
        _images.Images.Add(key + "#" + index, bitmap);
        Indexes[key] = index;
        return index;
    }

    private static readonly object InitLock = new();

    private static void EnsureInitialised()
    {
        if (_initialised)
        {
            return;
        }

        lock (InitLock)
        {
            if (_initialised)
            {
                return;
            }

            _targetSize = SystemInformation.SmallIconSize;
            if (_targetSize.Width <= 0 || _targetSize.Height <= 0)
            {
                _targetSize = new Size(16, 16);
            }

            var images = new ImageList
            {
                ColorDepth = ColorDepth.Depth32Bit,
                ImageSize = _targetSize,
                TransparentColor = Color.Transparent,
            };

            images.Images.Add("<blank>", new Bitmap(_targetSize.Width, _targetSize.Height));

            _images = images;
            _initialised = true;
        }
    }

    private static Bitmap? ExtractFileIcon(string? name)
    {
        var probe = string.IsNullOrWhiteSpace(name) ? "file" : name;
        var extension = Path.GetExtension(probe);
        if (extension.Length == 0)
        {
            probe = "file";
        }
        else if (!probe.EndsWith(extension, StringComparison.Ordinal))
        {
            probe = "file" + extension;
        }

        return Extract(probe, FILE_ATTRIBUTE_NORMAL);
    }

    private static Bitmap? ExtractFolderIcon() => Extract("folder", FILE_ATTRIBUTE_DIRECTORY);

    private static Bitmap? Extract(string path, uint attributes)
    {
        var info = default(SHFILEINFO);
        var flags = SHGFI_ICON | SHGFI_SMALLICON | SHGFI_USEFILEATTRIBUTES;
        var result = SHGetFileInfo(path, attributes, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            using var icon = Icon.FromHandle(info.hIcon);
            using var raw = icon.ToBitmap();
            return Fit(raw);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    private static Bitmap Fit(Bitmap source)
    {
        if (source.Width == _targetSize.Width && source.Height == _targetSize.Height)
        {
            return new Bitmap(source);
        }

        var target = new Bitmap(_targetSize.Width, _targetSize.Height);
        using var graphics = Graphics.FromImage(target);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, new Rectangle(Point.Empty, _targetSize));
        return target;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true, BestFitMapping = false)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
