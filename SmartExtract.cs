using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace KZip;

/// <summary>根据压缩包最外层的条目数量决定是否新建同名文件夹。</summary>
internal static class SmartExtract
{
    internal sealed record Plan(
        string Destination,
        bool Wrapped,
        IReadOnlyList<string> TopLevel,
        string Note);

    internal static string ArchiveStem(string archivePath)
    {
        var name = Path.GetFileNameWithoutExtension(archivePath);
        if (name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return name.Length == 0 ? "archive" : name;
    }

    internal static string UniqueFolder(string parent, string stem, Func<string, bool>? exists = null)
    {
        exists ??= Path.Exists;
        var candidate = Path.Combine(parent, stem);
        for (var n = 2; exists(candidate); n++)
        {
            candidate = Path.Combine(parent, $"{stem} ({n})");
        }

        return candidate;
    }

    internal static (string Destination, bool Wrapped) Decide(
        string archivePath,
        IReadOnlyList<(string Name, bool IsDirectory)> topLevel,
        Func<string, bool>? folderExists = null)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? Environment.CurrentDirectory;

        if (topLevel.Count == 0)
        {
            return (parent, false);
        }

        if (topLevel.Count == 1)
        {
            return (parent, false);
        }

        return (UniqueFolder(parent, ArchiveStem(archivePath), folderExists), true);
    }

    internal static Plan BuildPlan(string archivePath, string? password = null)
    {
        var tops = ListTopLevel(archivePath, password);
        var (destination, wrapped) = Decide(archivePath, tops);
        var names = tops.Select(t => t.IsDirectory ? t.Name + "/" : t.Name).ToList();

        var note = tops.Count switch
        {
            0 => "空包，不建文件夹",
            1 => $"只有一个最外层条目（{names[0]}），直接解到压缩包所在目录",
            _ => $"最外层有 {tops.Count} 个条目，解到同名文件夹",
        };

        return new Plan(destination, wrapped, names, note);
    }

    internal static IReadOnlyList<(string Name, bool IsDirectory)> ListTopLevel(
        string archivePath,
        string? password = null)
    {
        var full = Path.GetFullPath(archivePath);

        if (ArchiveSupport.NeedsBrotli(full))
        {
            return [(Path.GetFileNameWithoutExtension(full), false)];
        }

        if (ArchiveSupport.CanBrowse(full))
        {
            using var session = ArchiveSession.Open(full, password);
            return Collapse(session.Items.Select(i => (i.Key, i.IsDirectory)));
        }

        if (ArchiveSupport.NeedsZpaq(full))
        {
            return Collapse(ZpaqCli.List(full, password).Select(e => (e.Name, e.IsDirectory)));
        }

        if (ArchiveSupport.IsDoubleWrapped(full))
        {
            var inner = ListInnerTar(full, password);
            if (inner.Count > 0)
            {
                return Collapse(inner);
            }

            DndLog.Write($"SmartExtract: 内层 tar 列不出来，按单条目处理：{full}");
            return [(Path.GetFileNameWithoutExtension(full), false)];
        }

        var listed = ListWith7z(full, password);
        return listed.Count > 0
            ? Collapse(listed)
            : [(Path.GetFileNameWithoutExtension(full), false)];
    }

    internal static IReadOnlyList<(string Name, bool IsDirectory)> Collapse(
        IEnumerable<(string Path, bool IsDirectory)> entries)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, isDirectory) in entries)
        {
            var normalized = (path ?? "").Replace('\\', '/').Trim('/');
            if (normalized.Length == 0)
            {
                continue;
            }

            var slash = normalized.IndexOf('/');
            var top = slash < 0 ? normalized : normalized[..slash];
            var topIsDirectory = slash >= 0 || isDirectory;

            if (map.TryGetValue(top, out var known))
            {
                map[top] = known || topIsDirectory;
            }
            else
            {
                map[top] = topIsDirectory;
            }
        }

        return map
            .Select(pair => (pair.Key, pair.Value))
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    internal static List<(string Path, bool IsDirectory)> ListWith7z(string archivePath, string? password,CancellationToken token=default)
    {
        var tool = ArchiveSupport.IsDoubleWrapped(archivePath) || SevenZipCli.NeedsFullEngine(archivePath)
            ? SevenZipCli.FullToolPath
            : SevenZipCli.ToolPath;

        if (tool is null)
        {
            return [];
        }

        var arguments = new List<string> { "l", "-slt", "-ba", "-sccUTF-8", Path.GetFullPath(archivePath) };
        if (!string.IsNullOrEmpty(password))
        {
            arguments.Add("-p" + password);
        }

        var (exitCode, output) = RunCapture(tool, arguments, Path.GetDirectoryName(Path.GetFullPath(archivePath))!, null, token);

        try
        {
            if (Environment.GetEnvironmentVariable("KZIP_DIAG") is { Length: > 0 })
            {
                var dp = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KZip", "list7z.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dp)!);
                System.IO.File.AppendAllText(dp,
                    $"{DateTime.Now:HH:mm:ss.fff} exit={exitCode} tool={System.IO.Path.GetFileName(tool ?? "null")} lines={output.Count} file={System.IO.Path.GetFileName(archivePath)}{Environment.NewLine}");
            }
        }
        catch { }

        if (output.Count == 0)
        {
            return [];
        }

        return ParseSlt(output);
    }

    internal static List<(string Path, bool IsDirectory)> ParseSlt(IEnumerable<string> lines)
    {
        var result = new List<(string, bool)>();
        string? currentPath = null;
        var currentIsDirectory = false;

        void Flush()
        {
            if (!string.IsNullOrEmpty(currentPath))
            {
                result.Add((currentPath, currentIsDirectory));
            }

            currentPath = null;
            currentIsDirectory = false;
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            if (line.StartsWith("Path = ", StringComparison.Ordinal))
            {
                Flush();
                currentPath = line[7..].Trim();
            }
            else if (line.StartsWith("Folder = ", StringComparison.Ordinal))
            {
                currentIsDirectory = line[9..].Trim() == "+";
            }
        }

        Flush();
        return result;
    }

    private static List<(string Path, bool IsDirectory)> ListInnerTar(string archivePath, string? password)
    {
        var tool = SevenZipCli.ToolPath;
        var full = Path.GetFullPath(archivePath);
        var workingDirectory = Path.GetDirectoryName(full)!;

        var extractArguments = new List<string> { "x", "-so", full };
        if (!string.IsNullOrEmpty(password))
        {
            extractArguments.Add("-p" + password);
        }

        var listArguments = new List<string> { "l", "-slt", "-ba", "-sccUTF-8", "-si", "-ttar" };

        Process? extract = null;
        Process? list = null;
        try
        {
            extract = CreateProcess(tool, extractArguments, workingDirectory, redirectInput: false, redirectOutput: true);
            list = CreateProcess(tool, listArguments, workingDirectory, redirectInput: true, redirectOutput: true);

            extract.Start();
            list.Start();
            extract.BeginErrorReadLine();
            list.BeginErrorReadLine();

            var pump = Task.Run(() =>
            {
                try
                {
                    extract.StandardOutput.BaseStream.CopyTo(list.StandardInput.BaseStream);
                }
                catch
                {
                }
                finally
                {
                    try
                    {
                        list.StandardInput.BaseStream.Flush();
                        list.StandardInput.Close();
                    }
                    catch
                    {
                    }
                }
            });

            var read=list.StandardOutput.ReadToEndAsync();
            if (!list.WaitForExit(60_000) || !read.Wait(5_000))
            {
                return [];
            }

            pump.Wait(5_000);
            if (list.ExitCode != 0)
            {
                return [];
            }

            return ParseSlt(read.Result.Replace("\r\n", "\n").Split('\n'));
        }
        catch
        {
            return [];
        }
        finally
        {
            foreach (var process in new[] { list, extract })
            {
                try
                {
                    if (process is { HasExited: false })
                    {
                        process.Kill(entireProcessTree: true);
                    }

                    process?.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    private static Process CreateProcess(
        string tool,
        List<string> arguments,
        string workingDirectory,
        bool redirectInput,
        bool redirectOutput)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = redirectInput,
            RedirectStandardOutput = redirectOutput,
            RedirectStandardError = true,
            StandardOutputEncoding = redirectOutput ? Encoding.UTF8 : null,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = startInfo };
        process.ErrorDataReceived += (_, _) => { };
        return process;
    }

    private static (int ExitCode, List<string> Output) RunCapture(
        string tool,
        List<string> arguments,
        string workingDirectory,
        IProgress<CreateProgress>? progress,
        System.Threading.CancellationToken? token)
    {
        var output = new List<string>();
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = tool,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                },
            };

            foreach (var argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    lock (output)
                    {
                        output.Add(e.Data);
                    }
                }
            };
            process.ErrorDataReceived += (_, _) => { };

            EngineProcess.Run(process,token ?? default);
            return (process.ExitCode, output);
        }
        catch(OperationCanceledException) { throw; }
        catch
        {
            return (-1, output);
        }
    }
}
