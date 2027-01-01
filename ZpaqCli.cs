using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace KZip;

public static class ZpaqCli
{
    private static readonly Regex PercentRegex = new(@"(\d{1,3}\.\d{1,2})%", RegexOptions.Compiled);

    private const string ToolFileName = "zpaq64.exe";

    public static string? ToolPath
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "third_party", "zpaq", ToolFileName);
            return File.Exists(path) ? path : null;
        }
    }

    public static bool IsAvailable => ToolPath is not null;

    internal static int MethodFor(int level) => level switch
    {
        <= 1 => 0,
        2 or 3 => 1,
        4 or 5 => 2,
        6 or 7 => 3,
        8 => 4,
        _ => 5,
    };

    public static void Create(
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        bool verify=false)
    {
        ArchiveService.ValidateTargets([outputPath],sources,false);
        AtomicOutput.Write(outputPath,temp =>
        {
            File.Delete(temp);
            CreateNew(temp,sources,level,password,progress,token,verify);
        },token);
    }

    private static void CreateNew(string outputPath,IReadOnlyList<string> sources,int level,string? password,
        IProgress<CreateProgress>? progress,CancellationToken token,bool verify)
    {
        var tool = ToolPath ?? throw new NotSupportedException(
            "找不到 third_party\\zpaq\\zpaq64.exe，无法创建 ZPAQ 压缩包。请确认它随程序一起发布。");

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
        Directory.CreateDirectory(Path.GetDirectoryName(outputFull)!);

        var arguments = new List<string> { "a", outputFull };
        arguments.AddRange(relative);
        arguments.Add($"-m{MethodFor(level)}");
        arguments.Add("-threads");
        arguments.Add(Math.Max(1, Environment.ProcessorCount).ToString());
        arguments.Add("-summary");
        arguments.Add("1");
        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-key");
            arguments.Add(password);
        }

        var (exitCode, errors) = Execute(tool, arguments, baseDirectory, progress, token);
        if (exitCode != 0 || !File.Exists(outputFull))
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(10));
            throw new InvalidOperationException(
                $"zpaq 创建失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        if (verify)
        {
            token.ThrowIfCancellationRequested();
            var check=new List<string>{"x",outputFull,"-test","-force"};
            if (!string.IsNullOrEmpty(password)) { check.Add("-key"); check.Add(password); }
            if (Execute(tool,check,baseDirectory,null,token).ExitCode!=0)
                throw new InvalidDataException("ZPAQ 压后校验失败，未替换目标文件。");
        }
        progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    public static ExtractResult Extract(
        string archivePath,
        string destination,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token,bool overwrite=true)
        => ExternalOutput.Run(archivePath,destination,progress,token,overwrite,
            stage=>ExtractInto(archivePath,stage,password,progress,token));

    private static void ExtractInto(
        string archivePath,
        string destination,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var tool = ToolPath ?? throw new NotSupportedException(
            "找不到 third_party\\zpaq\\zpaq64.exe，无法解压 ZPAQ 压缩包。请确认它随程序一起发布。");

        var full = Path.GetFullPath(archivePath);
        Directory.CreateDirectory(destination);

        var arguments = new List<string> { "x", full, "-force", "-summary", "1" };
        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-key");
            arguments.Add(password);
        }

        var (exitCode, errors) = Execute(tool, arguments, Path.GetFullPath(destination), progress, token);
        if (exitCode != 0)
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(10));
            throw new InvalidOperationException(
                $"zpaq 解压失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    public static List<ZpaqEntry> List(string archivePath, string? password)
    {
        var tool = ToolPath ?? throw new NotSupportedException("找不到 third_party\\zpaq\\zpaq64.exe。");

        var full = Path.GetFullPath(archivePath);
        var arguments = new List<string> { "l", full };
        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-key");
            arguments.Add(password);
        }

        var (exitCode, output, errors) = ExecuteCapture(tool, arguments, Path.GetDirectoryName(full)!);
        if (exitCode != 0)
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(6));
            throw new InvalidOperationException(
                $"zpaq 读取失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        var entries = new List<ZpaqEntry>();
        foreach (var line in output)
        {
            var entry = ZpaqEntry.TryParse(line);
            if (entry is not null)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private static string FindCommonBase(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return Environment.CurrentDirectory;
        }

        var candidates = paths
            .Select(path => Path.GetDirectoryName(Path.GetFullPath(path).TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
            .Where(parent => !string.IsNullOrEmpty(parent))
            .Select(parent => parent!)
            .ToList();

        if (candidates.Count == 0)
        {
            return Environment.CurrentDirectory;
        }

        var common = candidates[0];
        for (var i = 1; i < candidates.Count; i++)
        {
            common = CommonAncestor(common, candidates[i]);
        }

        return string.IsNullOrEmpty(common) ? Environment.CurrentDirectory : common;
    }

    private static string CommonAncestor(string left, string right)
    {
        var a = left.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var b = right.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var limit = Math.Min(a.Length, b.Length);
        var index = 0;
        while (index < limit && string.Equals(a[index], b[index], StringComparison.OrdinalIgnoreCase))
        {
            index++;
        }

        return index == 0 ? string.Empty : string.Join(Path.DirectorySeparatorChar, a.Take(index));
    }

    private static (int ExitCode, List<string> Errors) Execute(
        string tool,
        List<string> arguments,
        string workingDirectory,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var (exitCode, output, errors) = ExecuteCapture(tool, arguments, workingDirectory, progress, token);

        errors.AddRange(output.Where(line => line.Contains("error", StringComparison.OrdinalIgnoreCase)));
        return (exitCode, errors);
    }

    private static (int ExitCode, List<string> Output, List<string> Errors) ExecuteCapture(
        string tool,
        List<string> arguments,
        string workingDirectory,
        IProgress<CreateProgress>? progress = null,
        CancellationToken token = default)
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

        Console.Error.WriteLine($"[zpaq] {tool} {RedactSecrets(arguments)}");
        Console.Error.WriteLine($"[zpaq] cwd={workingDirectory}");

        using var process = new Process { StartInfo = startInfo };
        var output = new List<string>();
        var errors = new List<string>();

        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
            {
                return;
            }

            lock (output)
            {
                output.Add(e.Data);
            }

            var match = PercentRegex.Match(e.Data);
            if (match.Success && progress is not null &&
                double.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var percent))
            {
                progress.Report(new CreateProgress
                {
                    Done = Math.Clamp((int)percent, 0, 100),
                    Total = 100,
                    Current = e.Data.Trim(),
                });
            }
        };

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

        lock (output)
        {
            lock (errors)
            {
                return (process.ExitCode, [.. output], [.. errors]);
            }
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

public sealed record ZpaqEntry(string Name, bool IsDirectory, long Size, DateTime Modified)
{
    public static ZpaqEntry? TryParse(string line)
    {
        if (line.Length < 26 || line[0] is not ('-' or '+'))
        {
            return null;
        }

        var body = line[1..].Trim();
        var parts = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 5)
        {
            return null;
        }

        if (!DateTime.TryParseExact(parts[0] + " " + parts[1], "yyyy-MM-dd HH:mm:ss",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var modified))
        {
            return null;
        }

        if (!long.TryParse(parts[2], out var size))
        {
            return null;
        }

        var name = string.Join(' ', parts.Skip(4));
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var isDirectory = name.EndsWith('/') || name.EndsWith('\\');
        return new ZpaqEntry(name, isDirectory, isDirectory ? 0 : size, modified);
    }
}
