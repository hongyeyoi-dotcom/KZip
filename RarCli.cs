using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace KZip;

public static class RarCli
{
    private static readonly string[] KnownRoots =
    [
        @"C:\Program Files\WinRAR",
        @"C:\Program Files (x86)\WinRAR",
        @"C:\WinRAR",
    ];

    private static string? _resolved;

    public static string? TryResolve()
    {
        if (_resolved is not null)
        {
            return _resolved.Length == 0 ? null : _resolved;
        }

        foreach (var root in KnownRoots)
        {
            var candidate = Path.Combine(root, "Rar.exe");
            if (File.Exists(candidate))
            {
                _resolved = candidate;
                return candidate;
            }
        }

        foreach (var hive in new[] { "SOFTWARE\\WinRAR", "SOFTWARE\\WOW6432Node\\WinRAR" })
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(hive);
                if (key?.GetValue("exe64") is string exe64 && File.Exists(exe64))
                {
                    var directory = Path.GetDirectoryName(exe64);
                    if (directory is not null)
                    {
                        var candidate = Path.Combine(directory, "Rar.exe");
                        if (File.Exists(candidate))
                        {
                            _resolved = candidate;
                            return candidate;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        _resolved = string.Empty;
        return null;
    }

    public static bool IsAvailable => TryResolve() is not null;

    public static void Create(
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        bool encryptNames,
        long volumeSizeBytes,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var tool = TryResolve() ?? throw new InvalidOperationException(
            "没有找到 WinRAR 的 Rar.exe，无法创建 RAR 压缩文件。\n\n" +
            "RAR 的压缩算法没有公开实现，只能调用本机安装的 WinRAR 来完成压缩。" +
            "装好 WinRAR 后重新打开这个窗口即可。");

        if (sources.Count == 0)
        {
            throw new ArgumentException("没有要压缩的文件。");
        }

        var fullSources = sources.Select(Path.GetFullPath).ToList();
        var baseDirectory = FindCommonBase(fullSources);
        var relative = fullSources
            .Select(p => Path.GetRelativePath(baseDirectory, p))
            .Where(p => p != ".")
            .ToList();

        var outputFull = Path.GetFullPath(outputPath);

        var outputDirectory = Path.GetDirectoryName(outputFull);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var arguments = new List<string>
        {
            "a",
            "-r",
            "-y",
            $"-m{Math.Clamp(level, 0, 5)}",
        };

        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add(encryptNames ? $"-hp{password}" : $"-p{password}");
        }

        if (volumeSizeBytes > 0)
        {
            var mb = Math.Max(1, (int)Math.Ceiling(volumeSizeBytes / (1024.0 * 1024.0)));
            arguments.Add($"-v{mb}m");
        }

        arguments.Add("--");
        arguments.Add(outputFull);
        arguments.AddRange(relative);

        var (exitCode, output) = Execute(tool, arguments, baseDirectory, progress, token);

        if (exitCode != 0 && exitCode != 1)
        {
            var detail = string.Join(Environment.NewLine, output.TakeLast(12));
            throw new InvalidOperationException($"Rar 创建失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        if (!File.Exists(outputFull) && (volumeSizeBytes <= 0 || !Directory.GetFiles(outputDirectory ?? ".", Path.GetFileNameWithoutExtension(outputFull) + ".part*.rar").Any()))
        {
            throw new InvalidOperationException(
                $"Rar 报告成功但没有产出文件：{outputFull}{Environment.NewLine}{string.Join(Environment.NewLine, output.TakeLast(12))}");
        }

        progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    private static string FindCommonBase(IReadOnlyList<string> sources)
    {
        if (sources.Count == 0)
        {
            return Environment.CurrentDirectory;
        }

        var common = Path.GetDirectoryName(sources[0]) ?? Environment.CurrentDirectory;
        foreach (var source in sources.Skip(1))
        {
            var directory = Path.GetDirectoryName(source) ?? Environment.CurrentDirectory;
            while (!IsUnder(directory, common))
            {
                common = Path.GetDirectoryName(common) ?? common;
                if (Path.GetPathRoot(common) == common)
                {
                    break;
                }
            }
        }

        return common;
    }

    private static bool IsUnder(string path, string ancestor)
    {
        var a = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var b = Path.GetFullPath(ancestor).TrimEnd(Path.DirectorySeparatorChar);
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) ||
               a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static (int ExitCode, List<string> Output) Execute(
        string tool,
        List<string> arguments,
        string workingDirectory,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var startInfo = new ProcessStartInfo(tool)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var lines = new List<string>();
        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (lines)
            {
                lines.Add(e.Data);
            }

            ReportPercent(e.Data, progress);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (lines)
            {
                lines.Add(e.Data);
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException($"无法启动 {tool}。");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        while (!process.WaitForExit(200))
        {
            if (token.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                token.ThrowIfCancellationRequested();
            }
        }

        process.WaitForExit();

        lock (lines)
        {
            return (process.ExitCode, [.. lines]);
        }
    }

    private static void ReportPercent(string line, IProgress<CreateProgress>? progress)
    {
        if (progress is null)
        {
            return;
        }

        var percent = 0;
        var digits = 0;
        foreach (var ch in line)
        {
            if (ch is >= '0' and <= '9')
            {
                percent = (percent * 10) + (ch - '0');
                digits++;
                if (digits > 3)
                {
                    break;
                }
            }
            else if (ch == '%')
            {
                if (digits > 0 && percent is >= 0 and <= 100)
                {
                    progress.Report(new CreateProgress { Done = percent, Total = 100, Current = line.Trim() });
                }

                return;
            }
            else if (digits > 0)
            {
                return;
            }
        }
    }
}
