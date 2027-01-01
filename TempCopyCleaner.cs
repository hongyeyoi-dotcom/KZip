using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KZip;

internal static class TempCopyCleaner
{
    private const int MaxAgeHours = 24;

    private const long MaxTotalBytes = 512L * 1024 * 1024;

    private static readonly List<string> SessionDirs = new();

    private static string OpenRoot => RootOverride ?? Path.Combine(Paths.ExtractTempDir, "open");

    internal static string? RootOverride { get; set; }

    internal static void Track(string directory)
    {
        lock (SessionDirs)
        {
            SessionDirs.Add(directory);
        }
    }

    internal static (int Removed, long Freed) SweepOnStartup()
    {
        var removedCount = 0;
        var freedBytes = 0L;
        try
        {
            if (!Directory.Exists(OpenRoot))
            {
                return (0, 0);
            }

            var deadline = DateTime.UtcNow.AddHours(-MaxAgeHours);
            var survivors = new List<(string Path, DateTime LastWrite, long Size)>();

            foreach (var dir in Directory.EnumerateDirectories(OpenRoot))
            {
                if (!IsOurDirectoryName(Path.GetFileName(dir)))
                {
                    continue;
                }

                DateTime lastWrite;
                long size;

                try
                {
                    lastWrite = Directory.GetLastWriteTimeUtc(dir);
                    size = DirSize(dir);
                }
                catch
                {
                    continue;
                }

                if (lastWrite < deadline)
                {
                    if (TryDelete(dir))
                    {
                        removedCount++;
                        freedBytes += size;
                        continue;
                    }
                }

                survivors.Add((dir, lastWrite, size));
            }

            var total = survivors.Sum(s => s.Size);

            foreach (var item in survivors.OrderBy(s => s.LastWrite))
            {
                if (total <= MaxTotalBytes)
                {
                    break;
                }

                if (TryDelete(item.Path))
                {
                    total -= item.Size;
                    removedCount++;
                    freedBytes += item.Size;
                }
            }

            Diag($"SWEEP removed={removedCount} freed={freedBytes / 1024 / 1024}MB");
        }
        catch
        {
        }

        return (removedCount, freedBytes);
    }

    internal static void CleanSession()
    {
        List<string> snapshot;

        lock (SessionDirs)
        {
            snapshot = new List<string>(SessionDirs);
            SessionDirs.Clear();
        }

        foreach (var dir in snapshot)
        {
            TryDelete(dir);
        }
    }

    private static bool TryDelete(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsOurDirectoryName(string name)
    {
        if (name.Length != 32)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static long DirSize(string dir)
    {
        long sum = 0;

        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    sum += new FileInfo(f).Length;
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        return sum;
    }

    private static void Diag(string msg)
    {
        try
        {
            if (Environment.GetEnvironmentVariable("KZIP_DIAG") is not { Length: > 0 })
            {
                return;
            }

            var p = Path.Combine(Paths.LogDir, "tempclean.log");
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.AppendAllText(p, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
