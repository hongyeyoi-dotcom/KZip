using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed class CreateArchiveForm : Form
{
    private const int ContentWidth = 760;

    private readonly ListView _fileList = new();
    private readonly Label _sumLabel = new();
    private readonly SourceSizes _sizes = new();
    private HomeAction _dropTarget = null!;
    private readonly Button _remove = new() { Text = "移除", Enabled = false };

    private readonly TextBox _name = new();
    private readonly TextBox _destFolder = new();
    private readonly ComboBox _format = new StudioChoice();
    private readonly ComboBox _level = new StudioChoice();
    private readonly ComboBox _volume = new StudioChoice();
    private readonly Button _passwordButton = new();
    private readonly Button _sfxButton = new();
    private readonly Label _formatHint = new();

    private readonly ComboBox _zipCipher = new StudioChoice();
    private readonly CheckBox _encryptNames = new() { Text = "加密文件名（仅 7Z）" };
    private readonly CheckBox _testAfter = new() { Text = "测试压缩文件" };
    private readonly CheckBox _deleteSource = new() { Text = "完成后将源文件移至回收站" };
    private readonly CheckBox _eachSource = new() { Text = "每个文件或文件夹单独压缩" };
    private readonly Label _eachHint = new();
    private readonly TextBox _password = new();
    private readonly TextBox _password2 = new();
    private readonly CheckBox _showPassword = new() { Text = "显示密码" };

    private readonly Button _toggleAdvanced = new();
    private readonly Button _ok = new();
    private readonly Button _cancel = new();

    private TableLayoutPanel? _fileListSection;
    private TableLayoutPanel? _settingsSection;
    private TableLayoutPanel? _advancedSection;
    private TableLayoutPanel? _buttonBar;

    private long _customVolumeBytes;
    private bool _advancedShown;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string OutputOverride
    {
        set
        {
            _name.Text = Path.GetFileName(value);
            _destFolder.Text = Path.GetDirectoryName(value) ?? string.Empty;
        }
    }

    public string OutputPath
    {
        get
        {
            var name = _name.Text.Trim();
            if (name.Length == 0)
            {
                return string.Empty;
            }

            name = ForceExtension(name, ExtensionForFormat());
            var dir = _destFolder.Text.Trim();
            return dir.Length == 0 ? name : Path.Combine(dir, name);
        }
    }

    public OutFormat Format => _format.SelectedIndex switch
    {
        1 => OutFormat.SevenZip,
        5 => OutFormat.Rar,
        4 => OutFormat.ZipX,
        2 => OutFormat.Tar,
        3 => OutFormat.GZip,
        6 => OutFormat.Zpaq,
        7 => OutFormat.Brotli,
        _ => OutFormat.Zip,
    };

    public int Level => _level.SelectedIndex switch
    {
        0 => 0,
        1 => 1,
        3 => 9,
        _ => 5,
    };

    public string Password => _password.Text;

    public bool EncryptNames => _encryptNames.Checked && Format is OutFormat.SevenZip or OutFormat.Rar;

    public bool ZipAes => _zipCipher.SelectedIndex == 0;

    public bool Sfx => _sfxButton.Tag is true;

    public long VolumeSizeBytes => _volume.SelectedIndex switch
    {
        1 => 3L * 1024 * 1024,
        2 => 4L * 1024 * 1024,
        3 => 5L * 1024 * 1024,
        4 => 10L * 1024 * 1024,
        5 => 20L * 1024 * 1024,
        6 => 25L * 1024 * 1024,
        7 => 100L * 1024 * 1024,
        8 => 300L * 1024 * 1024,
        9 => 650L * 1024 * 1024,
        10 => 700L * 1024 * 1024,
        11 => 4096L * 1024 * 1024,
        12 => 4813L * 1024 * 1024,
        13 => _customVolumeBytes,
        _ => 0,
    };

    public List<string> Sources =>
        _fileList.Items.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToList();

    public bool TestAfterCreate => _testAfter.Checked;

    public bool DeleteSourcesAfterCreate => _deleteSource.Checked;

    public bool ArchiveEachSource => _eachSource.Checked;

    internal void SetArchiveEachSourceForTest(bool value)
    {
        _eachSource.Checked = value;
    }

    internal void SetPasswordForTest(string password)
    {
        if (!_advancedShown)
        {
            ToggleAdvanced();
        }

        _password.Text = password;
        _password2.Text = password;
    }

    internal string PasswordForTest => Password;

    internal static List<string> PlanIndependentOutputs(IReadOnlyList<string> sources, string typicalOutput)
    {
        var ext = Path.GetExtension(typicalOutput);
        var dir = Path.GetDirectoryName(typicalOutput) ?? Environment.CurrentDirectory;
        var list = new List<string>(sources.Count);
        var used = new HashSet<string>(sources.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);

        foreach (var source in sources)
        {
            var trimmed = source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var stem = Directory.Exists(trimmed)
                ? new DirectoryInfo(trimmed).Name
                : Path.GetFileNameWithoutExtension(trimmed);
            if (string.IsNullOrWhiteSpace(stem))
            {
                stem = "archive";
            }

            var target = Path.Combine(dir, stem + ext);
            for (var n = 1; used.Contains(Path.GetFullPath(target)); n++)
            {
                target = Path.Combine(dir, $"{stem} ({n}){ext}");
            }

            used.Add(Path.GetFullPath(target));
            list.Add(target);
        }

        return list;
    }

    public CreateArchiveForm(int defaultLevel, string[]? initialSources = null, OutFormat defaultFormat = OutFormat.Zip)
    {
        BuildUi(defaultLevel, initialSources, defaultFormat);
    }

    private void BuildUi(int defaultLevel, string[]? initialSources, OutFormat defaultFormat)
    {
        Text = "新建压缩文件";
        Font = AppFont.Base;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = SystemColors.Control;

        BuildFileList();
        BuildSettings();
        BuildAdvancedPanel();
        BuildButtons();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(20, 16, 20, 16),
        };
        root.ColumnStyles.Clear();
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Clear();

        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 254));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));

        root.Controls.Add(_fileListSection!, 0, 0);
        root.Controls.Add(_settingsSection!, 0, 1);
        root.Controls.Add(_advancedSection!, 0, 2);
        root.Controls.Add(_buttonBar!, 0, 3);
        Controls.Add(root);

        ApplyFormat(defaultFormat);
        ApplyLevel(defaultLevel);
        UpdatePasswordState();
        UpdateSumLabel();
        UpdateAdvancedVisibility();

        if (initialSources is { Length: > 0 })
        {
            AddSources(initialSources);
            SuggestOutputFrom(initialSources[0]);
        }

        AcceptButton = _ok;
        CancelButton = _cancel;

        SkinHooks.Attach(this, Theme.Parse(SettingsStore.Load().Theme));

        Load += (_, _) => ResizeToContent();
        Shown += (_, _) => { ResizeToContent(); MeasureSources(); };
        FormClosed += (_, _) => _sizes.Dispose();
        Disposed += (_, _) => _sizes.Dispose();
        ClientSize = new Size(ContentWidth, 620);

        _ok.Click += (_, _) =>
        {
            if (ValidateInput())
            {
                DialogResult = DialogResult.OK;
            }
            else
            {
                DialogResult = DialogResult.None;
            }
        };
        _cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
    }

    private void ResizeToContent()
    {
        var root = Controls.OfType<TableLayoutPanel>().FirstOrDefault();
        if (root is null)
        {
            return;
        }

        root.PerformLayout();
        var inner = ContentWidth - 24;

        var sections = new[] { _fileListSection, _settingsSection, _advancedSection, _buttonBar };

        var heights = new int[sections.Length];
        var fixedTotal = 0;

        for (var i = 0; i < sections.Length && i < root.RowStyles.Count; i++)
        {
            if (i == 0) continue;

            var sec = sections[i];
            if (sec is null) continue;

            if (!sec.Visible)
            {
                heights[i] = 0;
                continue;
            }

            sec.PerformLayout();
            var h = sec.GetPreferredSize(new Size(inner, 0)).Height;

            if (ReferenceEquals(sec, _buttonBar))
            {
                h = Math.Max(h, UiMetrics.ButtonHeight + 8 + sec.Margin.Vertical);
            }

            if (h <= 0)
            {
                h = Math.Max(1, sec.Controls.Count) * (UiMetrics.RowHeight + UiMetrics.Gap) + 8;
            }

            heights[i] = Math.Max(20, h);
            fixedTotal += heights[i];
        }

        const int MinListFirst = 200;
        var nonClientFirst = Math.Max(0, Height - ClientSize.Height);
        var needH = fixedTotal + MinListFirst + 20 + 6 + nonClientFirst;

        var screenHFirst = (Screen.FromControl(this) ?? Screen.PrimaryScreen)?.WorkingArea.Height ?? 1080;
        var maxHFirst = Math.Max(480, screenHFirst - 24);

        const int LayoutOverhead = 80;
        var needH2 = needH + LayoutOverhead;

        const int MinWindowH = 680;
        Height = Math.Min(maxHFirst, Math.Max(needH2, MinWindowH));

        for (var i = 1; i < heights.Length && i < root.RowStyles.Count; i++)
        {
            var st = root.RowStyles[i];
            st.SizeType = SizeType.Absolute;
            st.Height = heights[i];
        }

        root.PerformLayout();

        SuspendLayout();

        MinimumSize = new Size(ContentWidth + 16, Math.Min(maxHFirst, Math.Max(480, fixedTotal + 200 + 26)));
        root.AutoScroll = true;
        root.AutoScrollMinSize = new Size(0, fixedTotal + 128);
        var area = Screen.FromControl(this).WorkingArea;
        if (Visible && Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);

        if (Width < MinimumSize.Width)
        {
            Width = MinimumSize.Width;
        }

        ResumeLayout(true);
    }

    private void UpdateAdvancedVisibility()
    {
        if (_advancedSection is not null)
        {
            _advancedSection.Visible = _advancedShown;
        }

        _toggleAdvanced.Text = _advancedShown ? "收起选项" : "更多选项";
        ResizeToContent();
    }

    private void BuildFileList()
    {
        _fileList.View = View.Details;
        _fileList.FullRowSelect = true;
        _fileList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        _fileList.BorderStyle = BorderStyle.None;
        _fileList.SmallImageList = ShellIcons.Images;
        _fileList.Columns.Add("名称", 220);
        _fileList.Columns.Add("大小", 90, HorizontalAlignment.Right);
        _fileList.Columns.Add("位置", 200);
        _fileList.Dock = DockStyle.Fill;
        _fileList.Margin = Padding.Empty;
        _fileList.Resize += (_,_) =>
        {
            int width = Math.Max(320, _fileList.ClientSize.Width-4);
            _fileList.Columns[0].Width = width*40/100;
            _fileList.Columns[1].Width = 110;
            _fileList.Columns[2].Width = width-_fileList.Columns[0].Width-110;
        };
        _fileList.SelectedIndexChanged += (_,_) => _remove.Enabled = _fileList.SelectedItems.Count > 0;
        _fileList.KeyDown += (_,e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };

        var skin = Theme.Parse(SettingsStore.Load().Theme).ToSkin();
        _dropTarget = new HomeAction("选择文件", (g,b) =>
        {
            var ink = b.Hot ? skin.Accent : skin.Muted;
            ArchiveArtwork.Tile(g,new(1,1,b.Width-2,b.Height-2),12,
                b.Hot ? Skin.Blend(skin.Surface,skin.Accent,.06f) : skin.Surface, b.Hot ? skin.Accent : skin.Border);
            var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            var cy = b.Height/2;
            if (b.Height >= 112)
            {
                using var icon = new Font("Segoe MDL2 Assets",32,GraphicsUnit.Pixel);
                TextRenderer.DrawText(g,"\uE8F4",icon,new Rectangle(0,cy-55,b.Width,42),skin.Accent,center);
            }
            using var bold = new Font(Font,FontStyle.Bold);
            TextRenderer.DrawText(g,"拖入文件或文件夹",bold,new Rectangle(0,cy-12,b.Width,30),skin.Text,center);
            TextRenderer.DrawText(g,"或点击这里选择文件",Font,new Rectangle(0,cy+16,b.Width,28),ink,center);
        }, AddFiles) { Dock = DockStyle.Fill };
        var sourceArea = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0,0,12,0) };
        sourceArea.Controls.AddRange([_dropTarget,_fileList]);
        foreach (Control target in sourceArea.Controls)
        {
            target.AllowDrop = true;
            target.DragEnter += (_,e) => {
                if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
            };
            target.DragDrop += (_,e) => {
                if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return;
                AddSources(paths);
                if (_fileList.Items.Count > 0) SuggestOutputFrom((string)_fileList.Items[0].Tag!);
            };
        }

        var addFiles = new Button { Text = "添加文件" };
        addFiles.Click += (_, _) => AddFiles();
        var addFolder = new Button { Text = "添加文件夹" };
        addFolder.Click += (_, _) => AddFolder();
        var remove = _remove;
        remove.Click += (_, _) => RemoveSelected();

        var side = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = new Padding(0),
        };
        var widest = new[] { "添加", "添加文件夹", "删除" }
            .Max(t => TextLayout.ButtonWidth(t, AppFont.Base, 20));
        foreach (var b in new[] { addFiles, addFolder, remove })
        {
            b.AutoSize = false;
            b.Width = widest;
            b.Height = UiMetrics.ButtonHeight;
            b.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
            side.Controls.Add(b);
        }

        var listRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
        listRow.ColumnStyles.Clear();
        listRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        listRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        listRow.RowStyles.Clear();
        listRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        listRow.Controls.Add(sourceArea, 0, 0);
        listRow.Controls.Add(side, 1, 0);

        _sumLabel.AutoSize = true;
        _sumLabel.Dock = DockStyle.Fill;
        _sumLabel.MaximumSize = new Size(int.MaxValue, 0);
        _sumLabel.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
        _sumLabel.ForeColor = SystemColors.GrayText;

        _fileListSection = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0),
        };
        _fileListSection.ColumnStyles.Clear();
        _fileListSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _fileListSection.RowStyles.Clear();
        _fileListSection.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _fileListSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _fileListSection.Controls.Add(listRow, 0, 0);
        _fileListSection.Controls.Add(_sumLabel, 0, 1);
    }

    private void BuildSettings()
    {
        var title = new Label
        {
            Text = "保存与格式",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 4),
        };

        var browseName = new Button { Text = "浏览..." };
        browseName.Click += (_, _) => BrowseOutput();
        var nameRow = UiLayout.FieldRow("文件名", DialogKit.Input(_name), browseName);
        _name.PlaceholderText = "输入压缩包名称";
        _destFolder.PlaceholderText = "选择保存位置";

        var browseDest = new Button { Text = "浏览..." };
        browseDest.Click += (_, _) => BrowseDestFolder();
        var destRow = UiLayout.FieldRow("目标文件夹", DialogKit.Input(_destFolder), browseDest);

        _format.DropDownStyle = ComboBoxStyle.DropDownList;

        _format.Items.AddRange(["ZIP", "7Z", "TAR", "GZ", "ZIPX", "RAR", "ZPAQ", "BROTLI"]);
        _format.SelectedIndex = 0;
        _format.SelectedIndexChanged += (_, _) =>
        {
            EnsureExtension();
            UpdatePasswordState();
            UpdateFormatHint();
        };

        _passwordButton.Text = "设置密码...";
        _passwordButton.Click += (_, _) =>
        {
            if (!_advancedShown)
            {
                ToggleAdvanced();
            }

            _password.Focus();
        };

        _sfxButton.Text = "自解压设置...";

        _sfxButton.AutoSize = false;
        _sfxButton.Width = Math.Max(
            TextLayout.ButtonWidth("自解压设置...", AppFont.Base, 16),
            TextLayout.ButtonWidth("已启用自解压（点击取消）", AppFont.Base, 16));
        _sfxButton.Height = UiMetrics.ButtonHeight;
        _sfxButton.Click += (_, _) => ToggleSfx();

        var formatRow = UiLayout.FieldRow("压缩格式", _format, _passwordButton, _sfxButton);

        _formatHint.AutoSize = true;
        _formatHint.Dock = DockStyle.Top;
        _formatHint.MaximumSize = new Size(int.MaxValue, 0);
        _formatHint.ForeColor = SystemColors.GrayText;
        _formatHint.Margin = new Padding(98, 0, 0, 6);

        _volume.DropDownStyle = ComboBoxStyle.DropDownList;
        _volume.Items.AddRange([
            "不分卷", "3 MB", "4 MB", "5 MB", "10 MB", "20 MB",
            "25 MB (Gmail)", "100 MB", "300 MB", "650 MB (CD)", "700 MB (CD)",
            "4 GB (FAT32)", "4.7 GB (DVD)", "自定义大小...",
        ]);
        _volume.SelectedIndex = 0;
        _volume.SelectedIndexChanged += (_, _) => OnVolumeChanged();
        var volumeRow = UiLayout.FieldRow("分卷", _volume);

        _level.DropDownStyle = ComboBoxStyle.DropDownList;
        _level.Items.AddRange(["0-仅存储", "1-快速压缩", "2-正常压缩", "3-极限压缩"]);
        _level.SelectedIndex = 2;
        var levelRow = UiLayout.FieldRow("压缩级别", _level);

        _settingsSection = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Margin = new Padding(0),
            AutoSize = false,
        };
        _settingsSection.ColumnStyles.Clear();
        _settingsSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _settingsSection.RowStyles.Clear();

        int labelWidth = TextRenderer.MeasureText("目标文件夹",Font).Width + UiMetrics.Gap + 4;
        foreach (var row in new[] { nameRow, destRow, formatRow, volumeRow, levelRow })
            row.ColumnStyles[0] = new ColumnStyle(SizeType.Absolute,labelWidth);
        _formatHint.Margin = new Padding(labelWidth,0,0,6);
        var rows = new Control[] { title, nameRow, destRow, formatRow, _formatHint, volumeRow, levelRow };
        for (var i = 0; i < rows.Length; i++)
        {
            _settingsSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rows[i].Dock = DockStyle.None;
            rows[i].Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _settingsSection.Controls.Add(rows[i], 0, i);
        }
    }

    private void BuildAdvancedPanel()
    {
        var cipherRow = UiLayout.FieldRow("加密算法", _zipCipher);
        _zipCipher.DropDownStyle = ComboBoxStyle.DropDownList;
        _zipCipher.Items.AddRange(["AES-256", "ZipCrypto"]);
        _zipCipher.SelectedIndex = 0;
        _zipCipher.SelectedIndexChanged += (_, _) => UpdateFormatHint();

        _encryptNames.AutoSize = true;
        _encryptNames.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

        var toggles = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
        _testAfter.AutoSize = true;
        _testAfter.Margin = new Padding(0, 0, UiMetrics.Gap * 3, 0);
        _deleteSource.AutoSize = true;
        _deleteSource.Margin = new Padding(0);
        toggles.Controls.AddRange([_testAfter, _deleteSource]);

        _eachSource.AutoSize = true;
        _eachSource.Margin = new Padding(0, 0, 0, 2);
        _eachSource.CheckedChanged += (_, _) => UpdateEachSourceHint();

        _eachHint.AutoSize = true;
        _eachHint.Dock = DockStyle.Top;
        _eachHint.MaximumSize = new Size(int.MaxValue, 0);
        _eachHint.ForeColor = SystemColors.GrayText;
        _eachHint.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

        var pwRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
        pwRow.ColumnStyles.Clear();
        pwRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pwRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        pwRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pwRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        pwRow.RowStyles.Clear();
        pwRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var pwLabel = new Label { Text = "密码", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, UiMetrics.Gap, 0) };
        _password.UseSystemPasswordChar = true;
        _password.Dock = DockStyle.Fill;
        _password.Margin = new Padding(0, 0, UiMetrics.Gap * 2, 0);
        _password.TextChanged += (_, _) => UpdatePasswordState();

        var pw2Label = new Label { Text = "重新输入", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, UiMetrics.Gap, 0) };
        _password2.UseSystemPasswordChar = true;
        _password2.Dock = DockStyle.Fill;
        _password2.Margin = new Padding(0);

        pwRow.Controls.Add(pwLabel, 0, 0);
        pwRow.Controls.Add(DialogKit.Input(_password), 1, 0);
        pwRow.Controls.Add(pw2Label, 2, 0);
        pwRow.Controls.Add(DialogKit.Input(_password2), 3, 0);

        _showPassword.AutoSize = true;
        _showPassword.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
        _showPassword.CheckedChanged += (_, _) =>
        {
            var hide = !_showPassword.Checked;
            _password.UseSystemPasswordChar = hide;
            _password2.UseSystemPasswordChar = hide;
        };

        var pwHint = new Label
        {
            Text = "密码留空则不加密。使用 7Z 时还可以隐藏文件名。",
            AutoSize = true,
            Dock = DockStyle.Top,
            MaximumSize = new Size(int.MaxValue, 0),
            ForeColor = Color.DimGray,
            Margin = new Padding(0),
        };

        _advancedSection = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Margin = new Padding(0),
            AutoSize = false,
        };
        _advancedSection.ColumnStyles.Clear();
        _advancedSection.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _advancedSection.RowStyles.Clear();

        var advRows = new Control[] { PageLayout.Heading("处理选项"), toggles, _eachSource, _eachHint,
            PageLayout.Heading("密码与加密"), pwRow, cipherRow, _encryptNames, _showPassword, pwHint };
        for (var i = 0; i < advRows.Length; i++)
        {
            _advancedSection.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            advRows[i].Dock = DockStyle.None;
            advRows[i].Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _advancedSection.Controls.Add(advRows[i], 0, i);
        }
    }

    private void BuildButtons()
    {
        _toggleAdvanced.Text = "更多选项";
        _toggleAdvanced.AutoSize = false;
        _toggleAdvanced.Width = TextLayout.ButtonWidth("收起选项", AppFont.Base, 24);
        _toggleAdvanced.Anchor = AnchorStyles.Left;
        _toggleAdvanced.MinimumSize = new Size(0, UiMetrics.ButtonHeight);
        _toggleAdvanced.Click += (_, _) => ToggleAdvanced();

        _ok.Text = "开始压缩";
        _cancel.Text = "取消";

        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = false,
            Margin = new Padding(0, UiMetrics.Gap, 0, 0),
        };
        bar.ColumnStyles.Clear();
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Clear();
        bar.RowStyles.Add(new RowStyle(SizeType.Absolute, UiMetrics.ButtonHeight + 4));

        _toggleAdvanced.Margin = new Padding(0, 0, 0, 0);

        _toggleAdvanced.Height = UiMetrics.ButtonHeight;

        var right = UiLayout.ButtonRow(FlowDirection.RightToLeft, _cancel, _ok);
        right.Margin = new Padding(0);
        right.Anchor = AnchorStyles.Right;

        bar.Controls.Add(_toggleAdvanced, 0, 0);
        bar.Controls.Add(right, 1, 0);

        bar.Height = UiMetrics.ButtonHeight + 4;

        _buttonBar = bar;
    }

    private void ToggleAdvanced()
    {
        _advancedShown = !_advancedShown;
        UpdateAdvancedVisibility();
    }

    private void ToggleSfx()
    {
        var on = _sfxButton.Tag is not true;
        if (on && Format != OutFormat.SevenZip)
        {
            AppNotice.Show(this, "自解压 EXE 只支持 7Z 格式。", "KZip");
            return;
        }

        if (on && VolumeSizeBytes > 0)
        {
            AppNotice.Show(this, "自解压 EXE 暂不支持同时分卷。", "KZip");
            return;
        }

        _sfxButton.Tag = on;
        _sfxButton.Text = on ? "已启用自解压（点击取消）" : "自解压设置...";
        EnsureExtension();
    }

    private void OnVolumeChanged()
    {
        UpdateFormatHint();
        if (_volume.SelectedIndex != 13)
        {
            EnsureExtension();
            return;
        }

        using var ask = new VolumeInputForm(_customVolumeBytes);
        if (ask.ShowDialog(this) == DialogResult.OK)
        {
            _customVolumeBytes = ask.Bytes;
            EnsureExtension();
        }
        else
        {
            _volume.SelectedIndex = 0;
        }
    }

    private void ApplyFormat(OutFormat format)
    {
        _format.SelectedIndex = format switch
        {
            OutFormat.SevenZip => 1,
            OutFormat.Tar => 2,
            OutFormat.GZip => 3,
            OutFormat.Rar => 5,
            OutFormat.ZipX => 4,
            OutFormat.Zpaq => 6,
            OutFormat.Brotli => 7,
            _ => 0,
        };
        UpdateFormatHint();
    }

    private void ApplyLevel(int level)
    {
        _level.SelectedIndex = level switch
        {
            <= 0 => 0,
            <= 2 => 1,
            <= 6 => 2,
            _ => 3,
        };
    }

    private void UpdateFormatHint()
    {
        bool supported=Format is OutFormat.SevenZip or OutFormat.Zip or OutFormat.ZipX or OutFormat.Rar;
        _volume.Enabled=supported;
        if (!supported && _volume.SelectedIndex>0) _volume.SelectedIndex=0;
        if (ArchiveService.UsesNumberedVolumes(Format,VolumeSizeBytes))
        {
            _formatHint.Text="分卷从 .001 开始，同名旧分卷会保留";
            return;
        }
        _formatHint.Text = Format switch
        {
            OutFormat.SevenZip => "压缩率最高，可加密文件名",
            OutFormat.Rar => RarCli.IsAvailable
                ? "由本机 WinRAR 生成，可加密文件名"
                : "需要安装 WinRAR 才能创建",
            OutFormat.Tar => "仅打包不压缩，保留文件权限",
            OutFormat.GZip => "只能压缩单个文件",
            OutFormat.ZipX => "ZIP 容器 + 扩展压缩方法，兼容性略低",
            OutFormat.Zpaq => ZpaqCli.IsAvailable
                ? "归档型格式，去重强、支持多版本"
                : "缺少 zpaq64.exe，无法创建",
            OutFormat.Brotli => BrotliCli.IsAvailable
                ? "单文件压缩，网页传输常用"
                : "缺少 brotli.exe，无法创建",
            _ => "兼容性最好，可 AES-256 加密",
        };
    }

    private void UpdatePasswordState()
    {
        var is7z = Format == OutFormat.SevenZip;
        var isZip = Format == OutFormat.Zip;

        var isRar = Format == OutFormat.Rar;
        var isZpaq = Format == OutFormat.Zpaq;
        var canPassword = is7z || isZip || isRar || isZpaq;

        _passwordButton.Enabled = canPassword;
        _password.Enabled = canPassword;
        _password2.Enabled = canPassword;
        _showPassword.Enabled = canPassword;
        _zipCipher.Visible = isZip;
        _zipCipher.Enabled = isZip && _password.Text.Length > 0;
        _encryptNames.Visible = is7z || isRar;
        _encryptNames.Enabled = (is7z || isRar) && _password.Text.Length > 0;
        _sfxButton.Enabled = is7z;

        if (!is7z && _sfxButton.Tag is true)
        {
            _sfxButton.Tag = null;
            _sfxButton.Text = "自解压设置...";
        }
    }

    private void MeasureSources()
    {
        if (Visible) _ = _sizes.MeasureAsync(Sources.ToArray(), UpdateSumLabel);
    }

    private void UpdateSumLabel()
    {
        var count = _fileList.Items.Count;
        _dropTarget.Visible = count == 0;
        _fileList.Visible = count > 0;
        _sumLabel.Visible = count > 0;
        long total = 0;
        bool pending = false, unknown = false;
        foreach (ListViewItem item in _fileList.Items)
        {
            if (!_sizes.TryGet((string)item.Tag!, out var bytes)) { pending = true; continue; }
            if (bytes == null || bytes > long.MaxValue - total) unknown = true;
            else total += bytes.Value;
            string size = bytes.HasValue ? FormatSize(bytes.Value) : "未知";
            if (item.SubItems[1].Text != size) item.SubItems[1].Text = size;
        }
        var summary = pending ? "正在统计大小…" : unknown ? "部分大小未知" : $"预计共 {FormatSize(total)}";
        _sumLabel.Text = $"已添加 {count} 项    {summary}";
        UpdateEachSourceHint();
    }

    private void UpdateEachSourceHint()
    {
        if (_eachHint.IsDisposed)
        {
            return;
        }

        if (!_eachSource.Checked)
        {
            _eachHint.Text = string.Empty;
            return;
        }

        var count = Sources.Count;
        _eachHint.Text = count switch
        {
            0 => "尚未添加文件",
            1 => "将生成 1 个压缩文件（只有 1 个源）",
            _ => $"将生成 {count} 个压缩文件",
        };
    }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
    }

    private void AddFiles()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Title = "选择要压缩的文件" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        AddSources(dialog.FileNames);
        SuggestOutputFrom(dialog.FileNames[0]);
    }

    private void AddFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "选择要压缩的文件夹" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            AddSources([dialog.SelectedPath]);
            SuggestOutputFrom(dialog.SelectedPath);
        }
    }

    private void AddSources(IEnumerable<string> paths)
    {
        var existing = new HashSet<string>(Sources, StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                continue;
            }

            if (!existing.Add(path))
            {
                continue;
            }

            var item = new ListViewItem(Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)))
            {
                Tag = path,
            };
            item.ImageIndex = Directory.Exists(path) ? ShellIcons.ForFolder() : ShellIcons.ForFile(path);
            item.SubItems.Add("…");
            item.SubItems.Add(Path.GetDirectoryName(path) ?? string.Empty);
            _fileList.Items.Add(item);
        }

        UpdateSumLabel();
        MeasureSources();
    }

    private void RemoveSelected()
    {
        foreach (var item in _fileList.SelectedItems.Cast<ListViewItem>().ToList())
        {
            _fileList.Items.Remove(item);
        }

        UpdateSumLabel();
        MeasureSources();
    }

    private void BrowseOutput()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "保存压缩文件",
            Filter = Format switch
            {
                OutFormat.Tar => "TAR 压缩文件|*.tar",
                OutFormat.GZip => "GZip 压缩文件|*.gz",
                OutFormat.SevenZip => Sfx ? "自解压 EXE|*.exe" : "7Z 压缩文件|*.7z",
                OutFormat.Rar => "RAR 压缩文件|*.rar",
                OutFormat.Zpaq => "ZPAQ 压缩文件|*.zpaq",
                OutFormat.Brotli => "Brotli 压缩文件|*.br",
                _ => "ZIP 压缩文件|*.zip",
            },
            OverwritePrompt = false,
        };

        var current = OutputPath;
        if (current.Length > 0)
        {
            dialog.FileName = Path.GetFileName(current);
            var dir = Path.GetDirectoryName(current);
            if (Directory.Exists(dir))
            {
                dialog.InitialDirectory = dir;
            }
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _name.Text = Path.GetFileName(dialog.FileName);
            _destFolder.Text = Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
        }
    }

    private void BrowseDestFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "选择压缩文件保存到的文件夹" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _destFolder.Text = dialog.SelectedPath;
        }
    }

    private void SuggestOutputFrom(string source)
    {
        if (_name.Text.Length > 0)
        {
            return;
        }

        var trimmed = source.TrimEnd(Path.DirectorySeparatorChar);
        var dir = Path.GetDirectoryName(trimmed);
        var stem = Directory.Exists(trimmed)
            ? new DirectoryInfo(trimmed).Name
            : Path.GetFileNameWithoutExtension(trimmed);

        var extension = ExtensionForFormat();
        var name = stem + extension;
        if (string.Equals(trimmed, Path.Combine(dir ?? "",name), StringComparison.OrdinalIgnoreCase))
            name = stem + " (1)" + extension;
        _name.Text = name;
        _destFolder.Text = dir ?? Environment.CurrentDirectory;
    }

    private string ExtensionForFormat() => Format switch
    {
        OutFormat.Tar => ".tar",
        OutFormat.GZip => ".gz",
        OutFormat.SevenZip => Sfx ? ".exe" : ".7z",
        OutFormat.Rar => ".rar",
        OutFormat.ZipX => ".zipx",
        OutFormat.Zpaq => ".zpaq",
        OutFormat.Brotli => ".br",
        _ => ".zip",
    };

    private void EnsureExtension()
    {
        if (_name.Text.Length == 0)
        {
            return;
        }

        _name.Text = ForceExtension(_name.Text, ExtensionForFormat());
    }

    internal static string ForceExtension(string path, string expected)
    {
        var name = Path.GetFileName(path);
        var dir = path[..^name.Length];

        var ext = Path.GetExtension(name);
        var extIsReal = ext.Length > 1 &&
                        ext.Skip(1).All(c => char.IsLetterOrDigit(c));

        var stem = extIsReal ? name[..^ext.Length] : name;
        if (string.Equals(ext, expected, StringComparison.OrdinalIgnoreCase) && extIsReal)
        {
            return path;
        }

        return dir + stem + expected;
    }

    private bool ValidateInput()
    {
        if (Sources.Count == 0)
        {
            AppNotice.Show(this, "请至少添加一个文件或文件夹。", "KZip");
            return false;
        }

        if (_name.Text.Trim().Length == 0)
        {
            AppNotice.Show(this, "请填写压缩文件名。", "KZip");
            return false;
        }

        var expected = ExtensionForFormat();
        var fixedName = ForceExtension(_name.Text.Trim(), expected);
        if (!string.Equals(fixedName, _name.Text.Trim(), StringComparison.Ordinal))
        {
            _name.Text = fixedName;
        }

        if (Format == OutFormat.Rar && !RarCli.IsAvailable)
        {
            AppNotice.Show(
                this,
                "创建 RAR 需要本机安装 WinRAR（KZip 会调用它的 Rar.exe）。\n\n" +
                "RAR 的压缩算法没有公开实现，无法内置。装好 WinRAR 后重新打开这个窗口即可。",
                "KZip");
            return false;
        }

        if (Format == OutFormat.GZip && (Sources.Count != 1 || Directory.Exists(Sources[0])))
        {
            AppNotice.Show(this, "GZip 只能压缩单个文件。", "KZip");
            return false;
        }

        if (Format == OutFormat.Brotli && (Sources.Count != 1 || Directory.Exists(Sources[0])))
        {
            AppNotice.Show(this, "Brotli 只能压缩单个文件。", "KZip");
            return false;
        }

        if (Format == OutFormat.Zpaq && !ZpaqCli.IsAvailable)
        {
            AppNotice.Show(this,
                "创建 ZPAQ 需要 third_party\\zpaq\\zpaq64.exe。\n\n" +
                "请确认它随 KZip 一起发布。",
                "KZip");
            return false;
        }

        if (Format == OutFormat.Brotli && !BrotliCli.IsAvailable)
        {
            AppNotice.Show(this,
                "创建 Brotli 需要 third_party\\brotli\\brotli.exe。\n\n" +
                "请确认它随 KZip 一起发布。",
                "KZip");
            return false;
        }

        if (Password.Length > 0)
        {
            if (Format is not (OutFormat.SevenZip or OutFormat.Zip or OutFormat.Rar or OutFormat.Zpaq))
            {
                AppNotice.Show(this, "TAR/GZip/Brotli 不支持密码。", "KZip");
                return false;
            }

            if (!string.Equals(_password.Text, _password2.Text, StringComparison.Ordinal))
            {
                AppNotice.Show(this, "两次输入的密码不一致。", "KZip");
                return false;
            }
        }

        if (Sfx && Format != OutFormat.SevenZip)
        {
            AppNotice.Show(this, "自解压 EXE 只支持 7Z 格式。", "KZip");
            return false;
        }

        if (Sfx && VolumeSizeBytes > 0)
        {
            AppNotice.Show(this, "自解压 EXE 暂不支持同时分卷。", "KZip");
            return false;
        }

        if (ArchiveEachSource && Format is OutFormat.GZip or OutFormat.Brotli)
        {
            AppNotice.Show(this, "GZip / Brotli 本身就是一个源一个包，无需勾选独立压缩。", "KZip");
            return false;
        }

        try
        {
            var sources=Sources;
            List<string> outputs=ArchiveEachSource ? PlanIndependentOutputs(sources,OutputPath) : [OutputPath];
            ArchiveService.ValidateTargets(outputs,sources,DeleteSourcesAfterCreate);
            if (ArchiveService.UsesNumberedVolumes(Format,VolumeSizeBytes))
            {
                foreach (var output in outputs) SevenZipOutput.RejectExistingParts(output);
            }
            else
            {
                var collisions=outputs.Where(File.Exists).ToList();
                if (collisions.Count>0)
                {
                    var names=string.Join(Environment.NewLine,collisions.Take(5));
                    var extra=collisions.Count>5 ? $"\n另有 {collisions.Count-5} 项" : "";
                    using var prompt=new NoticeForm(
                        $"目标文件夹中已有 {collisions.Count} 个同名文件，要替换吗？\n\n{names}{extra}",
                        "KZip",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2,"替换文件","返回修改");
                    if (prompt.ShowDialog(this)!=DialogResult.Yes) return false;
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            AppNotice.Show(this,ex.Message,"KZip");
            return false;
        }
        var dir = _destFolder.Text.Trim();
        if (dir.Length > 0)
        {
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                AppNotice.Show(this, $"无法创建目标文件夹：{ex.Message}", "KZip");
                return false;
            }
        }

        return true;
    }
}

internal sealed class VolumeInputForm : Form
{
    private readonly NumericUpDown _mb = new();
    private readonly long _initial;

    public long Bytes => (long)_mb.Value * 1024L * 1024L;

    public VolumeInputForm(long currentBytes)
    {
        _initial = currentBytes;

        Text = "自定义分卷大小";
        Font = AppFont.Base;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;

        _mb.Minimum = 1;
        _mb.Maximum = 1024m * 1024m;
        _mb.Value = _initial > 0
            ? Math.Clamp(_initial / (1024m * 1024m), 1, 1024m * 1024m)
            : 100;
        _mb.Dock = DockStyle.Fill;

        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(DialogKit.Stack(-1,
            DialogKit.Intro("\uE8C8","设置每卷容量","最后一个分卷可能较小。1 GB 等于 1,024 MB。"),
            PageLayout.Field("分卷大小（MB）", _mb),
            UiLayout.ButtonRow(FlowDirection.RightToLeft, cancel, ok)));
        SkinHooks.Attach(this, Theme.Parse(SettingsStore.Load().Theme));
        DialogKit.Fit(this,510,247);
    }
}
