using System;
using System.IO;
using System.Linq;

namespace KZip;

internal static class SfxDetector
{
    private static readonly byte[] SevenZipMagic = [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];

    private static readonly byte[] RarMagic = [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07];

    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];

    public static bool IsSelfExtracting(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);

        if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return DetectPayload(path) != SfxPayload.None;
    }

    public static SfxPayload DetectPayload(string path)
    {
        try
        {
            var info = new FileInfo(path);

            if (!info.Exists || info.Length < 64 * 1024)
            {
                return SfxPayload.None;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            const int StartOffset = 64 * 1024;

            var length = (int)Math.Min(info.Length - StartOffset, 4 * 1024 * 1024);
            var buffer = new byte[length];

            stream.Seek(StartOffset, SeekOrigin.Begin);

            var read = 0;

            while (read < length)
            {
                var n = stream.Read(buffer, read, length - read);

                if (n <= 0)
                {
                    break;
                }

                read += n;
            }

            if (read <= 0)
            {
                return SfxPayload.None;
            }

            if (IndexOf(buffer, read, SevenZipMagic) >= 0)
            {
                return SfxPayload.SevenZip;
            }

            if (IndexOf(buffer, read, RarMagic) >= 0)
            {
                return SfxPayload.Rar;
            }

            if (IndexOf(buffer, read, ZipMagic) >= 0)
            {
                return SfxPayload.Zip;
            }
        }
        catch
        {
        }

        return SfxPayload.None;
    }

    private static int IndexOf(byte[] haystack, int length, byte[] needle)
    {
        for (var i = 0; i <= length - needle.Length; i++)
        {
            var match = true;

            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }
}

internal enum SfxPayload
{
    None = 0,
    SevenZip = 1,
    Rar = 2,
    Zip = 3,
}
