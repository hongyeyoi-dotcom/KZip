using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace KZip;

public static class SevenZipCli
{
    private static readonly Regex PercentRegex = new(@"(\d{1,3})%", RegexOptions.Compiled);

    public static string ToolPath => ToolPathFor("7z");

    public static string? FullToolPath
    {
        get
        {
            var path = Path.Combine(AppContext.BaseDirectory, "third_party", "7zip", "7z.exe");
            return File.Exists(path) ? path : null;
        }
    }

    private static readonly string[] FullOnlyExtensions =
    [
        ".iso", ".img", ".isz", ".udf", ".wim", ".swm", ".esd", ".ppkg",
        ".lzh", ".lha", ".arj", ".z", ".taz",
        ".dmg", ".hfs", ".hfsx", ".apfs", ".squashfs", ".vhd", ".vmdk", ".qcow", ".qcow2",
        ".rpm", ".deb", ".xar", ".pkg", ".chm", ".msi", ".nsis", ".cpio", ".ar", ".cramfs",
    ];

    public static bool NeedsFullEngine(string path)
    {
        if (FullToolPath is null || string.IsNullOrEmpty(path))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return FullOnlyExtensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    public static string ToolPathFor(string archiveType)
    {
        var baseDirectory = Path.Combine(AppContext.BaseDirectory, "third_party", "7zip");
        if (archiveType == "zip")
        {
            var path7za = Path.Combine(baseDirectory, "7za.exe");
            if (!File.Exists(path7za))
            {
                throw new FileNotFoundException("创建加密 ZIP 需要 third_party\\7zip\\7za.exe。");
            }

            return path7za;
        }

        foreach (var candidate in new[] { "7za.exe", "7zr.exe" })
        {
            var path = Path.Combine(baseDirectory, candidate);
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("找不到 7zr.exe / 7za.exe。请确认 third_party\\7zip 随程序一起发布。");
    }

    private static string ExtractToolFor(string archivePath) =>
        NeedsFullEngine(archivePath) ? FullToolPath! : ToolPathFor("7z");

    public static void Create(
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        bool encryptNames,
        IProgress<CreateProgress>? progress,
        CancellationToken token) =>
        Create7z(outputPath, sources, level, password, encryptNames, 0, false, progress, token);

    public static void Create7z(
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        bool encryptNames,
        long volumeSizeBytes,
        bool sfx,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        bool verify = false) =>
        CreateNew("7z", outputPath, sources, level, password, encryptNames, false, volumeSizeBytes, sfx, progress, token, verify);

    public static void CreateZip(
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        bool aes,
        long volumeSizeBytes,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        bool verify = false) =>
        CreateNew("zip", outputPath, sources, level, password, false, aes, volumeSizeBytes, false, progress, token, verify);

    public static void AddTo7z(
        string archivePath,
        IReadOnlyList<string> sources,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token) =>
        RunCreate("7z", archivePath, sources, 5, password, false, false, 0, false, progress, token);

    public static void DeleteFrom7z(
        string archivePath,
        IReadOnlyList<string> keys,
        string? password,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {        var full = Path.GetFullPath(archivePath);
        var arguments = new List<string> { "d", full, "-y" };
        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-p" + password);
        }

        foreach (var key in keys)
        {
            var normalized = key.Replace('/', '\\');
            arguments.Add(normalized);
        }

        var (exitCode, errors) = Execute(ToolPathFor("7z"), arguments, Path.GetDirectoryName(full)!, progress, token);
        if (exitCode != 0 || !File.Exists(full))
        {
            throw new InvalidOperationException(
                $"7-Zip 删除失败（退出码 {exitCode}）。{Environment.NewLine}{string.Join(Environment.NewLine, errors.TakeLast(10))}");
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
        var full = Path.GetFullPath(archivePath);
        var wrapped=ArchiveSupport.IsDoubleWrapped(full);
        var first=wrapped ? Path.Combine(Path.GetDirectoryName(destination)!,"outer") : destination;
        Directory.CreateDirectory(first);
        var args=new List<string> { "x", full, "-o"+first, "-y", "-bsp1" };
        if(!string.IsNullOrEmpty(password)) args.Add("-p"+password);
        var (code,errors)=Execute(ExtractToolFor(full),args,Path.GetDirectoryName(full)!,progress,token);
        if(code!=0)
            throw new InvalidOperationException($"7-Zip 解压失败（退出码 {code}）。\n{string.Join(Environment.NewLine,errors.TakeLast(10))}");
        if(!wrapped) return;

        var streams=Directory.EnumerateFiles(first).Take(2).ToArray();
        if(streams.Length!=1)
            throw new InvalidOperationException("未能识别唯一的内部 TAR 数据，已保留原压缩包。");
        var inner=streams[0];
        progress?.Report(new CreateProgress {Phase=ExternalPhase.Unwrapping,Current=Path.GetFileName(inner)});
        ArchiveExtractor.VerifyEntryPaths(inner,destination,password,token);
        var extract=new List<string> { "x","-ttar",inner,"-o"+destination,"-y","-bsp1" };
        if(!string.IsNullOrEmpty(password)) extract.Add("-p"+password);
        (code,errors)=Execute(ExtractToolFor(inner),extract,first,progress,token);
        if(code!=0)
            throw new InvalidOperationException($"无法展开 {Path.GetFileName(full)} 中的 TAR 数据（退出码 {code}）。请检查文件是否完整，原压缩包已保留。");
    }

    private static void CreateNew(string archiveType,string outputPath,IReadOnlyList<string> sources,
        int level,string? password,bool encryptNames,bool zipAes,long volumeSizeBytes,bool sfx,
        IProgress<CreateProgress>? progress,CancellationToken token,bool verify)
    {
        token.ThrowIfCancellationRequested();
        ArchiveService.ValidateTargets([outputPath],sources,false);
        using var output=new SevenZipOutput(outputPath,volumeSizeBytes>0);
        RunCreate(archiveType,output.Staged,sources,level,password,encryptNames,zipAes,
            volumeSizeBytes,sfx,progress,token,output);
        token.ThrowIfCancellationRequested();
        if (verify)
        {
            var test=new List<string>{"t",output.First,"-y"};
            if (!string.IsNullOrEmpty(password)) test.Add("-p"+password);
            var result=Execute(ToolPathFor(archiveType),test,Path.GetDirectoryName(output.First)!,null,token);
            if (result.ExitCode!=0) throw new InvalidDataException("7-Zip 压后校验失败，原有文件已保留。");
        }
        output.Commit(token);
        progress?.Report(new CreateProgress { Done=100,Total=100,Current="完成" });
    }

    private static void RunCreate(
        string archiveType,
        string outputPath,
        IReadOnlyList<string> sources,
        int level,
        string? password,
        bool encryptNames,
        bool zipAes,
        long volumeSizeBytes,
        bool sfx,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        SevenZipOutput? output = null)
    {
        if (sources.Count == 0)
        {
            throw new ArgumentException("没有要压缩的文件。");
        }

        if (sfx && archiveType != "7z")
        {
            throw new InvalidOperationException("自解压 EXE 只支持 7Z 格式。");
        }

        if (sfx && volumeSizeBytes > 0)
        {
            throw new InvalidOperationException("自解压 EXE 暂不支持同时分卷。");
        }

        var fullSources = sources.Select(Path.GetFullPath).ToList();
        var baseDirectory = FindCommonBase(fullSources);
        var relative = fullSources
            .Select(p => Path.GetRelativePath(baseDirectory, p))
            .Where(p => p != ".")

            .Select(p => p.StartsWith('-') || p.StartsWith('@') ? Path.Combine(".",p) : p)
            .ToList();

        var outputFull = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outputFull)!);

        var arguments = new List<string>
        {
            "a",
            "-t" + archiveType,
            $"-mx={Math.Clamp(level, 0, 9)}",
            "-y",

            "-bsp1",
        };

        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-p" + password);
            if (archiveType == "7z" && encryptNames)
            {
                arguments.Add("-mhe=on");
            }

            if (archiveType == "zip")
            {
                arguments.Add(zipAes ? "-mem=AES256" : "-mem=ZipCrypto");
            }
        }

        if (sfx)
        {
            arguments.Add("-sfx7z.sfx");
        }

        if (volumeSizeBytes > 0)
        {
            var mb = Math.Max(1, (int)Math.Ceiling(volumeSizeBytes / (1024.0 * 1024.0)));
            arguments.Add($"-v{mb}m");
        }

        var staging = Paths.CompressTempDir;
        if (CanStageIn(staging)) arguments.Add($"-w{staging}");

        output?.ExcludeOutputs(arguments,baseDirectory,fullSources);
        arguments.Add(outputFull);
        arguments.AddRange(relative);

        var (exitCode, errors) = Execute(ToolPathFor(archiveType), arguments, baseDirectory, progress, token);
        if (exitCode != 0 ||
            !File.Exists(volumeSizeBytes>0 ? outputFull+".001" : outputFull))
        {
            var detail = string.Join(Environment.NewLine, errors.TakeLast(10));
            throw new InvalidOperationException($"7-Zip 创建失败（退出码 {exitCode}）。{Environment.NewLine}{detail}");
        }

        if (output==null) progress?.Report(new CreateProgress { Done = 100, Total = 100, Current = "完成" });
    }

    private static bool CanStageIn(string folder)
    {
        var path = Path.Combine(folder, $".kzip-{Guid.NewGuid():N}.tmp");
        try
        {
            using var probe = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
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
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };

        startInfo.ArgumentList.Add("-sccUTF-8");
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Console.Error.WriteLine($"[7za] {tool} {RedactSecrets(arguments)}");
        Console.Error.WriteLine($"[7za] cwd={workingDirectory}");

        using var process = new Process { StartInfo = startInfo };
        var errors = new List<string>();

        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
            {
                return;
            }

            var match = PercentRegex.Match(e.Data);
            if (!match.Success || !int.TryParse(match.Groups[1].Value,out var percent)) return;
            progress?.Report(new CreateProgress
            {
                Done = Math.Clamp(percent, 0, 100),
                Total = 100,
                Current = e.Data.Trim(),
            });
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lock (errors)
                {
                    errors.Add(e.Data.Trim());
                }
            }
        };

        EngineProcess.Run(process,token);

        if (process.ExitCode != 0)
        {
            Console.Error.WriteLine($"[7za] exit={process.ExitCode} errors={errors.Count}");
            foreach (var error in errors)
            {
                Console.Error.WriteLine($"[7za]   ! {error}");
            }
        }

        return (process.ExitCode, errors);
    }

    private static string FindCommonBase(IReadOnlyList<string> sources)
    {
        var candidates = sources
            .Select(source => Path.GetDirectoryName(Path.GetFullPath(source))!)
            .ToList();

        var common = candidates[0];
        for (var i = 1; i < candidates.Count; i++)
        {
            common = CommonAncestor(common, candidates[i]);
        }

        return common;
    }

    private static string CommonAncestor(string left, string right)
    {
        var leftParts = left.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rightParts = right.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var count = 0;
        while (count < leftParts.Length && count < rightParts.Length &&
               string.Equals(leftParts[count], rightParts[count], StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        if (count == 0)
        {
            throw new InvalidOperationException("所选文件不在同一个盘符/根目录下，创建压缩包暂不支持。");
        }

        var result = string.Join(Path.DirectorySeparatorChar, leftParts.Take(count));
        return result.Length == 0 ? Path.DirectorySeparatorChar.ToString() : result;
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
