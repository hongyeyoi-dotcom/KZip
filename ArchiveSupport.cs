using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KZip;

internal static class ArchiveSupport
{
    internal static readonly string[] BrowsableExtensions =
    [
        ".zip", ".zipx", ".7z", ".rar", ".tar", ".gz",
    ];

    internal static readonly string[] ExtractOnlyExtensions =
    [

        ".tgz", ".tpz", ".tbz", ".tbz2", ".txz", ".tzst",
        ".bz2", ".bzip2", ".xz", ".zst", ".lzma", ".lzma86", ".cab", ".001",
        ".iso", ".img", ".isz", ".udf", ".wim", ".swm", ".esd", ".ppkg",
        ".lzh", ".lha", ".arj", ".z", ".taz",
        ".dmg", ".hfs", ".hfsx", ".apfs", ".squashfs", ".vhd", ".vmdk",
        ".qcow", ".qcow2", ".rpm", ".deb", ".xar", ".pkg", ".chm",
        ".msi", ".nsis", ".cpio", ".ar", ".cramfs",
        ".zpaq", ".br",
    ];

    internal static readonly string[] RecognisedExtensions =
    [
        ".alz", ".egg", ".bh", ".pma", ".aes", ".pea", ".lz4",
        ".ace", ".arc",

        ".uu", ".uue", ".xxe",
    ];

    internal static readonly string[] AllExtensions =
        [.. BrowsableExtensions, .. ExtractOnlyExtensions, .. RecognisedExtensions];

    internal static bool IsKnown(string path) => Has(path, AllExtensions);

    internal static bool IsRecognisedOnly(string path) =>
        !SfxDetector.IsSelfExtracting(path) &&
        Has(path, RecognisedExtensions) && !CanBrowse(path) && !Needs7za(path);

    internal static readonly string[] DoubleWrappedExtensions =
    [
        ".tgz", ".tpz", ".tbz", ".tbz2", ".txz", ".tzst",
    ];

    internal static bool IsDoubleWrapped(string path) =>
        Has(path,DoubleWrappedExtensions) ||
        (Has(path,[".xz",".bz2",".bzip2",".gz",".zst",".lzma"]) &&
            Path.GetFileNameWithoutExtension(path).EndsWith(".tar",StringComparison.OrdinalIgnoreCase));

    internal static bool CanBrowse(string path) =>
        Has(path, BrowsableExtensions) || SfxDetector.IsSelfExtracting(path);

    internal static bool CanExtract(string path) =>
        CanBrowse(path) || Needs7za(path) || NeedsZpaq(path) || NeedsBrotli(path);

    internal static bool Needs7za(string path) =>
        Has(path, ExtractOnlyExtensions) && !NeedsZpaq(path) && !NeedsBrotli(path);

    internal static bool NeedsZpaq(string path) => Has(path, [".zpaq"]);

    internal static bool NeedsBrotli(string path) => Has(path, [".br"]);

    internal static bool Worth7zaAttempt(string path) =>
        Needs7za(path) || NeedsZpaq(path) || NeedsBrotli(path) || Has7zaAlias(path) || Has(path,
            [".iso", ".wim", ".swm", ".esd", ".msi", ".nsis", ".chm", ".rpm", ".deb", ".dmg",
             ".vhd", ".vhdx", ".apk", ".xar", ".pkg", ".img", ".isz", ".udf", ".bin", ".i00",
             ".jar", ".war", ".ipa", ".xpi"]);

    private static readonly string[] SevenZipAliases =
    [
        ".7z", ".cab", ".001", ".bz2", ".bzip2", ".tbz", ".tbz2",
        ".gz", ".gzip", ".tgz", ".tpz",
        ".lzma", ".lzma86",
        ".tar", ".ova",
        ".xz", ".txz",
        ".zip", ".zipx", ".jar", ".xpi", ".odt", ".ods", ".docx", ".xlsx", ".epub", ".ipa", ".apk", ".appx",
        ".zst", ".tzst",
    ];

    internal static bool Has7zaAlias(string path) => Has(path, SevenZipAliases);

    internal static bool IsContinuationVolume(string path)
    {
        var extension = Path.GetExtension(path);
        if (extension.Length != 4)
        {
            return false;
        }

        var head = extension[1];
        if (head is not ('r' or 'R' or 'z' or 'Z'))
        {
            return false;
        }

        return char.IsAsciiDigit(extension[2]) && char.IsAsciiDigit(extension[3]);
    }

    private static bool Has(string path, IReadOnlyList<string> extensions)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return extensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }
}
