using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace KZip;

public static class BrotliCli
{
    private const string ToolFileName = "brotli.exe";

    public static string? ToolPath
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "third_party", "brotli", ToolFileName);
            return File.Exists(path) ? path : null;
        }
    }

    public static bool IsAvailable => ToolPath is not null;

    internal static int QualityFor(int level) => level switch
    {
        <= 0 => 0,
        1 => 1,
        2 => 2,
        3 => 4,
        4 => 5,
        5 => 6,
        6 => 8,
        7 => 9,
        8 => 10,
        _ => 11,
    };

    public static void Compress(
        string outputPath,
        string sourcePath,
        int level,
        IProgress<CreateProgress>? progress,
        CancellationToken token, bool verify=false)
    {
        var tool = ToolPath ?? throw new NotSupportedException(
            "找不到 third_party\\brotli\\brotli.exe，无法创建 Brotli 压缩文件。请确认它随程序一起发布。");

        var outputFull = Path.GetFullPath(outputPath);
        var sourceFull = Path.GetFullPath(sourcePath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputFull)!);

        var arguments = new List<string>
        {
            "-q", QualityFor(level).ToString(),
            "-f",
            "-o", outputFull,
            sourceFull,
        };

        var (exitCode, errors) = Execute(tool, arguments, Path.GetDirectoryName(sourceFull)!, progress, token);
        if (exitCode != 0 || !File.Exists(outputFull))
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(10));
            throw new InvalidOperationException(
                $"brotli 压缩失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        if (verify)
        {
            token.ThrowIfCancellationRequested();
            if (Execute(tool,["-t",outputFull],Path.GetDirectoryName(outputFull)!,null,token).ExitCode!=0)
                throw new InvalidDataException("Brotli 压后校验失败，未替换目标文件。");
        }
        progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    public static ExtractResult Extract(
        string archivePath,
        string destination,
        IProgress<CreateProgress>? progress,
        CancellationToken token,bool overwrite=true)
        => ExternalOutput.Run(archivePath,destination,progress,token,overwrite,
            stage=>ExtractInto(archivePath,stage,progress,token));

    private static void ExtractInto(
        string archivePath,
        string destination,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var tool = ToolPath ?? throw new NotSupportedException(
            "找不到 third_party\\brotli\\brotli.exe，无法解压 Brotli 压缩文件。请确认它随程序一起发布。");

        var full = Path.GetFullPath(archivePath);
        Directory.CreateDirectory(destination);

        var name = Path.GetFileName(full);
        var stem = name.EndsWith(".br", StringComparison.OrdinalIgnoreCase)
            ? name[..^3]
            : name + ".out";
        var target = Path.Combine(Path.GetFullPath(destination), stem);

        var arguments = new List<string>
        {
            "-d",
            "-f",
            "-o", target,
            full,
        };

        var (exitCode, errors) = Execute(tool, arguments, Path.GetDirectoryName(full)!, progress, token);
        if (exitCode != 0 || !File.Exists(target))
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(10));
            throw new InvalidOperationException(
                $"brotli 解压失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    private static (int ExitCode, List<string> Errors) Execute(
        string tool,
        List<string> arguments,
        string workingDirectory,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Console.Error.WriteLine($"[brotli] {tool} {RedactSecrets(arguments)}");

        using var process = new Process { StartInfo = startInfo };
        var errors = new List<string>();

        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
            {
                return;
            }

            lock (errors)
            {
                errors.Add(e.Data);
            }
        };

        EngineProcess.Run(process,token);

        lock (errors)
        {
            return (process.ExitCode, [.. errors]);
        }
    }

    private static string RedactSecrets(IReadOnlyList<string> arguments)
    {
        var parts = new List<string>(arguments.Count);

        string[] markers = { "-password", "-key", "-p" };

        for (var i = 0; i < arguments.Count; i++)
        {
            var a = arguments[i];
            var lower = a.ToLowerInvariant();

            var isBareMarker = false;
            foreach (var m in markers)
            {
                if (lower == m)
                {
                    isBareMarker = true;
                    parts.Add(a);

                    if (i + 1 < arguments.Count)
                    {
                        parts.Add("***");
                        i++;
                    }

                    break;
                }
            }

            if (isBareMarker)
            {
                continue;
            }

            var matchedPrefix = string.Empty;
            foreach (var m in markers)
            {
                if (lower.StartsWith(m, StringComparison.Ordinal) && a.Length > m.Length)
                {
                    matchedPrefix = a[..m.Length];
                    break;
                }
            }

            if (matchedPrefix.Length > 0)
            {
                parts.Add(matchedPrefix + "***");
                continue;
            }

            parts.Add(a.Contains(' ') ? "\"" + a + "\"" : a);
        }

        return string.Join(" ", parts);
    }
}
