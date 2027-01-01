using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KZip;

public sealed class RepairForm : Form
{
    private readonly TextBox _source = new();
    private readonly TextBox _dest = new();
    private readonly TextBox _log = new();
    private readonly Button _start = new();
    private readonly Button _cancel = new();
    private readonly ActivityRail _bar = new();
    private CancellationTokenSource? _cts;

    public RepairForm()
    {
        new Shell(this).Assemble(this);
        DialogKit.Fit(this,766,535);
    }

    private sealed class Shell : FormShell
    {
        private readonly RepairForm _owner;

        public Shell(RepairForm owner) => _owner = owner;

        protected override string Title => "修复压缩包（ZIP）";

        protected override Size? MinSize => new Size(720, 520);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            var browseSource = new Button { Text = "浏览..." };
            browseSource.Click += (_, _) => o.BrowseSource();

            var browseDest = new Button { Text = "另存为..." };
            browseDest.Click += (_, _) => o.BrowseDest();

            o._log.Multiline = true;
            o._log.ScrollBars = ScrollBars.Vertical;
            o._log.ReadOnly = true;
            o._log.BackColor = SystemColors.Window;
            o._log.Dock = DockStyle.Fill;
            o._log.Font = AppFont.Mono;

            o._source.PlaceholderText = "选择要修复的 ZIP 文件";
            o._dest.PlaceholderText = "选择新文件的保存位置";
            o._log.PlaceholderText = "修复记录将显示在这里";
            o._bar.Height = 7;
            o._bar.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

            o._start.Text = "开始修复";
            o._start.Click += async (_, _) => await o.StartRepair();

            o._cancel.Text = "取消";
            o._cancel.Enabled = false;
            o._cancel.Click += (_, _) => o._cts?.Cancel();

            o.FormClosing += (_, _) => o._cts?.Cancel();

            return [DialogKit.Stack(3,
                DialogKit.Intro("\uE90F","修复 ZIP 文件","从损坏的压缩包中读取可用条目，另存为新的 ZIP 文件。"),
                UiLayout.FieldRow("源文件", DialogKit.Input(o._source), browseSource),
                UiLayout.FieldRow("另存为", DialogKit.Input(o._dest), browseDest),
                DialogKit.Frame(o._log), o._bar,
                UiLayout.ButtonRow(FlowDirection.RightToLeft, o._cancel, o._start))];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
        }
    }

    private void BrowseSource()
    {
        using var dialog = new OpenFileDialog { Filter = "ZIP 压缩包|*.zip|所有文件|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _source.Text = dialog.FileName;
            _dest.Text = Path.Combine(
                Path.GetDirectoryName(dialog.FileName) ?? Environment.CurrentDirectory,
                Path.GetFileNameWithoutExtension(dialog.FileName) + ".repair.zip");
        }
    }

    private void BrowseDest()
    {
        using var dialog = new SaveFileDialog { Filter = "ZIP 压缩包|*.zip", OverwritePrompt = true };
        if (_dest.Text.Length > 0)
        {
            dialog.FileName = Path.GetFileName(_dest.Text);
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _dest.Text = dialog.FileName;
        }
    }

    private void Append(string text)
    {
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    private async Task StartRepair()
    {
        if (_cts is not null)
        {
            return;
        }

        if (!File.Exists(_source.Text))
        {
            AppNotice.Show(this, "请选择要修复的 ZIP 文件。", "KZip");
            return;
        }

        if (_dest.Text.Length == 0)
        {
            AppNotice.Show(this, "请选择修复结果保存位置。", "KZip");
            return;
        }

        _cts = new CancellationTokenSource();
        _start.Enabled = false;
        _cancel.Enabled = true;
        _bar.Animate(true);
        _log.Clear();
        var progress = new Progress<string>(Append);

        try
        {
            var source = _source.Text;
            var dest = _dest.Text;
            var report = await Task.Run(() => ZipRepairService.Repair(source, dest, progress, _cts.Token));
            Append($"发现 {report.Found}，写入 {report.Written}，跳过 {report.Skipped}");
            foreach (var note in report.Notes)
            {
                Append(note);
            }

            try
            {
                using var session = ArchiveSession.Open(dest);
                Append($"验证成功：修复后的压缩包可正常打开，共 {session.Items.Count} 项。");
            }
            catch (Exception ex)
            {
                Append($"验证失败：{ex.Message}");
            }

            Append("完成。");
        }
        catch (OperationCanceledException)
        {
            Append("已取消。");
        }
        catch (Exception ex)
        {
            Append($"失败：{ex.Message}");
        }
        finally
        {
            _bar.Animate(false);
            _start.Enabled = true;
            _cancel.Enabled = false;
            _cts.Dispose();
            _cts = null;
        }
    }
}
