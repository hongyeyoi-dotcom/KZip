
namespace KZipSetup;

internal sealed class SetupForm : Form
{
    private readonly TextBox _dirBox;
    private readonly CheckBox _assoc;
    private readonly CheckBox _desktop;
    private readonly Button _install;
    private readonly Button _cancel;
    private readonly KZip.ActivityRail _progress;
    private readonly Label _status;

    private readonly Label _existingNote;

    private ToolTip? _tip;

    private bool _picked;

    public SetupForm(bool promptOnShow = true)
    {
        Text = "KZip 安装程序";
        Icon=KZip.ArchiveArtwork.WindowIcon;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = SetupStyle.Back;
        ForeColor = SetupStyle.Text;
        var title = SetupStyle.Header();

        var dirLabel = new Label
        {
            Text = "安装位置",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0),
        };

        _dirBox = new TextBox
        {
            Text = Program.DefaultInstallDir,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 8, 0),

            SelectionStart = 0,
            SelectionLength = 0,
        };

        var browse = new Button
        {
            Text = "更改…",
            AutoSize = false,
            Size = new Size(88, 28),
            Margin = new Padding(0),
        };

        browse.Click += (_, _) => PickDirectory(forcePrompt: true);

        var dirRow = new TableLayoutPanel
        {
            ColumnCount = 3,
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 16),
        };

        dirRow.ColumnStyles.Clear();
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.RowStyles.Clear();
        dirRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        dirRow.Controls.Add(dirLabel, 0, 0);
        _dirBox.BorderStyle = BorderStyle.None;
        _dirBox.ForeColor = SetupStyle.Text;
        var path = new Panel { Padding = new Padding(10,7,10,5), Height = 39, Dock = DockStyle.Fill,
            Margin = new Padding(0,0,9,0), BackColor = Color.White };
        path.Paint += (_,e) =>
        {
            var g=e.Graphics;
            g.Clear(SetupStyle.Back);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            KZip.ArchiveArtwork.Tile(g,new(1,1,path.Width-3,path.Height-3),9,Color.White,
                path.ContainsFocus?SetupStyle.Accent:Color.FromArgb(211,219,239));
        };
        _dirBox.Enter+=(_,_)=>path.Invalidate();
        _dirBox.Leave+=(_,_)=>path.Invalidate();
        path.Controls.Add(_dirBox);
        dirRow.Controls.Add(path,1,0);
        dirRow.Controls.Add(browse, 2, 0);

        _assoc = new CheckBox
        {
            Text = "关联 ZIP、7Z、RAR 等格式，并备份原有文件关联",
            AutoSize = true,
            Checked = false,
            Margin = new Padding(0, 0, 0, 10),
        };

        _desktop = new CheckBox
        {
            Text = "创建桌面快捷方式",
            AutoSize = true,
            Checked = true,
            Margin = new Padding(0, 0, 0, 14),
        };

        var note = new Label
        {
            Text = "建议选择当前用户有写入权限的目录。\r\n数据保存在 %APPDATA%\\KZip，卸载时不会删除。",
            ForeColor = SetupStyle.Muted,
            AutoSize = true,
            MaximumSize = new Size(588, 0),
            Margin = new Padding(0, 0, 0, 10),
        };

        _existingNote = new Label
        {
            Text = "",
            ForeColor = SetupStyle.Accent,
            AutoSize = true,
            MaximumSize = new Size(588, 0),
            Visible = false,
            Margin = new Padding(0, 0, 0, 8),
        };

        if (Program.ExistingInstallDir is { } oldDir)
        {
            _existingNote.Text =
                "检测到已安装在：" + oldDir + Environment.NewLine +
                "点「安装」会在原位置覆盖升级，不会另装一份。";
            _existingNote.Visible = true;
        }

        _progress = new KZip.ActivityRail
        {
            Dock = DockStyle.Top,
            Height = 7,
            Visible = false,
            Margin = new Padding(0, 0, 0, 6),
        };

        _status = new Label
        {
            Text = "",
            ForeColor = Color.FromArgb(110, 115, 125),
            AutoSize = true,
            MaximumSize = new Size(588, 0),
            Margin = new Padding(0, 0, 0, 0),
        };

        _install = new Button
        {
            Text = "安装",
            Size = new Size(104, 34),
            Margin = new Padding(8, 0, 0, 0),
        };

        _cancel = new Button
        {
            Text = "取消",
            Size = new Size(84, 34),
            Margin = new Padding(8, 0, 0, 0),
        };

        _install.Click += async (_, _) => await DoInstallAsync();
        _cancel.Click += (_, _) => Close();

        var buttonRow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 16, 0, 0),
        };

        buttonRow.Controls.Add(_cancel);
        buttonRow.Controls.Add(_install);

        var root = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Padding = new Padding(26, 20, 26, 20),
            AutoSize = false,
        };

        root.ColumnStyles.Clear();
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Clear();

        void AddRow(Control control)
        {
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(control, 0, root.RowStyles.Count - 1);
        }

        AddRow(title);

        AddRow(dirRow);
        AddRow(_assoc);
        AddRow(_desktop);
        AddRow(note);
        AddRow(_existingNote);
        AddRow(_progress);
        AddRow(_status);
        AddRow(buttonRow);

        foreach(var toggle in new[]{_assoc,_desktop})
            KZip.SharedVisuals.Toggle(toggle,()=> (SetupStyle.Accent,SetupStyle.Text,SetupStyle.Muted));
        SetupStyle.Style(_install,true);
        SetupStyle.Style(_cancel);
        SetupStyle.Style(browse);
        AcceptButton = _install;
        CancelButton = _cancel;
        Controls.Add(root);
        var close=SetupStyle.Caption(this);
        _cancel.EnabledChanged+=(_,_)=>close.Enabled=browse.Enabled=_cancel.Enabled;
        FormClosing+=(_,e)=>{ if(!_cancel.Enabled && e.CloseReason==CloseReason.UserClosing) e.Cancel=true; };

        var preferred = root.GetPreferredSize(new Size(646, 0));

        ClientSize = new Size(
            Math.Max(646, preferred.Width)+Padding.Horizontal,
            Math.Max(475, preferred.Height+12)+Padding.Vertical);

        Load += (_, _) =>
        {
            FitToContent(root);

            _dirBox.SelectionStart = 0;
            _dirBox.SelectionLength = 0;

            _tip ??= new ToolTip();
            _tip.SetToolTip(_dirBox, _dirBox.Text);
            _tip.SetToolTip(browse, "选择安装到哪个目录");

            _dirBox.Tag = "tooltip";
        };

        if (promptOnShow) Shown += (_, _) => PickDirectory(forcePrompt: false);
    }

    private void FitToContent(TableLayoutPanel root)
    {
        try
        {
            var need = root.GetPreferredSize(new Size(Math.Max(1, root.Width), 0));
            var wantHeight = need.Height + Padding.Vertical + (Height - ClientSize.Height);   // 加回边框

            if (wantHeight > Height)
            {
                Height = wantHeight;
            }
        }
        catch
        {
        }
    }

    private void PickDirectory(bool forcePrompt)
    {
        if (!forcePrompt && _picked)
        {
            return;
        }

        _picked = true;

        var current = _dirBox.Text.Trim();

        var seed = FirstExistingDirectory(
            StripAppFolder(Directory.Exists(current) ? current : Program.DefaultInstallDir));

        using var dialog = new FolderBrowserDialog
        {
            Description = "选择安装位置，KZip 会自动在其中创建 KZip 文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = seed,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _dirBox.Text = WithAppFolder(dialog.SelectedPath);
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

                dir = Path.GetDirectoryName(dir);
            }
        }
        catch
        {
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private static string WithAppFolder(string parent)
    {
        try
        {
            var full = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (full.EndsWith(Path.DirectorySeparatorChar + "KZip", StringComparison.OrdinalIgnoreCase))
            {
                return full;   // 用户自己就选了 ...\KZip，不再叠一层
            }

            return Path.Combine(full, "KZip");
        }
        catch
        {
            return parent;
        }
    }

    private static string StripAppFolder(string path)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (full.EndsWith(Path.DirectorySeparatorChar + "KZip", StringComparison.OrdinalIgnoreCase))
            {
                var parent = Path.GetDirectoryName(full);

                return string.IsNullOrEmpty(parent) ? path : parent;
            }

            return full;
        }
        catch
        {
            return path;
        }
    }

    private async Task DoInstallAsync()
    {
        var dir = _dirBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(dir))
        {
            SetupStyle.Show(this, "请选择安装位置。", "KZip",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
        }
        catch (Exception ex)
        {
            SetupStyle.Show(this,
                $"这个目录不能写入：{Environment.NewLine}{dir}" +
                $"{Environment.NewLine}{Environment.NewLine}{ex.Message}" +
                $"{Environment.NewLine}{Environment.NewLine}请换一个目录。",
                "KZip — 目录不可写",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);

            PickDirectory(forcePrompt: true);
            return;
        }

        var desktopShortcut=_desktop.Checked;
        var associate=_assoc.Checked;
        _desktop.Enabled=_assoc.Enabled=_dirBox.Enabled=false;
        _install.Enabled = false;
        _cancel.Enabled = false;
        _progress.Visible = true;
        _progress.Animate(true);
        _status.Text = "正在解压…";

        try
        {
            var progress = new Progress<string>(s => _status.Text = s);

            await Task.Run(() => Program.ExtractPayload(dir, progress));

            _status.Text = "正在注册…";

            var args = new List<string> { "--install", dir };

            if (associate)
            {
                args.Add("--with-associations");
            }

            await Task.Run(() => Program.RunKZip(dir, args));

            _status.Text = "正在创建快捷方式…";
            await Task.Run(() => Program.CreateShortcuts(dir, desktopShortcut));

            _progress.Animate(false);
            _progress.Value = _progress.Maximum;
            _status.Text = "安装完成";
            _status.ForeColor = Color.FromArgb(47, 168, 79);

            SetupStyle.Show(this,
                $"KZip 已安装到：{Environment.NewLine}{dir}" +
                $"{Environment.NewLine}{Environment.NewLine}" +
                $"可以从开始菜单或桌面快捷方式启动。",
                "KZip — 安装完成",
                MessageBoxButtons.OK, MessageBoxIcon.Information);

            _cancel.Enabled=true;
            Close();
        }
        catch (Exception ex)
        {
            _progress.Animate(false);
            _progress.Visible = false;
            _status.Text = "安装失败";
            _status.ForeColor = Color.FromArgb(229, 72, 77);

            SetupStyle.Show(this,
                $"安装失败：{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "KZip — 安装失败",
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            _desktop.Enabled=_assoc.Enabled=_dirBox.Enabled=true;
            _install.Enabled = true;
            _cancel.Enabled = true;
        }
    }
}
