using System;

namespace KZip;

public sealed class CompressProgressForm : ProgressFormBase
{
    public CompressProgressForm()
        : base("正在压缩")
    {
    }

    public void UpdateProgress(CreateProgress p)
    {
        var overallPermille = p.TotalBytes > 0
            ? (int)Math.Clamp(p.DoneBytes * 1000 / p.TotalBytes, 0, 1000)
            : p.Total <= 0
                ? 0
                : (int)Math.Clamp((long)p.Done * 1000 / p.Total, 0, 1000);

        var overallLine = p.TotalBytes > 0
            ? $"总进度 {overallPermille / 10.0:0.0}%    " +
              $"{ArchiveItem.FormatSize(p.DoneBytes)} / {ArchiveItem.FormatSize(p.TotalBytes)}"
            : $"总进度 {overallPermille / 10.0:0.0}%    {p.Done} / {p.Total} 个条目";

        var currentPermille = p.CurrentTotalBytes <= 0
            ? 0
            : (int)Math.Clamp(p.CurrentBytes * 1000 / p.CurrentTotalBytes, 0, 1000);

        var index = Math.Min(p.Done + 1, Math.Max(1, p.Total));
        var currentLine = p.Current.Length == 0
            ? "全部完成"
            : p.CurrentTotalBytes > 0
                ? $"当前文件 {index}/{p.Total}    {currentPermille / 10.0:0.0}%    " +
                  $"{ArchiveItem.FormatSize(p.CurrentBytes)} / {ArchiveItem.FormatSize(p.CurrentTotalBytes)}"
                : $"当前文件 {index}/{p.Total}";

        var fileLine = p.Current.Length == 0 ? "" : ShortenMiddle(p.Current, 96);

        Render(new ProgressFrame(
            overallPermille,
            overallLine,
            currentPermille,
            currentLine,
            fileLine,
            p.Current,
            index,DescribeTiming(p.DoneBytes,p.TotalBytes)));
    }
}
