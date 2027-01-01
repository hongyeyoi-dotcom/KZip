using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KZip;

internal sealed class SfxWizardForm : Form
{
    private readonly string _archivePath;
    private readonly string _defaultTarget;

    private readonly TextBox _dirBox;
    private readonly Button _browse;
    private readonly Button _next;
    private readonly Button _cancel;
    private readonly TransferMeter _progress;
    private readonly Label _status;

    private CancellationTokenSource? _cts;
    private bool _finished;

    public string? InstalledTo { get; private set; }

    public SfxWizardForm(string archivePath)
    {
        _archivePath = archivePath;

        var parent = Path.GetDirectoryName(Path.GetFullPath(archivePath)) ?? Environment.CurrentDirectory;
        var name = Path.GetFileNameWithoutExtension(archivePath);
        _defaultTarget = Path.Combine(parent, name);

        Text = "KZip 自解压安装";
        Font = new Font("Microsoft YaHei UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        ShowInTaskbar = false;

        var heading = DialogKit.Intro("\uE896",Path.GetFileName(archivePath),"自解压文件    /    选择解压位置");
        var dirLabel = new Label
        {
            Text = "解压到：",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0),
        };

        _dirBox = new TextBox
        {
            Text = _defaultTarget,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 8, 0),

            SelectionStart = 0,
            SelectionLength = 0,
        };

        _browse = new Button
        {
            Text = "更改…",
            Size = new Size(88, 28),
            Margin = new Padding(0),
        };

        _browse.Click += (_, _) => PickDirectory();

        var dirRow = new TableLayoutPanel
        {
            ColumnCount = 3,
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 12),
        };

        dirRow.ColumnStyles.Clear();
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.RowStyles.Clear();
        dirRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dirRow.Controls.Add(dirLabel, 0, 0);
        dirRow.Controls.Add(DialogKit.Input(_dirBox), 1, 0);
        dirRow.Controls.Add(_browse, 2, 0);

        var note = new Label
        {
            Text = "解压完成后，可直接打开目标文件夹。",
            ForeColor = Color.FromArgb(140, 145, 155),
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            Margin = new Padding(0, 0, 0, 10),
        };

        _progress = new TransferMeter { Height = 9, Visible = false };
        _status = new Label
        {
            Text = "",
            ForeColor = Color.FromArgb(110, 115, 125),
            AutoSize = true,
            MaximumSize = new Size(520, 0),
            Margin = new Padding(0, 0, 0, 0),
        };

        _next = new Button
        {
            Text = "开始解压",
            Size = new Size(104, 34),
            Margin = new Padding(8, 0, 0, 0),
        };

        _cancel = new Button
        {
            Text = "取消",
            Size = new Size(84, 34),
            Margin = new Padding(8, 0, 0, 0),
        };

        _next.Click += async (_, _) =>
        {
            if (_finished && InstalledTo is string folder) OpenFolder(folder);
            else await RunExtractAsync();
        };
        _cancel.Click += (_, _) =>
        {
            if (!_finished)
            {
                _cts?.Cancel();
            }

            Close();
        };

        AcceptButton = _next;
        CancelButton = _cancel;

        var root = DialogKit.Stack(4,heading,dirRow,note,_progress,_status,
            UiLayout.ButtonRow(FlowDirection.RightToLeft,_cancel,_next));
        Controls.Add(root);
        SkinHooks.Attach(this, Theme.Parse(SettingsStore.Load().Theme));
        DialogKit.Fit(this,658,330);
        Load += (_, _) =>
        {
            _dirBox.SelectionStart = 0;
            _dirBox.SelectionLength = 0;
            FitToContent(root);
        };
    }

    private void FitToContent(TableLayoutPanel root)
    {
        try
        {
            var need = root.GetPreferredSize(new Size(Math.Max(1, root.Width), 0));
            var want = need.Height + (Height - ClientSize.Height);

            if (want > Height)
            {
                Height = want;
            }
        }
        catch
        {
        }
    }

    private void PickDirectory()
    {
        var seed = Directory.Exists(_dirBox.Text) ? _dirBox.Text : FirstExistingDirectory(_dirBox.Text);

        using var dialog = new FolderBrowserDialog
        {
            Description = "选择解压到哪个文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = seed,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            _dirBox.Text = dialog.SelectedPath;
        }
    }

    private static string FirstExistingDirectory(string path)
    {
        try
        {
            var dir = Path.GetFullPath(path);

            for (var i = 0; i < 32 && !string.IsNullOrEmpty(dir); i++)
            {
                if (Directory.Exists(dir))
                {
                    return dir;
                }

                dir = Path.GetDirectoryName(dir)!;

                if (dir is null)
                {
                    break;
                }
            }
        }
        catch
        {
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private async Task RunExtractAsync()
    {
        var target = _dirBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(target))
        {
            AppNotice.Show(this, "请先选择解压到哪个文件夹。", "KZip",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);

            return;
        }

        try
        {
            Directory.CreateDirectory(target);
            var probe = Path.Combine(target, $".kzip-write-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
        }
        catch (Exception ex)
        {
            AppNotice.Show(this,
                $"这个文件夹不能写入：{Environment.NewLine}{target}" +
                $"{Environment.NewLine}{Environment.NewLine}{ex.Message}" +
                $"{Environment.NewLine}{Environment.NewLine}请换一个位置。",
                "KZip — 目录不可写", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            PickDirectory();

            return;
        }

        _next.Enabled = false;
        _browse.Enabled = false;
        _dirBox.Enabled = false;
        _progress.Visible = true;
        _progress.Value = 0;
        _status.Text = "正在准备…";

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            var progress = new Progress<ExtractProgress>(p =>
            {
                var percent = p.TotalBytes <= 0 ? 0 : (int)Math.Min(1000, p.DoneBytes * 1000 / p.TotalBytes);
                _progress.Value = Math.Max(0, Math.Min(1000, percent));
                _status.Text = $"解压中 {p.FilesDone + 1}/{p.FilesTotal}：{p.Current}";
            });

            var result = await Task.Run(() =>
            {
                using var session = ArchiveSession.Open(_archivePath, null);

                return session.Extract(
                    session.Items.Where(i => !i.IsDirectory),
                    target,
                    overwrite: true,
                    progress,
                    token);
            }, token);

            _finished = true;
            InstalledTo = target;
            _progress.Value = _progress.Maximum;
            _next.Enabled = true;
            _next.Text = "打开文件夹";

            var message = $"解压完成：{result.Extracted} 个文件";

            if (result.Skipped > 0)
            {
                message += $"，跳过 {result.Skipped} 个";
            }

            if (result.Errors.Count > 0)
            {
                message += $"，{result.Errors.Count} 个错误";
            }

            _status.Text = message + $"（{target}）";

            if (result.Errors.Count > 0)
            {
                AppNotice.Show(this,
                    message + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, result.Errors.Take(10)),
                    "KZip — 解压完成但有错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "已取消";
            _next.Enabled = true;
            _browse.Enabled = true;
            _dirBox.Enabled = true;
        }
        catch (Exception ex)
        {
            _status.Text = "解压失败";
            _next.Enabled = true;
            _browse.Enabled = true;
            _dirBox.Enabled = true;

            AppNotice.Show(this, $"解压失败：{Environment.NewLine}{ex.Message}", "KZip",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OpenFolder(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
        }

        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }
}
