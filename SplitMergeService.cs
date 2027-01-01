using System;
using System.Collections.Generic;
using System.IO;
using System.Buffers;
using System.Globalization;
using System.Threading;

namespace KZip;

public static class SplitMergeService
{
    public static IReadOnlyList<string> FindVolumes(string firstVolume)
    {
        var full = Path.GetFullPath(firstVolume);
        if (!full.EndsWith(".001", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("请选择第一个分卷（*.001）。");
        }

        if (!File.Exists(full))
            throw new FileNotFoundException("找不到首卷。", full);

        var folder = Path.GetDirectoryName(full)!;
        var prefix = Path.GetFileName(full)[..^3];
        var parts = new SortedDictionary<int, string>();
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(path);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var suffix = name[prefix.Length..];
            if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                || n < 1 || suffix != n.ToString("D3", CultureInfo.InvariantCulture)) continue;
            if (!parts.TryAdd(n, path))
                throw new InvalidDataException($"存在两个编号为 {suffix} 的分卷。");
        }

        var expected = 1;
        foreach (var n in parts.Keys)
        {
            if (n != expected)
                throw new InvalidDataException($"缺少分卷 {prefix}{expected:D3}，请补齐后重新合并。");
            expected++;
        }
        if (parts.Count == 0) throw new FileNotFoundException("找不到首卷。", full);
        return parts.Values.ToArray();
    }

    public static string Merge(
        string firstVolume,
        string outputPath,
        IProgress<string>? progress,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var volumes = FindVolumes(firstVolume);
        var outputFull = Path.GetFullPath(outputPath);
        if (volumes.Contains(outputFull, StringComparer.OrdinalIgnoreCase))
            throw new IOException("输出文件不能覆盖源分卷。");

        var temp = Path.Combine(Path.GetDirectoryName(outputFull)!, $".kzip-{Guid.NewGuid():N}.tmp");
        var buffer = ArrayPool<byte>.Shared.Rent(1 << 20);
        var created = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                for (var i = 0; i < volumes.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    progress?.Report($"合并 {i + 1}/{volumes.Count}：{Path.GetFileName(volumes[i])}");
                    using var input = File.OpenRead(volumes[i]);
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        int count = input.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        output.Write(buffer, 0, count);
                    }
                }
            }

            token.ThrowIfCancellationRequested();
            File.Move(temp, outputFull, overwrite: true);
            created = false;
            progress?.Report($"合并完成：{outputFull}");
            return outputFull;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            if (created)
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
