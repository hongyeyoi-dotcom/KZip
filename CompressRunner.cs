using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KZip;

internal static class CompressRunner
{
    public static bool Create(
        string outputPath,
        OutFormat format,
        List<string> sources,
        int level,
        IWin32Window? owner,
        string? password,
        bool encryptNames,
        bool zipAes,
        long volumeSizeBytes,
        bool sfx,
        bool browseFolder,
        bool? useVolumeShadow = null, bool replaceExisting=true)
    {
        Exception? error = null;
        var cancelled = false;

        var shadow = useVolumeShadow ?? SettingsStore.Load().UseVolumeShadow;

        using var dialog = new CompressProgressForm();
        var progress = new Progress<CreateProgress>(dialog.UpdateProgress);

        var skippedLock = new object();
        var skipped = new List<string>();

        var work = Task.Run(() =>
        {
            try
            {
                ArchiveService.Create(
                    outputPath, format, sources, level,
                    progress, dialog.Cts.Token, password, encryptNames,
                    zipAes, volumeSizeBytes, sfx, dialog.Pause,
                    files =>
                    {
                        lock (skippedLock)
                        {
                            skipped.AddRange(files);
                        }
                    },
                    shadow,replaceExisting:replaceExisting);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        work.ContinueWith(_ => dialog.Finish(), TaskScheduler.Default);

        if (owner is null)
        {
            dialog.ShowDialog();
        }
        else
        {
            dialog.ShowDialog(owner);
        }

        work.GetAwaiter().GetResult();

        if (error is not null)
        {
            throw error;
        }

        if (!cancelled)
        {
            List<string> missed;
            lock (skippedLock)
            {
                missed = [.. skipped];
            }

            if (missed.Count > 0)
            {
                WarnSkipped(owner, missed);
                return false;
            }
        }

        return !cancelled;
    }

    private static void WarnSkipped(IWin32Window? owner, IReadOnlyList<string> skipped)
    {
        const int MaxShown = 10;
        var shown = skipped.Take(MaxShown).Select(p => "  • " + Path.GetFileName(p));
        var more = skipped.Count > MaxShown ? $"\n  …另有 {skipped.Count - MaxShown} 个" : "";
        var text =
            $"有 {skipped.Count} 个文件正被其他程序独占，无法读取，已跳过：\n\n" +
            string.Join("\n", shown) + more +
            "\n\n压缩包已正常生成，但不包含上面这些文件。\n" +
            "关掉占用它们的程序后重新压缩即可。";

        if (owner is null)
        {
            AppNotice.Show(text, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            AppNotice.Show(owner, text, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
