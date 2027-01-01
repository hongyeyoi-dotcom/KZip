using System;
using System.Collections.Generic;
using System.Linq;

namespace KZip;

internal static class FileAssociationCatalog
{
    internal sealed record Group(string Title, string Hint, string[] Extensions);

    internal static readonly Group[] Groups =
    [
        new("压缩包文件",
            "最常见的归档格式，双击可直接浏览内容。",
        [
            ".zip", ".zipx", ".rar", ".7z", ".alz", ".egg", ".cab", ".bh", ".001",
            ".arj", ".lha", ".lzh", ".pma", ".ace", ".arc", ".aes", ".zpaq", ".zst",
            ".br", ".pea",
        ]),

        new("UNIX",
            "tar 家族与 Unix 常见压缩流、uuencode。",
        [
            ".tar", ".gz", ".tgz", ".tpz", ".bz2", ".bzip2", ".tbz", ".tbz2",
            ".xz", ".txz", ".tzst", ".lzma", ".lzma86", ".z", ".taz",
            ".uu", ".uue", ".xxe", ".lz4", ".cpio", ".ar",
        ]),

        new("磁盘映像",
            "光盘/磁盘镜像与虚拟机磁盘，可直接解出里面的文件。",
        [
            ".iso", ".img", ".isz", ".udf", ".wim", ".swm", ".esd", ".ppkg",
            ".dmg", ".hfs", ".hfsx", ".apfs", ".squashfs", ".vhd", ".vmdk",
            ".qcow", ".qcow2",
        ]),

        new("安装包与系统包",
            "安装程序与系统级打包格式。",
        [
            ".msi", ".nsis", ".rpm", ".deb", ".xar", ".pkg", ".chm",
        ]),

        new("其它",
            "其余可识别的容器格式。",
        [
            ".cramfs",
        ]),
    ];

    internal static string[] AllGroupedExtensions => [.. Groups.SelectMany(g => g.Extensions)];

    internal static string? GroupOf(string extension) =>
        Groups.FirstOrDefault(g => g.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))?.Title;

    internal static List<string> Validate()
    {
        var problems = new List<string>();
        var grouped = AllGroupedExtensions;
        var supported = ArchiveSupport.AllExtensions;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var extension in grouped)
        {
            if (!seen.Add(extension))
            {
                problems.Add($"重复的扩展名：{extension}");
            }
        }

        foreach (var extension in supported)
        {
            if (!seen.Contains(extension))
            {
                problems.Add($"支持但未分组：{extension}");
            }
        }

        foreach (var extension in grouped)
        {
            if (!supported.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"分组里有但不受支持：{extension}");
            }
        }

        foreach (var group in Groups)
        {
            if (group.Extensions.Length == 0)
            {
                problems.Add($"空分组：{group.Title}");
            }

            foreach (var extension in group.Extensions)
            {
                if (!extension.StartsWith('.') || extension != extension.ToLowerInvariant())
                {
                    problems.Add($"扩展名格式不对（应是小写且带点）：{extension}");
                }
            }
        }

        return problems;
    }
}
