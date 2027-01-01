using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Writers.Zip;

namespace KZip;

public static class ZipEditService
{
    public static void AddFiles(string zipPath, IReadOnlyList<string> sources, IProgress<string>? progress, CancellationToken token)
        => AddFiles(zipPath, sources, progress, null, token);

    public static void AddFiles(
        string zipPath,
        IReadOnlyList<string> sources,
        IProgress<string>? progress,
        IProgress<CreateProgress>? percent,
        CancellationToken token)
    {
        var additions = CollectSources(sources, zipPath);
        if (additions.Count == 0)
        {
            throw new InvalidOperationException("没有可添加的文件。");
        }

        var additionKeys = new HashSet<string>(additions.Select(a => a.Key), StringComparer.OrdinalIgnoreCase);
        Rebuild(zipPath, entry =>
        {
            var key = ArchiveSession.NormalizeKey(entry.Key);
            if (additionKeys.Contains(key) || additionKeys.Any(k => key.StartsWith(k + "/", StringComparison.OrdinalIgnoreCase)))
            {
                progress?.Report($"替换已有条目：{key}");
                return false;
            }

            return true;
        }, additions, progress, percent, token);
    }

    public static void DeleteEntries(string zipPath, IReadOnlyCollection<string> keys, IProgress<string>? progress, CancellationToken token)
        => DeleteEntries(zipPath, keys, progress, null, token);

    public static void DeleteEntries(
        string zipPath,
        IReadOnlyCollection<string> keys,
        IProgress<string>? progress,
        IProgress<CreateProgress>? percent,
        CancellationToken token)
    {
        var normalized = keys.Select(ArchiveSession.NormalizeKey).Where(k => k.Length > 0).ToList();
        if (normalized.Count == 0)
        {
            throw new InvalidOperationException("没有选择要删除的条目。");
        }

        Rebuild(zipPath, entry =>
        {
            var key = ArchiveSession.NormalizeKey(entry.Key);
            var delete = normalized.Any(k =>
                string.Equals(key, k, StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith(k + "/", StringComparison.OrdinalIgnoreCase));
            if (delete)
            {
                progress?.Report($"删除：{key}");
            }

            return !delete;
        }, [], progress, percent, token);
    }

    private sealed class ImmediateProgress<T> : IProgress<T>
    {
        private readonly Action<T> _action;
        public ImmediateProgress(Action<T> action) => _action = action;
        public void Report(T value) => _action(value);
    }

    private sealed record Addition(string Key, string FullPath, bool IsDirectory, long Size, DateTime Modified);

    private static void Rebuild(
        string zipPath,
        Func<IArchiveEntry, bool> keep,
        IReadOnlyList<Addition> additions,
        IProgress<string>? progress,
        IProgress<CreateProgress>? percent,
        CancellationToken token)
    {
        var tempFiles = new List<string>();
        var tempDir = Path.Combine(Paths.ExtractTempDir, "edit", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        const int PrepareWeight = 25;

        try
        {
            var kept = new List<(string Key, string Path, long Size, DateTime Modified)>();
            var totalWork = 0;
            var done = 0;

            void ReportPrepare(string what)
            {
                var frac = totalWork <= 0 ? 1.0 : Math.Min(1.0, done / (double)totalWork);
                var overall = (int)Math.Round(frac * PrepareWeight);

                progress?.Report(what);
                percent?.Report(new CreateProgress
                {
                    Done = overall,
                    Total = 100,
                    Current = what,
                    DoneBytes = done,
                    TotalBytes = totalWork,
                    CurrentBytes = done,
                    CurrentTotalBytes = totalWork,
                });
            }

            using (var source = ArchiveFactory.OpenArchive(zipPath))
            {
                var allEntries = source.Entries.ToList();
                totalWork = allEntries.Count + additions.Count;

            foreach (var entry in allEntries)
            {
                token.ThrowIfCancellationRequested();

                var key = ArchiveSession.NormalizeKey(entry.Key);
                if (key.Length == 0)
                {
                    done++;
                    continue;
                }

                if (!keep(entry))
                {
                    done++;
                    ReportPrepare("删除：" + key);
                    continue;
                }

                if (entry.IsDirectory)
                {
                    kept.Add((key.TrimEnd('/') + "/", "", 0, entry.LastModifiedTime ?? DateTime.Now));
                    done++;
                    ReportPrepare(key);
                    continue;
                }

                var tempFile = Path.Combine(tempDir, Guid.NewGuid().ToString("N"));
                using (var input = entry.OpenEntryStream())
                using (var output = File.Create(tempFile))
                {
                    input.CopyTo(output, 1 << 20);
                }

                tempFiles.Add(tempFile);
                kept.Add((key, tempFile, new FileInfo(tempFile).Length, entry.LastModifiedTime ?? DateTime.Now));
                done++;
                ReportPrepare(key);
            }
            }

            foreach (var addition in additions)
            {
                token.ThrowIfCancellationRequested();

                if (addition.IsDirectory)
                {
                    kept.Add((addition.Key.TrimEnd('/') + "/", "", 0, addition.Modified));
                    done++;
                    ReportPrepare(addition.Key);
                    continue;
                }

                kept.Add((addition.Key, addition.FullPath, addition.Size, addition.Modified));
                done++;
                ReportPrepare(addition.Key);
            }

            token.ThrowIfCancellationRequested();

            var entries = kept
                .Select(k => new FastZipWriter.Entry(
                    k.Key,
                    k.Path,
                    k.Path.Length == 0,
                    k.Size,
                    k.Modified))
                .ToList();

            var compressProgress = percent is null
                ? null
                : new ImmediateProgress<CreateProgress>(p =>
                {
                    var frac = p.Total <= 0 ? 1.0 : Math.Min(1.0, p.Done / (double)p.Total);
                    var mapped = PrepareWeight + (int)Math.Round(frac * (100 - PrepareWeight));
                    percent.Report(new CreateProgress
                    {
                        Done = Math.Clamp(mapped, PrepareWeight, 100),
                        Total = 100,
                        Current = p.Current,
                        DoneBytes = p.DoneBytes,
                        TotalBytes = p.TotalBytes,
                        CurrentBytes = p.CurrentBytes,
                        CurrentTotalBytes = p.CurrentTotalBytes,
                    });
                });

            var temp = zipPath + ".kzip-tmp";
            FastZipWriter.Create(temp, entries, 5, compressProgress, token);

            Replace(zipPath, temp);
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
            }
        }
    }

    private static void Replace(string zipPath, string temp)
    {
        var backup = zipPath + ".kzip-bak";

        try
        {
            if (File.Exists(backup))
            {
                File.Delete(backup);
            }

            File.Copy(zipPath, backup, overwrite: true);
        }
        catch (Exception ex)
        {
            throw new IOException(
                $"没法备份原压缩包，为免损坏已中止修改。{Environment.NewLine}" +
                $"{zipPath}{Environment.NewLine}{ex.Message}", ex);
        }

        try
        {
            try
            {
                File.Replace(temp, zipPath, null, ignoreMetadataErrors: true);
            }
            catch (PlatformNotSupportedException)
            {
                CopyWithRollback(temp, zipPath, backup);
            }
            catch (IOException)
            {
                CopyWithRollback(temp, zipPath, backup);
            }

            SafeDelete(backup);
            SafeDelete(temp);
        }
        catch
        {
            RestoreFromBackup(zipPath, backup);
            throw;
        }
    }

    private static void CopyWithRollback(string temp, string zipPath, string backup)
    {
        var staging = zipPath + ".kzip-new";

        try
        {
            SafeDelete(staging);
            File.Copy(temp, staging, overwrite: true);

            if (new FileInfo(staging).Length != new FileInfo(temp).Length)
            {
                throw new IOException("临时文件复制不完整，已中止（原压缩包未改动）。");
            }

            File.Copy(staging, zipPath, overwrite: true);
        }
        finally
        {
            SafeDelete(staging);
        }
    }

    private static void RestoreFromBackup(string zipPath, string backup)
    {
        try
        {
            if (!File.Exists(backup))
            {
                return;
            }

            File.Copy(backup, zipPath, overwrite: true);
        }
        catch
        {
            return;
        }
    }

    private static void SafeDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static List<Addition> CollectSources(IReadOnlyList<string> sources, string zipPath)
    {
        var result = new List<Addition>();
        var zipFull = Path.GetFullPath(zipPath);

        foreach (var source in sources)
        {
            var full = Path.GetFullPath(source);
            if (string.Equals(full, zipFull, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (File.Exists(full))
            {
                var info = new FileInfo(full);
                result.Add(new Addition(info.Name, info.FullName, false, info.Length, info.LastWriteTime));
                continue;
            }

            if (!Directory.Exists(full))
            {
                continue;
            }

            var dir = new DirectoryInfo(full);
            CollectDirectory(dir, dir.Name, result, zipFull);
        }

        return result;
    }

    private static void CollectDirectory(DirectoryInfo dir, string prefix, List<Addition> result, string zipFull)
    {
        result.Add(new Addition(prefix + "/", dir.FullName, true, 0, dir.LastWriteTime));

        foreach (var sub in dir.EnumerateDirectories())
        {
            CollectDirectory(sub, prefix + "/" + sub.Name, result, zipFull);
        }

        foreach (var file in dir.EnumerateFiles())
        {
            if (string.Equals(file.FullName, zipFull, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            result.Add(new Addition(prefix + "/" + file.Name, file.FullName, false, file.Length, file.LastWriteTime));
        }
    }
}
