using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace KZip;

public static class CliRunner
{
    private static string LogPath => Path.Combine(Paths.LogDir, "cli.log");

    internal static bool ShouldDeleteSource(ExtractResult result) =>
        result.Extracted > 0 && result.Errors.Count == 0 && result.Skipped == 0;

    public enum ExtractMode
    {
        Here,

        Subfolder,

        Smart,
    }

    public static int Extract(string archivePath, bool toSubfolder, bool quiet, bool deleteSource = false) =>
        Extract(archivePath, toSubfolder ? ExtractMode.Subfolder : ExtractMode.Here, quiet, deleteSource);

    public static int Extract(string archivePath, ExtractMode mode, bool quiet, bool deleteSource = false)
    {
        try
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? Environment.CurrentDirectory;
            SourceSnapshot? original=null;
            if(deleteSource && !archivePath.EndsWith(".001",StringComparison.OrdinalIgnoreCase))
            {
                try { original=SourceSnapshot.Capture([archivePath],CancellationToken.None); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                { Log("源文件状态无法确认，保留原压缩包。"+ex.Message); }
            }

            SmartExtract.Plan? plan = null;
            var destination = mode switch
            {
                ExtractMode.Subfolder => Subfolder(parent,archivePath),
                ExtractMode.Smart => (plan = SmartExtract.BuildPlan(archivePath)).Destination,
                _ => parent,
            };

            if (plan is not null)
            {
                Log($"智能解压：{plan.Note} → {destination}");
            }

            ExtractResult result;

            if (ArchiveSupport.Needs7za(archivePath) ||
                ArchiveSupport.NeedsZpaq(archivePath) ||
                ArchiveSupport.NeedsBrotli(archivePath))
            {
                result = ExtractWith7za(archivePath, destination, quiet);
            }
            else
            {
                using (var session = ArchiveSession.Open(archivePath))
                {
                    var items = session.Items;
                    if (quiet)
                    {
                        result = session.Extract(items, destination, true, null, CancellationToken.None);
                    }
                    else
                    {
                        var owner = FindOwner();
                        result = ProgressRunner.Extract(session, items, destination, true, owner)
                                 ?? throw new InvalidOperationException("进度窗口被用户关闭，解压未完成。");
                    }
                }
            }

            var message = $"已解压 {result.Extracted} 个文件到 {destination}";
            if (result.Skipped>0) message+=$"\n已跳过 {result.Skipped} 个同名文件。";
            if (result.Errors.Count>0)
                message+=$"\n有 {result.Errors.Count} 个文件解压失败。\n"+string.Join("\n",result.Errors.Take(12));
            Log(message);

            if (deleteSource)
            {
                if (ShouldDeleteSource(result) && Unchanged(original))
                {
                    var error = RecycleBin.Delete(archivePath);
                    if (error is null)
                    {
                        Log("已把源压缩包移到回收站：" + archivePath);
                        message += "\n\n原压缩文件已移到回收站。";
                    }
                    else
                    {
                        Log("源压缩包移到回收站失败：" + error);
                        message += $"\n\n解压已完成，但原压缩文件未能移到回收站：{error}";
                    }
                }
                else
                {
                    Log("未删除源压缩包（解压不完整或没有输出）：" + archivePath);
                    message += archivePath.EndsWith(".001",StringComparison.OrdinalIgnoreCase)
                        ? "\n\n已保留原始分卷，避免单独移走首卷。"
                        : "\n\n无法确认解压完整且源文件未变动，原压缩包已保留。";
                }
            }

            if (result.Errors.Count>0)
            {
                if (!quiet) AppNotice.Show(message,"解压未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
            if (!quiet) Notify.Completion(null,message);

            return 0;
        }
        catch (Exception ex)
        {
            if(ex is OperationCanceledException)
            {
                Log("已取消解压，保留源压缩包。");
                return 1;
            }
            Log("解压失败：" + ex);
            if (!quiet)
            {
                AppNotice.Show(ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return 1;
        }
    }

    public static int Compress(string path, bool quiet)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var output=EachCompressRunner.PlanSingleOutput([full],OutFormat.Zip);

            if (quiet)
            {
                ArchiveService.Create(output, OutFormat.Zip, [full], 5, null, CancellationToken.None,replaceExisting:false);
            }
            else
            {
                var sources = new List<string> { full };
                var owner = FindOwner();
                var ok = CompressRunner.Create(
                    output, OutFormat.Zip, sources, 5, owner,
                    password: null, encryptNames: false, zipAes: false,
                    volumeSizeBytes: 0, sfx: false, browseFolder: false,replaceExisting:false);
                if (!ok)
                {
                    Log("压缩已取消：" + output);
                    return 1;
                }
            }

            var message = $"压缩完成：{output}";
            Log(message);
            if (!quiet)
            {
                Notify.Completion(null, message);
            }

            return 0;
        }
        catch (Exception ex)
        {
            Log("压缩失败：" + ex);
            if (!quiet)
            {
                AppNotice.Show(ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return 1;
        }
    }

    private static bool Unchanged(SourceSnapshot? original)
    {
        if(original==null) return false;
        try { original.Confirm(CancellationToken.None); return true; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { Log("解压期间源文件变动或不可用，已保留原压缩包。"+ex.Message); return false; }
    }

    private static string Subfolder(string parent,string archivePath)
    {
        var stem=SmartExtract.ArchiveStem(archivePath);
        if(stem is "." or "..") stem="解压文件";
        var folder=Path.Combine(parent,stem);
        return File.Exists(folder) ? SmartExtract.UniqueFolder(parent,stem) : folder;
    }

    private static ExtractResult ExtractWith7za(string archivePath,string destination,bool quiet)
        => quiet ? ArchiveExtractor.ExtractExternal(archivePath,destination,null,null,CancellationToken.None)
                 : ExternalExtractRunner.Extract(archivePath,destination,null,FindOwner());

    private static IWin32Window? FindOwner()
    {
        try
        {
            var fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero)
            {
                return null;
            }

            NativeMethods.GetWindowThreadProcessId(fg, out var pid);
            return pid == Environment.ProcessId ? null : new WindowWrapper(fg);
        }
        catch
        {
            return null;
        }
    }

    private sealed class WindowWrapper : IWin32Window
    {
        private readonly IntPtr _handle;

        public WindowWrapper(IntPtr handle) => _handle = handle;

        public IntPtr Handle => _handle;
    }

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern int GetWindowThreadProcessId(IntPtr hWnd, out int lpdwProcessId);
}
