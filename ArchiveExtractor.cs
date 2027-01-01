using System;
using System.Collections.Generic;
using System.Threading;

namespace KZip;

internal static class ArchiveExtractor
{
    private static void PathCheckDiag(string msg)
    {
        try
        {
            if (Environment.GetEnvironmentVariable("KZIP_DIAG") is not { Length: > 0 })
            {
                return;
            }

            var p = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KZip", "pathcheck.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);
            System.IO.File.AppendAllText(p, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    internal static void VerifyEntryPaths(string archivePath, string destination, string? password,CancellationToken token)
    {
        List<(string Path, bool IsDirectory)> entries;

        try
        {
            entries = SmartExtract.ListWith7z(archivePath, password,token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            PathCheckDiag($"EXCEPTION {ex.GetType().Name}: {ex.Message}");
            return;
        }

        PathCheckDiag($"entries={entries.Count} for {System.IO.Path.GetFileName(archivePath)}");

        if (entries.Count == 0)
        {
            return;
        }

        foreach (var (path, _) in entries)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            try
            {
                _ = ArchiveSession.SafeCombine(destination, path);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException(
                    $"压缩包内含有非法路径，已中止解压：{path}{Environment.NewLine}{ex.Message}",
                    ex);
            }
        }
    }

    internal static ExtractResult ExtractExternal(
        string archivePath,
        string destination,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token,bool overwrite=true)
    {
        token.ThrowIfCancellationRequested();
        progress?.Report(new CreateProgress { Phase=ExternalPhase.Checking,Current=Path.GetFileName(archivePath) });
        VerifyEntryPaths(archivePath,destination,password,token);
        token.ThrowIfCancellationRequested();
        progress?.Report(new CreateProgress { Current=Path.GetFileName(archivePath) });

        if (ArchiveSupport.NeedsZpaq(archivePath))
        {
            return ZpaqCli.Extract(archivePath, destination, password, progress, token,overwrite);
        }

        if (ArchiveSupport.NeedsBrotli(archivePath))
        {
            return BrotliCli.Extract(archivePath, destination, progress, token,overwrite);
        }

        return SevenZipCli.Extract(archivePath, destination, password, progress, token,overwrite);
    }

    internal static bool IsEngineAvailable(OutFormat format) => format switch
    {
        OutFormat.Zpaq => ZpaqCli.IsAvailable,
        OutFormat.Brotli => BrotliCli.IsAvailable,
        OutFormat.Rar => RarCli.IsAvailable,
        _ => true,
    };
}
