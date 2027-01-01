using System;
using System.Windows.Forms;

namespace KZip;

public sealed class ExtractProgressForm : ProgressFormBase
{
    private readonly System.Windows.Forms.Timer _sampler = new() { Interval = 1000 };
    private string _lastSampled = "";

    public ExtractProgressForm()
        : base("正在解压")
    {
        if (Environment.GetEnvironmentVariable("KZIP_PROGRESS_TRACE") == "1")
        {
            _sampler.Tick += (_, _) =>
            {
                var snapshot = $"{OverallText} || {CurrentText} || {FileText}";
                if (!string.Equals(snapshot, _lastSampled, StringComparison.Ordinal))
                {
                    _lastSampled = snapshot;
                    DndLog.Write($"progress ui: {snapshot}");
                }
            };
            _sampler.Start();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _sampler.Stop();
        base.OnFormClosed(e);
    }

    public void UpdateProgress(ExtractProgress p)
    {
        var overallPermille = p.TotalBytes <= 0
            ? 0
            : (int)Math.Clamp(p.DoneBytes * 1000d / p.TotalBytes, 0, 1000);

        var currentPermille = p.CurrentTotalBytes <= 0
            ? 0
            : (int)Math.Clamp(p.CurrentBytes * 1000d / p.CurrentTotalBytes, 0, 1000);

        var index = Math.Min(p.FilesDone + 1, Math.Max(1, p.FilesTotal));

        var overallLine = $"总进度 {overallPermille / 10.0:0.0}%    " +
                          $"{ArchiveItem.FormatSize(p.DoneBytes)} / {ArchiveItem.FormatSize(p.TotalBytes)}";

        var currentLine = p.Current.Length == 0
            ? p.Failed>0 ? $"有 {p.Failed} 个文件解压失败" : p.Skipped>0 ? $"已跳过 {p.Skipped} 个文件" : "全部完成"
            : $"当前文件 {index}/{p.FilesTotal}    {currentPermille / 10.0:0.0}%    " +
              $"{ArchiveItem.FormatSize(p.CurrentBytes)} / {ArchiveItem.FormatSize(p.CurrentTotalBytes)}";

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
