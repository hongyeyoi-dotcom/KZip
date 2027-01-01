using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace KZip;

internal static class DragDropToTarget
{
    public static bool Run(
        IWin32Window? owner,
        ArchiveSession session,
        List<ArchiveItem> selected,
        bool hasDirectory,
        Action<string>? status,
        Action<string>? log,
        out string? resolvedTarget)
    {
        resolvedTarget = null;

        void Say(string message)
        {
            status?.Invoke(message);
            log?.Invoke(message);
        }

        try
        {
            log?.Invoke(
                $"ItemDrag DROP-TO-FOLDER: {selected.Count} item(s), hasDirectory={hasDirectory}");

            NativeDrag.DropSource? source = null;
            NativeDrag.DoDragDrop(
                new DeferredFileDropDataObject(
                    () => [],
                    () => source is { Dropped: true }),
                NativeDrag.DropEffectCopy,
                out source);

            if (source is not { Dropped: true })
            {
                Say("已取消拖放");
                log?.Invoke("drop: cancelled, nothing extracted");
                return false;
            }

            if (!source.HasCoordinates)
            {
                Say("无法确定落点，未解压");
                log?.Invoke("drop: no drop coordinates, nothing extracted");
                return false;
            }

            var dropX = source.DropX;
            var dropY = source.DropY;

            if (!DropTargetValidator.CanAcceptAt(dropX, dropY, out var reason))
            {
                Say($"落点不能解压：{reason}");
                log?.Invoke($"drop at ({dropX},{dropY}) rejected: {reason}");
                return false;
            }

            var target = ExplorerTargetResolver.TryGetFolderAt(dropX, dropY);
            if (target is null || !Directory.Exists(target))
            {
                Say("落点不是资源管理器文件夹，未解压");
                log?.Invoke($"drop at ({dropX},{dropY}): folder unresolved ({target ?? "null"})");
                return false;
            }

            log?.Invoke($"drop at ({dropX},{dropY}) -> direct extract to {target}");
            resolvedTarget = target;
            var result = ProgressRunner.Extract(session, selected, target, overwrite: false, owner);
            Say(result is not null && result.Skipped > 0
                ? $"已解压到 {target}（跳过 {result.Skipped} 个同名文件）"
                : $"已解压到 {target}");
            return true;
        }
        catch (OperationCanceledException)
        {
            Say("已取消解压");
            return false;
        }
        catch (Exception ex)
        {
            log?.Invoke($"DROP-TO-FOLDER failed: {ex}");
            if (owner is not null)
            {
                AppNotice.Show(owner, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return false;
        }
    }
}
