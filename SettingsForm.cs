using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly CheckBox _gridLines = new() { Text = "显示网格线", AutoSize = true };
    private readonly CheckBox _fullRow = new() { Text = "整行选择", AutoSize = true };
    private readonly CheckBox _fastDnd = new()
    {
        Text = "快速拖放，直接写入目标文件夹",
        AutoSize = true,
    };
    private readonly CheckBox _openAfterExtract = new() { Text = "解压完成后打开目标文件夹", AutoSize = true };
    private readonly CheckBox _confirmOverwrite = new() { Text = "覆盖同名文件前询问", AutoSize = true };
    private readonly CheckBox _scanBeforeExtract = new() { Text = "解压前用 Windows AMSI 检查恶意文件（可选，较慢）", AutoSize = true };
    private readonly CheckBox _useVolumeShadow = new()
    {
        Text = "使用卷影副本（VSS）读取被占用的文件",
        AutoSize = true,
    };
    private readonly CheckBox _showCompressed = new() { Text = "显示“压缩后大小”列", AutoSize = true };
    private readonly CheckBox _showModified = new() { Text = "显示“修改日期”列", AutoSize = true };
    private readonly CheckBox _showMethod = new() { Text = "显示“压缩方法”列", AutoSize = true };
    private readonly CheckBox _showCrc = new() { Text = "显示“CRC”列", AutoSize = true };
    private readonly CheckBox _suppressCompletion = new()
    {
        Text = "任务成功时只更新状态栏",
        AutoSize = true,
    };
    private readonly CheckBox _doubleClickSmart = new()
    {
        Text = "双击时智能解压",
        AutoSize = true,
    };
    private readonly CheckBox _doubleClickSmartDelete = new()
    {
        Text = "智能解压成功后将原包移到回收站",
        AutoSize = true,
    };
    private readonly ComboBox _theme = new StudioChoice();
    private readonly ComboBox _format = new StudioChoice();
    private readonly NumericUpDown _level = new();
    private readonly CheckBox _shellFile = new() { Text = "文件：用 KZip 压缩", AutoSize = true };
    private readonly CheckBox _shellFolder = new() { Text = "文件夹：用 KZip 压缩", AutoSize = true };
    private readonly CheckBox _shellHere = new() { Text = "压缩包：解压到当前文件夹", AutoSize = true };
    private readonly CheckBox _shellTo = new() { Text = "压缩包：解压到子文件夹", AutoSize = true };
    private readonly Label _shellStatus = new();
    private readonly Label _assocStatus = new();
    private readonly Dictionary<string, CheckBox> _assoc = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<(string Title, CheckBox Box, List<CheckBox> Items)> _assocGroups = [];

    private bool _syncingAssoc;

    private readonly List<TextBox> _directoryBoxes = [];

    private bool _syncingSmart;

    internal (bool Plain, bool Delete) SmartTogglesForTest =>
        (_doubleClickSmart.Checked, _doubleClickSmartDelete.Checked);

    internal void ClickSmartToggleForTest(bool delete)
    {
        if (delete)
        {
            _doubleClickSmartDelete.Checked = true;
        }
        else
        {
            _doubleClickSmart.Checked = true;
        }
    }

    internal void ResetDefaultsForTest() => ApplyDefaults();

    private void ApplyDefaults()
    {
        _gridLines.Checked = false;
        _fullRow.Checked = true;
        _fastDnd.Checked = true;
        _openAfterExtract.Checked = false;
        _confirmOverwrite.Checked = true;
        _useVolumeShadow.Checked = false;
        _suppressCompletion.Checked = false;
        _doubleClickSmart.Checked = false;
        _doubleClickSmartDelete.Checked = false;
        _format.SelectedIndex = 0;
        _level.Value = 5;
        _shellFile.Checked = true;
        _shellFolder.Checked = true;
        _shellHere.Checked = true;
        _shellTo.Checked = true;
    }

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        Text = "设置";

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(Math.Min(830,area.Width), Math.Min(520,area.Height));
        Size = new Size(Math.Min(1000, area.Width-32), Math.Min(750, area.Height-48));
        StartPosition = FormStartPosition.CenterParent;
        Font = AppFont.Base;

        var tabs = new FlatTabControl { Dock = DockStyle.Fill };
        tabs.AddPage(BuildGeneralTab());
        tabs.AddDeferred("解压", BuildExtractTab);
        tabs.AddDeferred("压缩", BuildCompressTab);
        tabs.AddDeferred("上下文菜单", BuildShellTab);
        tabs.AddDeferred("文件关联", BuildAssociationTab);
        tabs.AddDeferred("安全", BuildSecurityTab);
        tabs.AddDeferred("查看", BuildViewTab);
        tabs.AddDeferred("高级", BuildAdvancedTab);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = Math.Max(36,UiMetrics.ButtonHeight)+30, Padding = new Padding(18,13,18,14) };
        var ok = new Button { Text = "保存设置", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };

        var buttonRow = UiLayout.ButtonRow(FlowDirection.RightToLeft, cancel, ok);
        buttonRow.Dock = DockStyle.Fill;

        buttonRow.Margin = new Padding(0, UiMetrics.Gap, UiMetrics.Pad, UiMetrics.Gap);

        bottom.Controls.Add(buttonRow);
        CancelButton = cancel;
        AcceptButton = ok;
        ok.Click += (_, _) => SaveToSettings();

        Controls.Add(tabs);
        Controls.Add(bottom);

        SkinHooks.Attach(this, Theme.Parse(_settings.Theme));

        _format.DropDownStyle = ComboBoxStyle.DropDownList;
        _format.Items.Clear();
        _format.Items.AddRange(["ZIP", "TAR", "GZip", "7Z"]);
        _format.Width = Math.Max(UiMetrics.ComboMinWidth("Brotli"), 160);

        _level.Minimum = 0;
        _level.Maximum = 9;
        _level.Width = UiMetrics.NumberMinWidth(9);

        _doubleClickSmart.CheckedChanged += (_, _) => SyncSmartToggles(_doubleClickSmart);
        _doubleClickSmartDelete.CheckedChanged += (_, _) => SyncSmartToggles(_doubleClickSmartDelete);
        LoadFromSettings();

        Control[] values = [_format,_level,_theme,_fastDnd,_openAfterExtract,_confirmOverwrite,
            _doubleClickSmart,_doubleClickSmartDelete,_shellFile,_shellFolder,_shellHere,_shellTo,
            _showCompressed,_showModified,_showMethod,_showCrc,_useVolumeShadow,_scanBeforeExtract,
            _shellStatus,_assocStatus];
        Disposed += (_,_) => { foreach (var c in values) if (!c.IsDisposed) c.Dispose(); };
    }

    private TabPage BuildGeneralTab()
    {
        _gridLines.AutoSize = true;
        _gridLines.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

        _fullRow.AutoSize = true;
        _fullRow.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

        var language = new Label
        {
            Text = "界面语言    简体中文",
            AutoSize = true,
        };

        _suppressCompletion.AutoSize = true;
        _suppressCompletion.MaximumSize = new Size(int.MaxValue, 0);

        var suppressNote = PageLayout.Note(
            "仍会显示错误、警告和需要你确认的操作。");

        var config = PageLayout.Note($"配置文件：{Paths.SettingsFile}");

        return PageLayout.Tab("常规",
            PageLayout.Heading("文件列表"), _gridLines, _fullRow,
            PageLayout.Spacer(), PageLayout.Heading("任务通知"), _suppressCompletion, suppressNote,
            PageLayout.Spacer(), PageLayout.Heading("语言与配置"), language,
            config);
    }

    private TabPage BuildExtractTab()
    {
        _fastDnd.AutoSize = true;
        _fastDnd.MaximumSize = new Size(int.MaxValue, 0);

        _openAfterExtract.AutoSize = true;
        _confirmOverwrite.AutoSize = true;

        _doubleClickSmart.AutoSize = true;
        _doubleClickSmart.MaximumSize = new Size(int.MaxValue, 0);

        _doubleClickSmartDelete.AutoSize = true;
        _doubleClickSmartDelete.MaximumSize = new Size(int.MaxValue, 0);

        var hint = PageLayout.Note("保留文件夹结构。目标程序不支持快速拖放时，关闭此项即可使用临时目录。");
        var smartHint = PageLayout.Note("将 KZip 设为默认打开程序后生效。压缩包内只有一个顶层项目时直接解压，多个项目时会创建同名文件夹。两个选项互斥。");

        return PageLayout.Tab("解压",
            PageLayout.Heading("拖出文件"), _fastDnd,
            hint,
            PageLayout.Spacer(),
            PageLayout.Heading("解压行为"), _openAfterExtract, _confirmOverwrite,
            PageLayout.Spacer(),
            PageLayout.Heading("双击打开压缩包时"),
            _doubleClickSmart, _doubleClickSmartDelete, smartHint);
    }

    private void SyncSmartToggles(CheckBox changed)
    {
        if (_syncingSmart)
        {
            return;
        }

        if (!changed.Checked)
        {
            return;
        }

        _syncingSmart = true;
        try
        {
            if (!ReferenceEquals(changed, _doubleClickSmart))
            {
                _doubleClickSmart.Checked = false;
            }

            if (!ReferenceEquals(changed, _doubleClickSmartDelete))
            {
                _doubleClickSmartDelete.Checked = false;
            }
        }
        finally
        {
            _syncingSmart = false;
        }
    }

    private TabPage BuildCompressTab()
    {
        var hint = PageLayout.Note("级别越高，压缩通常越慢。新建压缩包时可以单独调整。");
        _useVolumeShadow.AutoSize = true;
        var shadowHint = PageLayout.Note("需要管理员权限，仅适用于本地磁盘。无法读取的文件将跳过并在完成后列出。");

        return PageLayout.Tab("压缩",
            PageLayout.Heading("默认压缩参数"),
            PageLayout.Field("默认格式：", _format),
            PageLayout.Field("默认级别：", _level),
            hint,
            PageLayout.Spacer(),
            PageLayout.Heading("文件占用处理"),
            _useVolumeShadow, shadowHint);
    }

    private TabPage BuildShellTab()
    {
        foreach (var cb in new[] { _shellFile, _shellFolder, _shellHere, _shellTo })
        {
            cb.AutoSize = true;
            cb.Margin = new Padding(0, 0, 0, 2);
        }

        var register = new Button { Text = "注册选中项" };
        var unregister = new Button { Text = "全部取消" };
        register.Click += (_, _) =>
        {
            ShellIntegration.Register(_shellFile.Checked, _shellFolder.Checked, _shellHere.Checked, _shellTo.Checked);
            _shellStatus.Text = "已注册。Windows 11 可能将这些操作放在“显示更多选项”里。";
        };
        unregister.Click += (_, _) =>
        {
            ShellIntegration.Unregister();
            _shellStatus.Text = "已取消 KZip 的右键菜单。";
        };
        var buttons = UiLayout.ButtonRow(FlowDirection.LeftToRight, register, unregister);

        _shellStatus.Text = ShellIntegration.IsRegistered() ? "当前已注册右键菜单。" : "当前未注册右键菜单。";
        _shellStatus.AutoSize = true;
        _shellStatus.MaximumSize = new Size(int.MaxValue, 0);
        _shellStatus.ForeColor = Color.DimGray;

        return PageLayout.Tab("上下文菜单",
            PageLayout.Heading("文件和文件夹"),
            _shellFile, _shellFolder, _shellHere, _shellTo,
            PageLayout.Spacer(),
            buttons,
            _shellStatus);
    }

    private TabPage BuildAssociationTab()
    {
        var note = PageLayout.Note(
            "选择扩展名后点击“应用关联”。Windows 可能还会要求你在“默认应用”中确认。");

        var groupsPanel = new SectionStack
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            AutoSize = false,
            AutoScroll = true,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
            Padding = new Padding(0),
        };
        groupsPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        groupsPanel.ColumnStyles.Clear();
        groupsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        groupsPanel.RowStyles.Clear();

        groupsPanel.SuspendLayout();
        int rowHeight=UiMetrics.RowHeight;
        var groupIndex = 0;
        foreach (var group in FileAssociationCatalog.Groups)
        {
            var box = new SectionSurface();
            var inner = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
            };
            inner.SuspendLayout();
            inner.ColumnStyles.Clear();
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            inner.RowStyles.Clear();

            var hint = PageLayout.Note(group.Hint);

            var all = new CheckBox
            {
                Text = group.Title + "    ·    全选",
                Font = AppFont.Title,
                AutoSize = true,
                ThreeState = true,
                AutoCheck = false,
                CheckState = CheckState.Unchecked,
                Margin = new Padding(0, 0, 0, UiMetrics.Gap / 2),
            };

            var grid = new TableLayoutPanel
            {
                ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top, Margin = Padding.Empty
            };
            for (int col=0;col<4;col++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            grid.SuspendLayout();
            var items = new List<CheckBox>();
            foreach (var extension in group.Extensions)
            {
                var check = new CheckBox
                {
                    Text = extension, Tag = "Extension",
                    AutoSize = false,

                    Dock = DockStyle.Fill,
                    MinimumSize = new Size(78,rowHeight+2),
                    Height = rowHeight + 2,
                    Margin = new Padding(0, 0, UiMetrics.Gap, 2),

                    CheckState = FileAssociationService.IsAssociated(extension)
                        ? CheckState.Checked
                        : CheckState.Unchecked,
                };

                check.CheckedChanged += (_, _) => { if (!_syncingAssoc) SyncGroupBoxes(); };
                _assoc[extension] = check;
                items.Add(check);
                var i = items.Count - 1;
                if (i % 4 == 0) grid.RowStyles.Add(new RowStyle(SizeType.Absolute,rowHeight+6));
                grid.Controls.Add(check,i%4,i/4);
            }

            all.Click += (_,_) =>
            {
                bool target=all.CheckState!=CheckState.Checked;
                _syncingAssoc=true;
                try { foreach(var item in items) item.Checked=target; }
                finally { _syncingAssoc=false; }
                SyncGroupBoxes();
            };

            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.Controls.Add(hint, 0, 1);
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.Controls.Add(all, 0, 0);
            inner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            inner.Controls.Add(grid, 0, 2);

            grid.ResumeLayout(false);
            inner.ResumeLayout(false);
            box.Append(inner);

            groupsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            groupsPanel.Controls.Add(box, 0, groupIndex++);
            _assocGroups.Add((group.Title, all, items));
        }

        groupsPanel.ResumeLayout(false);
        var apply = new Button { Text = "应用关联", Left = 20, Top = 406, Width = TextLayout.ButtonWidth("应用关联", null, 20), Height = TextLayout.ButtonHeightFor(TextLayout.DefaultFont) };
        var remove = new Button { Text = "移除关联", Left = apply.Left + apply.Width + 10, Top = 406, Width = TextLayout.ButtonWidth("移除关联", null, 20), Height = TextLayout.ButtonHeightFor(TextLayout.DefaultFont) };
        var selectAll = new Button { Text = "全选", Left = remove.Left + remove.Width + 10, Top = 406, Width = TextLayout.ButtonWidth("全选", null, 20), Height = TextLayout.ButtonHeightFor(TextLayout.DefaultFont) };
        var selectNone = new Button { Text = "取消全选", Left = selectAll.Left + selectAll.Width + 10, Top = 406, Width = TextLayout.ButtonWidth("取消全选", null, 20), Height = TextLayout.ButtonHeightFor(TextLayout.DefaultFont) };
        var openDefault = new Button { Text = "打开 Windows 默认应用", Left = selectNone.Left + selectNone.Width + 10, Top = 406, Width = TextLayout.ButtonWidth("打开 Windows 默认应用", null, 20), Height = TextLayout.ButtonHeightFor(TextLayout.DefaultFont) };

        apply.Click += (_, _) =>
        {
            var selected = _assoc.Where(p => p.Value.Checked).Select(p => p.Key).ToList();
            FileAssociationService.Apply(selected);
            _settings.Associations = selected;
            _assocStatus.Text = selected.Count == 0
                ? "没有勾选扩展名。"
                : $"已应用 {selected.Count} 个扩展名（可能需要重启资源管理器或重新登录）。";
        };

        remove.Click += (_, _) =>
        {
            FileAssociationService.Remove(FileAssociationService.CommonExtensions);
            foreach (var check in _assoc.Values)
            {
                check.Checked = false;
            }

            _settings.Associations.Clear();
            _assocStatus.Text = "已移除 KZip 的关联。";
        };

        selectAll.Click += (_, _) => SetAllAssociations(true);
        selectNone.Click += (_, _) => SetAllAssociations(false);

        openDefault.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppNotice.Show(this, ex.Message, "KZip");
            }
        };

        _assocStatus.Left = 20;
        _assocStatus.Top = 444;
        _assocStatus.Width = 700;
        _assocStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _assocStatus.ForeColor = Color.DimGray;

        var buttonRow = UiLayout.ButtonRow(FlowDirection.LeftToRight, apply, remove, selectAll, selectNone, openDefault);
        buttonRow.WrapContents = true;

        _assocStatus.AutoSize = true;
        _assocStatus.MaximumSize = new Size(int.MaxValue, 0);
        _assocStatus.ForeColor = Color.DimGray;

        SyncGroupBoxes();
        return PageLayout.TabWithScrollingBody(
            "文件关联",
            groupsPanel,
            new Control[] { buttonRow, _assocStatus },
            note);
    }

    private void SetAllAssociations(bool value)
    {
        _syncingAssoc = true;

        try
        {
            foreach (var check in _assoc.Values)
            {
                check.Checked = value;
            }
        }
        finally
        {
            _syncingAssoc = false;
        }

        SyncGroupBoxes();
    }

    private void SyncGroupBoxes()
    {
        foreach (var (_, box, items) in _assocGroups)
        {
            var checkedCount = items.Count(i => i.Checked);
            var state = checkedCount switch
            {
                0 => CheckState.Unchecked,
                var n when n == items.Count => CheckState.Checked,
                _ => CheckState.Indeterminate,
            };

            if (!_syncingAssoc && box.CheckState != state)
            {
                box.CheckState = state;
            }
        }
    }

    private TabPage BuildSecurityTab()
    {
        _scanBeforeExtract.AutoSize = true;
        _scanBeforeExtract.MaximumSize = new Size(int.MaxValue, 0);
        _scanBeforeExtract.Enabled = AmsiScanner.IsAvailable;

        var amsiProbe = AmsiScanner.Probe();
        var status = new Label
        {
            Text = amsiProbe.Available ? "AMSI：可用" : $"AMSI：不可用 — {amsiProbe.Reason}",
            AutoSize = true,
            MaximumSize = new Size(int.MaxValue, 0),
            ForeColor = amsiProbe.Available ? Color.DarkGreen : Color.Firebrick,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };

        var amsiHint = PageLayout.Note(
            "开启后，Windows 会扫描每个文件的前 32 MB。检测到威胁时会停止解压。此功能需要本机杀毒软件支持，可能延长解压时间。");

        return PageLayout.Tab("安全",
            PageLayout.Heading("解压前检查"),
            _scanBeforeExtract,
            status,
            amsiHint);
    }

    private TabPage BuildViewTab()
    {
        foreach (var cb in new[] { _showCompressed, _showModified, _showMethod, _showCrc })
        {
            cb.AutoSize = true;
            cb.Margin = new Padding(0, 0, 0, 2);
        }

        _theme.DropDownStyle = ComboBoxStyle.DropDownList;
        _theme.Width = Math.Max(
            UiMetrics.ComboMinWidth("默认（系统）"),
            UiMetrics.ComboMinWidth("护眼（Paper）"));

        _theme.Items.Clear();
        void ReloadThemeList()
        {
            var all = ThemeStore.All;
            _theme.Items.Clear();
            foreach (var t in all)
            {
                _theme.Items.Add(t.DisplayName);
            }

            var current = Theme.Parse(_settings.Theme);
            var idx = all.ToList().FindIndex(t => t.Id.Equals(current.Id, StringComparison.OrdinalIgnoreCase));
            _theme.SelectedIndex = idx >= 0 ? idx : 0;
        }

        ReloadThemeList();

        var skinButton = new Button { Text = "皮肤管理器..." };
        skinButton.Click += (_, _) =>
        {
            using var form = new ThemeStudioForm(_settings);
            form.ShowDialog(this);

            ThemeStore.Reload();
            ReloadThemeList();
            SkinHooks.Attach(this,Theme.Parse(_settings.Theme));
        };

        var hint = PageLayout.Note("名称和大小列始终显示。窗口大小、分隔条位置和列宽会自动记住。");

        return PageLayout.Tab("查看",
            PageLayout.Heading("显示这些列"),
            _showCompressed, _showModified, _showMethod, _showCrc,
            PageLayout.Spacer(),
            PageLayout.Heading("外观"),
            PageLayout.Field("界面主题：", _theme, skinButton),
            hint);
    }

    private TabPage BuildAdvancedTab()
    {
        var rows = new List<Control>();

        rows.Add(PageLayout.Note(
            "临时目录用于打开预览、兼容拖放和包内编辑。" +
            "改配置目录时会把设置和已记住的密码一起搬过去。"));

        rows.Add(PageLayout.Heading("文件位置"));
        rows.Add(DirectoryRow(
            "配置文件目录：",
            () => Paths.ConfigDir,
            () => Paths.DefaultConfig,
            value =>
            {
                var error = Paths.MoveConfigDir(value);
                if (error is not null)
                {
                    AppNotice.Show(this, error, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }

                SettingsStore.Save(_settings);
                return true;
            }));

        rows.Add(DirectoryRow(
            "解压临时目录：",
            () => Paths.ExtractTempDir,
            DefaultTempDir,
            value =>
            {
                _settings.ExtractTempDir = SamePath(value, DefaultTempDir()) ? null : value;
                return SaveOrWarn();
            }));

        rows.Add(DirectoryRow(
            "压缩临时目录：",
            () => Paths.CompressTempDir,
            DefaultTempDir,
            value =>
            {
                _settings.CompressTempDir = SamePath(value, DefaultTempDir()) ? null : value;
                return SaveOrWarn();
            }));

        var logBox = new TextBox
        {
            ReadOnly = true,
            Text = Paths.LogDir,
        };

        rows.Add(PageLayout.Heading("诊断日志"));
        rows.Add(PageLayout.Field("日志位置", DialogKit.Input(logBox)));

        var openConfig = new Button { Text = "打开配置目录" };
        var openDnd = new Button { Text = "打开拖放日志" };
        var openCli = new Button { Text = "打开命令行日志" };

        openConfig.Click += (_, _) => OpenPath(Paths.ConfigDir);
        openDnd.Click += (_, _) => OpenPath(Path.Combine(Paths.LogDir, "dnd.log"));
        openCli.Click += (_, _) => OpenPath(Path.Combine(Paths.LogDir, "cli.log"));

        rows.Add(UiLayout.ButtonRow(FlowDirection.LeftToRight, openConfig, openDnd, openCli));

        var reset = new Button { Text = "恢复默认设置" };
        reset.Click += (_, _) =>
        {
            ApplyDefaults();

            _settings.ExtractTempDir = null;
            _settings.CompressTempDir = null;
            Paths.MoveConfigDir(Paths.DefaultConfig);
            SaveOrWarn();
            RefillDirectoryBoxes();
            _assocStatus.Text = "已恢复界面默认值（点确定后生效）。";
        };

        rows.Add(UiLayout.ButtonRow(FlowDirection.LeftToRight, reset));

        return PageLayout.Tab("高级", rows.ToArray());
    }

    private bool SaveOrWarn()
    {
        var error = SettingsStore.Save(_settings);

        if (error is null)
        {
            return true;
        }

        AppNotice.Show(
            this,
            $"设置没有保存成功，下次启动会恢复成旧值。{Environment.NewLine}{Environment.NewLine}{error}",
            "KZip — 保存失败",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

        return false;
    }

    private Control DirectoryRow(string label, Func<string> current, Func<string> fallback, Func<string, bool> apply)
    {
        var box = new TextBox
        {
            ReadOnly = true,
            Text = current(),
        };

        var browse = new Button { Text = "浏览…" };
        browse.Click += (_, _) =>
        {
            var start = Directory.Exists(box.Text) ? box.Text : Paths.ConfigDir;
            using var dialog = new FolderBrowserDialog
            {
                Description = $"选择{label.TrimEnd('：')}",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = true,
                SelectedPath = start,

                InitialDirectory = start,
            };

            if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))
            {
                return;
            }

            var accessError = WriteAccess.Check(dialog.SelectedPath);

            if (accessError is not null)
            {
                AppNotice.Show(
                    this,
                    accessError,
                    "KZip — 目录不可写",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            if (apply(dialog.SelectedPath))
            {
                RefillDirectoryBoxes();
            }
        };

        var resetOne = new Button { Text = "默认" };
        resetOne.Click += (_, _) =>
        {
            if (apply(fallback()))
            {
                RefillDirectoryBoxes();
            }
        };

        var row = PageLayout.Field(label, DialogKit.Input(box), browse, resetOne);
        row.Dock = DockStyle.None;
        row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        row.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

        _directoryBoxes.Add(box);
        return row;
    }

    private void RefillDirectoryBoxes()
    {
        if (_directoryBoxes.Count >= 3)
        {
            _directoryBoxes[0].Text = Paths.ConfigDir;
            _directoryBoxes[1].Text = Paths.ExtractTempDir;
            _directoryBoxes[2].Text = Paths.CompressTempDir;
        }
    }

    private static string DefaultTempDir() => Path.Combine(Path.GetTempPath(), "KZip");

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(left).TrimEnd('\\'),
                Path.GetFullPath(right).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void OpenPath(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                StartWithSystemTool("notepad.exe", path);
            }
            else
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                    StartWithSystemTool("explorer.exe", directory);
                }
            }
        }
        catch
        {
        }
    }

    private void LoadFromSettings()
    {
        _gridLines.Checked = _settings.GridLines;
        _fullRow.Checked = _settings.FullRowSelect;
        _fastDnd.Checked = _settings.FastDragDrop;
        _openAfterExtract.Checked = _settings.OpenFolderAfterExtract;
        _confirmOverwrite.Checked = _settings.ConfirmOverwrite;
        _scanBeforeExtract.Checked = _settings.ScanBeforeExtract;
        _useVolumeShadow.Checked = _settings.UseVolumeShadow;
        _suppressCompletion.Checked = !_settings.ShowCompletionDialogs;
        _doubleClickSmart.Checked = _settings.DoubleClickSmartExtract;
        _doubleClickSmartDelete.Checked = _settings.DoubleClickSmartExtractDelete;
        _showCompressed.Checked = _settings.ShowCompressedSize;
        _showModified.Checked = _settings.ShowModified;
        _showMethod.Checked = _settings.ShowMethod;
        _showCrc.Checked = _settings.ShowCrc;

        if (Enum.TryParse<OutFormat>(_settings.DefaultFormat,true,out var format) && Enum.IsDefined(format))
        {
            _format.SelectedIndex = (int)format < _format.Items.Count
                ? (int)format : _format.Items.Add(format.ToString());
        }
        else _format.SelectedIndex = 0;
        _level.Value = Math.Clamp(_settings.CompressionLevel, 0, 9);
        _shellFile.Checked = _settings.ShellFileCompress;
        _shellFolder.Checked = _settings.ShellFolderCompress;
        _shellHere.Checked = _settings.ShellExtractHere;
        _shellTo.Checked = _settings.ShellExtractTo;
    }

    private string? SelectedThemeId()
    {
        try
        {
            var all = ThemeStore.All;
            var index = _theme.SelectedIndex;

            if (index >= 0 && index < all.Count)
            {
                return all[index].Id;
            }
        }
        catch
        {
        }

        return null;
    }
    private void SaveToSettings()
    {
        _settings.GridLines = _gridLines.Checked;
        _settings.FullRowSelect = _fullRow.Checked;
        _settings.FastDragDrop = _fastDnd.Checked;
        _settings.OpenFolderAfterExtract = _openAfterExtract.Checked;
        _settings.ConfirmOverwrite = _confirmOverwrite.Checked;
        _settings.ScanBeforeExtract = _scanBeforeExtract.Checked;
        _settings.UseVolumeShadow = _useVolumeShadow.Checked;
        _settings.ShowCompletionDialogs = !_suppressCompletion.Checked;
        _settings.DoubleClickSmartExtract = _doubleClickSmart.Checked;
        _settings.DoubleClickSmartExtractDelete = _doubleClickSmartDelete.Checked;
        _settings.ShowCompressedSize = _showCompressed.Checked;
        _settings.ShowModified = _showModified.Checked;
        _settings.ShowMethod = _showMethod.Checked;
        _settings.ShowCrc = _showCrc.Checked;
        _settings.SelectTheme(SelectedThemeId() ?? _settings.Theme);
        if (_format.SelectedIndex is >= 0 and < 4) _settings.DefaultFormat = ((OutFormat)_format.SelectedIndex).ToString();
        _settings.CompressionLevel = (int)_level.Value;
        _settings.ShellFileCompress = _shellFile.Checked;
        _settings.ShellFolderCompress = _shellFolder.Checked;
        _settings.ShellExtractHere = _shellHere.Checked;
        _settings.ShellExtractTo = _shellTo.Checked;
    }

    private static void StartWithSystemTool(string exeName, string argument)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, exeName),
                UseShellExecute = true,
            };

            psi.ArgumentList.Add(argument);

            System.Diagnostics.Process.Start(psi);
        }
        catch
        {
        }
    }
}
