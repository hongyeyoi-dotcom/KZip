using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using SharpCompress.Archives;

namespace KZip;

public sealed partial class MainForm : Form
{
    private readonly AppSettings _settings;
    private ArchiveSession? _session;
    private string _currentFolder = "";
    private CancellationTokenSource? _cts;

    private static readonly object ParentRowTag = new();
    private bool _busy;

    private readonly ListView _list;
    private readonly TreeView _tree;
    private readonly TextBox _pathBox;
    private readonly TextBox _searchBox;
    private int _sortColumn = -1;

    private int _hoverIndex = -1;

    private Skin _paintSkin = Skin.Parse("Default");

    private Theme _paintTheme = Theme.Parse("Default");

    private static IconSet _activeIconSet = IconSet.Line;

    private readonly Dictionary<int, SolidBrush> _brushCache = new();

    private SolidBrush BrushFor(Color color)
    {
        var key = color.ToArgb();
        if (_brushCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var brush = new SolidBrush(color);
        _brushCache[key] = brush;
        return brush;
    }

    private void InvalidatePaintCache()
    {
        _paintTheme = Theme.Parse(_settings.Theme);

        _activeIconSet = IconSetFor(_settings.Theme);
        _paintSkin = _paintTheme.ToSkin();

        foreach (var b in _brushCache.Values)
        {
            b.Dispose();
        }

        _brushCache.Clear();
    }

    private int _rowsDrawn;

    private int _drawItemCalls;

    private int _hoverSwitchCount;

    private double _drawItemSeconds;

    internal (int DrawCalls, int HoverSwitches, double TotalMs) DrawStatsForTest()
        => (_drawItemCalls, _hoverSwitchCount, _drawItemSeconds * 1000.0);

    internal void ResetDrawStatsForTest()
    {
        _drawItemCalls = 0;
        _hoverSwitchCount = 0;
        _drawItemSeconds = 0;
    }
    private int _lastRowBackArgb;
    private bool _sortAscending = true;
    private readonly ToolStripStatusLabel _statusLabel = new();

    private readonly ToolStripStatusLabel _versionLabel = new();
    private readonly ActivityRail _progress = new();
    private ToolStripControlHost _progressHost = null!;
    private readonly ToolStripStatusLabel _infoLabel = new();
    private readonly ToolStripButton _cancelButton = new();
    private readonly ToolStripButton _openFolderButton = new();
    private readonly ToolStripMenuItem _extractMenu = new("解压(&E)");
    private readonly ToolStripMenuItem _addFilesMenu = new() { Text = "添加文件..." };
    private readonly ToolStripMenuItem _addFolderMenu = new() { Text = "添加文件夹..." };
    private readonly ToolStripMenuItem _deleteEntryMenu = new() { Text = "删除选中项" };
    private readonly ToolStripMenuItem _recentMenu = new() { Text = "最近打开" };
    private readonly WelcomePanel _welcome = new();
    private readonly Panel _pathPanel = new();
    private readonly TableLayoutPanel _archiveBar = new();
    private readonly ToolStripMenuItem _homeCommand = new("返回首页");
    private readonly ToolStripMenuItem _settingsCommand = new("设置");
    private readonly SplitContainer _split = new();
    private readonly List<FastDragDataObject> _pendingDrags = [];

    public MainForm(string? initialPath)
    {
        Font = AppFont.Base;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(DeviceDpi, DeviceDpi);
        _list = new ListView();
        _tree = new ArchiveTreeView();
        _pathBox = new TextBox();
        _searchBox = new TextBox();

        _settings = SettingsStore.Load();

        Text = "KZip 压缩管理器";
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(UiPx(760),UiPx(480));
        Size = new Size(
            Math.Clamp(SavedPixels(_settings.WindowWidth),MinimumSize.Width,Math.Max(MinimumSize.Width,screen.Width-24)),
            Math.Clamp(SavedPixels(_settings.WindowHeight),MinimumSize.Height,Math.Max(MinimumSize.Height,screen.Height-24)));
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        Font = AppFont.Base;

        BuildUi();
        ApplySettings();
        RebuildRecentMenu();

        UpdateWelcomeState();
        Load += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(initialPath) && File.Exists(initialPath))
            {
                OpenArchive(initialPath);
            }
        };

        DragEnter += OnFileDragEnter;
        DragDrop += OnFileDragDrop;
    }

    private void BuildUi()
    {
        var menu = BuildMenu();
        var toolbar = BuildToolbar();
        var pathPanel = BuildPathBar();
        var split = BuildBrowser();
        BuildWelcome();
        var status = BuildStatusBar();

        AssembleTopLevel(menu, toolbar, pathPanel, split, status);
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MotionMenuStrip { Padding = new Padding(8, 4, 10, 4), Font = new Font(Font.FontFamily, 9f) };

        var fileMenu = new ToolStripMenuItem("文件(&F)");
        fileMenu.DropDownItems.Add(MenuItem("打开压缩包...", Keys.Control | Keys.O, (_, _) => ChooseArchive()));
        fileMenu.DropDownItems.Add(MenuItem("新建压缩包...", Keys.Control | Keys.N, (_, _) => CreateArchive()));
        fileMenu.DropDownItems.Add(_recentMenu);
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add(MenuItem("关闭压缩包", Keys.None, (_, _) => CloseArchive()));
        fileMenu.DropDownItems.Add(MenuItem("属性...", Keys.Alt | Keys.Enter, (_, _) => ShowArchiveInfo()));
        fileMenu.DropDownItems.Add(MenuItem("退出", Keys.Alt | Keys.F4, (_, _) => Close()));

        var extractMenu = _extractMenu;
        extractMenu.DropDownItems.Add(MenuItem("解压到...", Keys.Control | Keys.E, (_, _) => ExtractToDialog()));
        extractMenu.DropDownItems.Add(MenuItem("智能解压（自动判断是否新建文件夹）", Keys.None, (_, _) => ExtractSmart()));
        extractMenu.DropDownItems.Add(MenuItem("解压到当前文件夹", Keys.None, (_, _) => ExtractHere()));
        extractMenu.DropDownItems.Add(MenuItem("解压到 <压缩包名>\\", Keys.None, (_, _) => ExtractToSubfolder()));
        extractMenu.DropDownItems.Add(new ToolStripSeparator());
        extractMenu.DropDownItems.Add(MenuItem("测试压缩包", Keys.Control | Keys.T, (_, _) => TestArchive()));

        var editMenu = new ToolStripMenuItem("编辑(&D)");
        _addFilesMenu.Click += (_, _) => AddFilesToArchive();
        _addFolderMenu.Click += (_, _) => AddFolderToArchive();
        _deleteEntryMenu.Click += (_, _) => DeleteSelectedEntries();
        editMenu.DropDownItems.AddRange([
            _addFilesMenu,
            _addFolderMenu,
            _deleteEntryMenu,
            new ToolStripSeparator(),
            MenuItem("全选", Keys.Control | Keys.A, (_, _) => SelectAllItems()),
            MenuItem("反选", Keys.None, (_, _) => InvertSelection()),
            MenuItem("压缩包注释...", Keys.None, (_, _) => EditComment()),
            MenuItem("刷新", Keys.F5, (_, _) => RefreshList()),
        ]);

        var toolsMenu = new ToolStripMenuItem("工具(&T)");
        toolsMenu.DropDownItems.Add(MenuItem("设置...", Keys.Control | Keys.Oemcomma, (_, _) => OpenSettings()));
        toolsMenu.DropDownItems.Add(new ToolStripSeparator());
        toolsMenu.DropDownItems.Add(MenuItem("皮肤管理器...", Keys.None, (_, _) => OpenSkinManager()));
        toolsMenu.DropDownItems.Add(new ToolStripSeparator());
        toolsMenu.DropDownItems.Add(MenuItem("修复压缩包（ZIP）...", Keys.None, (_, _) => RepairArchive()));
        toolsMenu.DropDownItems.Add(MenuItem("密码管理器...", Keys.None, (_, _) => OpenPasswordManager()));
        toolsMenu.DropDownItems.Add(MenuItem("合并分卷...", Keys.None, (_, _) => MergeVolumes()));
        toolsMenu.DropDownItems.Add(MenuItem("用 7-Zip 引擎解压...", Keys.None, (_, _) => ExtractWith7zDialog()));
        toolsMenu.DropDownItems.Add(new ToolStripSeparator());
        toolsMenu.DropDownItems.Add(MenuItem("注册右键菜单", Keys.None, (_, _) => RegisterShellMenu()));
        toolsMenu.DropDownItems.Add(MenuItem("取消右键菜单", Keys.None, (_, _) => UnregisterShellMenu()));
        toolsMenu.DropDownItems.Add(new ToolStripSeparator());
        toolsMenu.DropDownItems.Add(MenuItem("打开拖放日志", Keys.None, (_, _) => OpenDndLog()));

        var helpMenu = new ToolStripMenuItem("帮助(&H)");
        helpMenu.DropDownItems.Add(MenuItem("关于 KZip", Keys.None, (_, _) => ShowAbout()));

        menu.Items.AddRange([fileMenu, extractMenu, editMenu, toolsMenu, helpMenu]);
        _homeCommand.ToolTipText = "关闭当前压缩包  Ctrl+W";
        _homeCommand.Click += (_, _) => CloseArchive();
        _settingsCommand.Click += (_, _) => OpenSettings();
        var themeCommand = new ToolStripMenuItem("外观", null, (_, _) => OpenSkinManager());
        foreach (var command in new[] { _settingsCommand, themeCommand, _homeCommand })
        {
            command.Alignment = ToolStripItemAlignment.Right;
            menu.Items.Add(command);
        }
        foreach (ToolStripItem item in menu.Items) item.Padding = new Padding(9, 3, 9, 3);
        MainMenuStrip = menu;
        Controls.Add(menu);

        return menu;
    }

    private ToolStrip BuildToolbar()
    {
        var toolbar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(4, 2, 4, 2),
            ImageScalingSize = new Size(32, 32),

            MinimumSize = new Size(0, 64),
        };

        toolbar.Items.Add(ToolButton("打开", ToolIcons.ToolIcon.Open, (_, _) => ChooseArchive()));
        toolbar.Items.Add(ToolButton("新建", ToolIcons.ToolIcon.New, (_, _) => CreateArchive()));
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(ToolButton("解压", ToolIcons.ToolIcon.Extract, (_, _) => ExtractToDialog()));
        toolbar.Items.Add(ToolButton("测试", ToolIcons.ToolIcon.Test, (_, _) => TestArchive()));
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(ToolButton("修复", ToolIcons.ToolIcon.Repair, (_, _) => RepairArchive()));
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add(ToolButton("设置", ToolIcons.ToolIcon.Settings, (_, _) => OpenSettings()));

        _openFolderButton.Text = "打开所在目录";
        _openFolderButton.Image = ToolIcons.Get(ToolIcons.ToolIcon.Reveal, SystemColors.ControlText, ToolIcons.ToolbarSize, _activeIconSet);
        _openFolderButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        _openFolderButton.TextImageRelation = TextImageRelation.ImageAboveText;
        _openFolderButton.AutoSize = false;

        _openFolderButton.Size = new Size(104, 60);
        _openFolderButton.ToolTipText = "在资源管理器中打开当前压缩文件所在目录";
        _openFolderButton.Tag = ToolIcons.ToolIcon.Reveal;
        _openFolderButton.Click += (_, _) => OpenContainingFolder();
        toolbar.Items.Add(_openFolderButton);

        _cancelButton.Overflow = ToolStripItemOverflow.Never;
        _cancelButton.Text = "取消";
        _cancelButton.Image = ToolIcons.Get(ToolIcons.ToolIcon.Cancel, SystemColors.ControlText, ToolIcons.ToolbarSize, _activeIconSet);
        _cancelButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        _cancelButton.TextImageRelation = TextImageRelation.ImageAboveText;
        _cancelButton.AutoSize = false;
        _cancelButton.Size = new Size(PerButtonMinWidth, 60);
        _cancelButton.Tag = ToolIcons.ToolIcon.Cancel;
        _cancelButton.Visible = false;
        _cancelButton.Click += (_, _) => _cts?.Cancel();
        toolbar.Items.Add(_cancelButton);

        Controls.Add(toolbar);

        return toolbar;
    }

    private Panel BuildPathBar()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 3,
            Padding = new Padding(12, 6, 12, 6), Margin = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(UiPx(222), Font.Height * 10)));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var up = new Button
        {
            Text = "↑ 上级", AutoSize = true, Dock = DockStyle.Fill,
            Padding = new Padding(6,0,6,0), Margin = new Padding(0,0,8,0)
        };
        up.Click += (_,_) => NavigateUp();
        _pathBox.ReadOnly = true;
        _pathBox.AccessibleName = "压缩包内路径";
        _searchBox.AccessibleName = "搜索当前目录";
        _searchBox.PlaceholderText = "搜索当前目录  Ctrl+F";
        _searchBox.TextChanged += (_,_) => RefreshList();
        _searchBox.KeyDown += (_,e) =>
        {
            if(e.KeyCode is Keys.Enter or Keys.Down && VisibleContentCount>0)
            {
                int first=_currentFolder.Length==0 ? 0 : 1;
                _list.Focus();
                _list.SelectedIndices.Clear();
                _list.SelectedIndices.Add(first);
                _list.Items[first].Focused=true;
                _list.EnsureVisible(first);
                e.SuppressKeyPress=true;
                return;
            }
            if (e.KeyCode != Keys.Escape) return;
            if (_searchBox.TextLength > 0) _searchBox.Clear();
            else _list.Focus();
            e.SuppressKeyPress = true;
        };
        bar.Controls.Add(up,0,0);
        bar.Controls.Add(new ArchiveField(_pathBox,"\uE8B7",() => _paintSkin) { Margin = new Padding(0,0,10,0) },1,0);
        bar.Controls.Add(new ArchiveField(_searchBox,"\uE721",() => _paintSkin),2,0);
        _pathPanel.Margin = Padding.Empty;
        _pathPanel.Controls.Add(bar);
        return _pathPanel;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_session != null && !_busy)
        {
            if(keyData==(Keys.Control|Keys.A) && _searchBox.Focused)
            {
                _searchBox.SelectAll();
                return true;
            }
            if (keyData == (Keys.Control | Keys.F))
            {
                _searchBox.Focus();
                _searchBox.SelectAll();
                return true;
            }
            if (keyData == (Keys.Control | Keys.W)) { CloseArchive(); return true; }
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }

    private SplitContainer BuildBrowser()
    {
        var split = _split;
        split.Dock = DockStyle.Fill;
        split.SplitterDistance = 260;
        split.FixedPanel = FixedPanel.Panel1;

        _tree.BorderStyle = BorderStyle.None;
        _tree.ShowLines = false;
        _tree.ItemHeight = Math.Max(UiPx(30), Font.Height + UiPx(8));
        _tree.Indent = UiPx(22);
        _tree.DrawMode=TreeViewDrawMode.OwnerDrawAll;
        _tree.DrawNode+=DrawArchiveNode;
        _tree.ShowNodeToolTips=true;
        _tree.Dock = DockStyle.Fill;
        _tree.HideSelection = false;

        DoubleBufferHelper.Enable(_tree);
        _tree.BeforeExpand+=(_,e)=> { if(e.Node!=null) PopulateBranch(e.Node); };
        _tree.AfterSelect += (_, e) =>
        {
            if (_updatingBrowser || e.Node?.Tag is not string tag)
            {
                return;
            }

            if (tag.StartsWith(FileNodePrefix, StringComparison.Ordinal))
            {
                var key = tag[FileNodePrefix.Length..];
                var parent=ArchiveSession.ParentOf(key);
                if(parent!=_currentFolder || _searchBox.TextLength!=0) ShowFolder(parent);
                SelectListItemByKey(key);
                return;
            }

            ShowFolder(tag);
        };

        var treeContext = new ContextMenuStrip();

        treeContext.Items.Add(MenuItem("解压到...", Keys.None, (_, _) => ExtractTreeSelection(toDialog: true)));
        treeContext.Items.Add(MenuItem("智能解压（自动判断是否新建文件夹）", Keys.None, (_, _) => ExtractTreeSelection(smart: true)));
        treeContext.Items.Add(MenuItem("解压到当前文件夹", Keys.None, (_, _) => ExtractTreeSelection()));
        treeContext.Items.Add(new ToolStripSeparator());
        treeContext.Items.Add(MenuItem("删除这一项...", Keys.None, (_, _) => DeleteTreeSelection()));
        treeContext.Items.Add(MenuItem("添加文件到当前压缩包...", Keys.None, (_, _) => AddFilesToArchive()));
        treeContext.Items.Add(MenuItem("添加文件夹到当前压缩包...", Keys.None, (_, _) => AddFolderToArchive()));

        treeContext.Opening += (_, _) =>
        {
            var hasSession = _session is not null;
            var canEdit = CanEditArchive && !_busy;

            treeContext.Items[0].Enabled = hasSession && !_busy;
            treeContext.Items[1].Enabled = hasSession && !_busy;
            treeContext.Items[2].Enabled = hasSession && !_busy;

            for (var i = 4; i < treeContext.Items.Count; i++)
            {
                treeContext.Items[i].Enabled = canEdit;
            }
        };

        _tree.ContextMenuStrip = treeContext;

        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.Node is not null)
            {
                _tree.SelectedNode = e.Node;
            }
        };

        _list.RetrieveVirtualItem+=RetrieveBrowserRow;
        _list.SearchForVirtualItem+=SearchBrowserRows;
        _list.Dock = DockStyle.Fill;
        _list.BorderStyle = BorderStyle.None;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = true;
        _list.ShowItemToolTips = true;
        _list.HideSelection = false;
        _list.AllowDrop = true;
        _list.OwnerDraw = true;

        DoubleBufferHelper.Enable(_list);

        _list.SmallImageList = _rowImages = CreateRowImages();
        _list.Disposed += (_,_) => _rowImages?.Dispose();
        _tree.ImageList = ShellIcons.Images;
        _list.Columns.Add("名称", 350);
        _list.Columns.Add("大小", 100, HorizontalAlignment.Right);
        _list.Columns.Add("压缩后", 100, HorizontalAlignment.Right);
        _list.Columns.Add("修改时间", 150);
        _list.Columns.Add("方法", 100);
        _list.Columns.Add("CRC", 90, HorizontalAlignment.Right);
        _list.ClientSizeChanged+=(_,_)=>{
            if (!BackdropPainter.InResizeLoop && _list.Visible) FitNameColumn();
        };
        _list.VisibleChanged+=(_,_)=>{ if (_list.Visible) FitNameColumn(); };
        ResizeEnd+=(_,_)=>{ if (_list.Visible) FitNameColumn(); };
        _list.ColumnWidthChanging+=(_,e)=>{
            if (e.ColumnIndex == 0) _fitName=false;
            _originalColumnWidths=null;
        };
        _list.DrawItem += OnListDrawItem;
        _list.MouseMove += (_, e) => SetHoveredRow(_list.GetItemAt(e.X, e.Y)?.Index ?? -1);
        _list.MouseLeave += (_, _) => SetHoveredRow(-1);
        _list.DrawColumnHeader += OnListDrawColumnHeader;
        _list.ColumnClick += (_, e) =>
        {
            if (e.Column == _sortColumn)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortColumn = e.Column;
                _sortAscending = true;
            }

            RefreshSortedRows();
        };
        _list.DoubleClick += (_, _) => ActivateSelection();

        _list.KeyDown += (_, e) =>
        {
            if(e.KeyCode==Keys.Enter)
            {
                e.SuppressKeyPress=true;
                ActivateSelection();
                return;
            }
            if (e.KeyCode == Keys.Back)
            {
                NavigateUp();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };
        _list.ItemDrag += OnItemDrag;
        _list.SelectedIndexChanged += (_, _) => { if(!_changingSelection) UpdateStatus(); };
        _list.DragEnter += OnFileDragEnter;
        _list.DragDrop += OnFileDragDrop;

        var context = new ContextMenuStrip();
        context.Items.Add(MenuItem("解压到...", Keys.None, (_, _) => ExtractToDialog()));
        context.Items.Add(MenuItem("智能解压（自动判断是否新建文件夹）", Keys.None, (_, _) => ExtractSmart()));
        context.Items.Add(MenuItem("解压到当前文件夹", Keys.None, (_, _) => ExtractHere()));
        context.Items.Add(new ToolStripSeparator());
        context.Items.Add(MenuItem("预览", Keys.None, (_, _) => PreviewSelected()));
        context.Items.Add(MenuItem("打开", Keys.None, (_, _) => ActivateSelection()));
        context.Items.Add(MenuItem("复制路径", Keys.None, (_, _) => CopySelectedPath()));
        context.Items.Add(new ToolStripSeparator());
        context.Items.Add(MenuItem("属性...", Keys.None, (_, _) => ShowArchiveInfo()));
        _list.ContextMenuStrip = context;

        split.Panel1.Controls.Add(_tree);
        split.Panel2.Controls.Add(_list);
        _emptyState=new ArchiveEmptyState(()=>{ _searchBox.Clear(); _searchBox.Focus(); },NavigateUp);
        split.Panel2.Controls.Add(_emptyState);
        _emptyState.Dock=DockStyle.Fill;

        return split;
    }

    private void BuildWelcome()
    {
        _welcome.Dock = DockStyle.Fill;
        _welcome.Visible = true;
        _welcome.ApplyTheme(_paintTheme, _paintTheme.Surface.GetBrightness() < .5);
        _welcome.SetRecent(_settings.RecentFiles);
        _welcome.AddTool("兼容解压", "用 7-Zip 引擎解压文件或镜像", "\uE896", 0x4164d5, ExtractWith7zDialog);
        _welcome.AddTool("合并分卷", "从 .001 开始拼合分卷文件", "\uE8B1", 0x088776, MergeVolumes);
        _welcome.AddTool("修复压缩包", "尝试修复损坏的 ZIP 文件", "\uE90F", 0xb96816, RepairArchive);
        _welcome.OpenRequested += () => ChooseArchive();
        _welcome.CreateRequested += () => CreateArchive();
        _welcome.RecentRequested += path =>
        {
            if (File.Exists(path))
            {
                OpenArchive(path);
            }
            else
            {
                AppNotice.Show(this, "文件已不存在：" + path, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        _welcome.RecentCleared += () =>
        {
            _settings.RecentFiles.Clear();
            SettingsStore.Save(_settings);
            RebuildRecentMenu();
        };

        _welcome.FilesDropped += paths =>
        {
            var e = new DragEventArgs(
                new DataObject(DataFormats.FileDrop, paths),
                0,
                0,
                0,
                DragDropEffects.Copy,
                DragDropEffects.Copy);
            OnFileDragDrop(this, e);
        };
    }

    private StatusStrip BuildStatusBar()
    {
        var status = new StatusStrip
        {
            AutoSize = false, Height = Math.Max(32, Font.Height + 12),
            Padding = new Padding(18, 0, 16, 0), SizingGrip = false, Font = new Font(Font.FontFamily, 9f)
        };
        _statusLabel.Text = "就绪";
        _statusLabel.Spring = true;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _infoLabel.Text = "";
        _progressHost = new ToolStripControlHost(_progress)
        {
            AutoSize=false, Size=new Size(182,16), Visible=false,
            Margin=new Padding(10,3,10,3)
        };
        status.Items.Add(_statusLabel);
        status.Items.Add(_infoLabel);
        status.Items.Add(_progressHost);

        _versionLabel.Text = "v" + AppVersion.Display;
        _versionLabel.ToolTipText = "KZip " + AppVersion.Display;
        _versionLabel.TextAlign = ContentAlignment.MiddleRight;
        _versionLabel.Margin = new Padding(8, 0, 4, 0);
        _versionLabel.Spring = false;

        status.Items.Add(_versionLabel);
        Controls.Add(status);

        return status;
    }

    private void AssembleTopLevel(
        MenuStrip menu, ToolStrip toolbar, Panel pathPanel,
        SplitContainer split, StatusStrip status)
    {
        menu.Dock = DockStyle.Top;

        var topStack = _archiveBar;
        topStack.Dock = DockStyle.Top;
        topStack.ColumnCount = 1;
        topStack.RowCount = 2;
        topStack.AutoSize = true;
        topStack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        topStack.Margin = Padding.Empty;
        topStack.Padding = Padding.Empty;
        topStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        topStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        topStack.RowStyles.Add(new RowStyle(SizeType.Absolute, PathRowHeight));
        toolbar.Dock = DockStyle.Fill;
        pathPanel.Dock = DockStyle.Fill;
        topStack.Controls.Add(toolbar, 0, 0);
        topStack.Controls.Add(pathPanel, 0, 1);

        Controls.Clear();
        Controls.AddRange([split, _welcome, status, topStack, menu]);

        _welcome.BringToFront();
        PerformLayout();
    }

    private int SavedPixels(int value) =>
        WindowMetrics.Rescale(value, _settings.WindowDpi is >= 48 and <= 768 ? _settings.WindowDpi : DeviceDpi, DeviceDpi);

    private int UiPx(int pixels) => WindowMetrics.Rescale(pixels,WindowMetrics.DesignDpi,DeviceDpi);
    private int PathRowHeight => Math.Max(UiPx(50),Font.Height+UiPx(28));

    private ImageList? _rowImages;
    private ImageList CreateRowImages() => new()
    {
        ImageSize = new Size(ShellIcons.Images.ImageSize.Width, Math.Min(256, Math.Max(UiPx(30),Font.Height+UiPx(10)))),
        ColorDepth = ColorDepth.Depth32Bit
    };

    private int[]? _originalColumnWidths;
    private int _columnDpi;
    private int _dpiRevision;

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        if (_originalColumnWidths == null)
        {
            _originalColumnWidths = _list.Columns.Cast<ColumnHeader>().Select(column => column.Width).ToArray();
            _columnDpi = e.DeviceDpiOld;
        }
        int revision = ++_dpiRevision;
        base.OnDpiChanged(e);
        if (e.Cancel || !IsHandleCreated) return;

        BeginInvoke(() =>
        {
            if (IsDisposed || Disposing || revision != _dpiRevision || DeviceDpi != e.DeviceDpiNew) return;
            SuspendLayout();
            _list.BeginUpdate();
            try
            {
                _tree.ItemHeight = Math.Max(UiPx(30),Font.Height+UiPx(8));
                _tree.Indent = UiPx(22);
                var oldImages = _list.SmallImageList;
                var images = CreateRowImages();
                FillRowImages(images);
                _list.SmallImageList = _rowImages = images;
                oldImages?.Dispose();
                var widths = _originalColumnWidths ?? [];
                for (int i = 0; i < Math.Min(widths.Length,_list.Columns.Count); i++)
                    if (i != 0 || !_fitName)
                        _list.Columns[i].Width = WindowMetrics.Rescale(widths[i],_columnDpi,DeviceDpi);
                _archiveBar.RowStyles[1].Height = _session == null ? 0 : PathRowHeight;
                if (_pathPanel.Controls[0] is TableLayoutPanel bar)
                    bar.ColumnStyles[2].Width = Math.Max(UiPx(222),Font.Height*10);
                ApplyToolbarStyle();
                RepaintToolIcons(_archiveBar.Controls.OfType<ToolStrip>().Single(),_paintSkin,_activeIconSet);
                foreach (ToolStrip strip in Controls.OfType<ToolStrip>()) strip.Font=Font;
            }
            finally
            {
                _list.EndUpdate();
                ResumeLayout(true);
            }
            FitNameColumn();
            Invalidate(true);
        });
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _split.SplitterDistance = Math.Clamp(SavedPixels(_settings.SplitterDistance), WindowMetrics.Px(128, DeviceDpi),
            Math.Max(WindowMetrics.Px(160,DeviceDpi), _split.Width - WindowMetrics.Px(256,DeviceDpi)));
        if (_settings.WindowMaximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    private static ToolStripMenuItem MenuItem(string text, Keys shortcut, EventHandler handler)
    {
        var item = new ToolStripMenuItem(text);
        if (shortcut != Keys.None)
        {
            item.ShortcutKeys = shortcut;
            if (shortcut == (Keys.Control | Keys.Oemcomma)) item.ShortcutKeyDisplayString = "Ctrl+,";
        }

        item.Click += handler;
        return item;
    }

    private const int PerButtonMinWidth = 72;

    private const string FileNodePrefix = "file:";

    private static ToolStripButton ToolButton(string text, ToolIcons.ToolIcon icon, EventHandler handler)
    {
        var button = new ToolStripButton(text)
        {
            DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
            TextImageRelation = TextImageRelation.ImageAboveText,
            Image = ToolIcons.Get(icon, SystemColors.ControlText, ToolIcons.ToolbarSize, _activeIconSet),
            ToolTipText = text,

            Tag = icon,

            AutoSize = false,
            Size = new Size(PerButtonMinWidth, 60),
            Margin = new Padding(3, 0, 3, 0),
        };
        button.Click += handler;
        return button;
    }

    private void ChooseArchive()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "打开压缩包",
            Filter = "压缩文件|*.zip;*.zipx;*.7z;*.rar;*.tar;*.gz;*.tgz;*.bz2;*.xz;*.lzma;*.zst;*.cab;*.iso;*.wim|所有文件|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            OpenArchive(dialog.FileName);
        }
    }

    private static bool Headless => Environment.GetEnvironmentVariable("KZIP_HEADLESS") == "1";

    private void OpenArchive(string path, string? password = null, bool triedSaved = false)
    {
        if (password is null && !triedSaved)
        {
            var saved = PasswordStore.Get(path);
            if (saved is not null)
            {
                OpenArchive(path, saved, triedSaved: true);
                return;
            }
        }

        if (SfxDetector.IsSelfExtracting(path))
        {
            DndLog.Write($"OpenArchive: self-extracting exe -> wizard: {path}");

            if (Headless)
            {
                return;
            }

            using var wizard = new SfxWizardForm(path);
            wizard.ShowDialog(this);

            if (wizard.InstalledTo is { } target)
            {
                _statusLabel.Text = $"已解压自解压包到 {target}";
            }

            return;
        }

        if (ArchiveSupport.Needs7za(path) ||
            ArchiveSupport.NeedsZpaq(path) ||
            ArchiveSupport.NeedsBrotli(path))
        {
            OfferExtractOnly(path);
            return;
        }

        if (ArchiveSupport.IsRecognisedOnly(path))
        {
            DndLog.Write($"OpenArchive: recognised but unsupported: {path}");
            if (Headless)
            {
                return;
            }

            AppNotice.Show(this,
                $"KZip 认得 {Path.GetExtension(path)} 这个格式，但暂时解不开它。\n\n" +
                "可以试试用原版工具（如 Bandizip、WinRAR）打开。",
                "KZip", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var session = ArchiveSession.Open(path, password);

            if (password is null && session.Items.Any(item => item.IsEncrypted))
            {
                session.Dispose();

                if (Headless)
                {
                    DndLog.Write($"Headless: encrypted entries without password: {path}");
                    return;
                }

                var (typed, rememberIt) = PromptForm.AskWithRemember(
                    this,
                    "需要密码",
                    $"“{Path.GetFileName(path)}”已加密，请输入密码：",
                    showRemember: true);
                if (typed is null)
                {
                    return;
                }

                if (rememberIt)
                {
                    PasswordStore.Set(path, typed);
                }

                OpenArchive(path, typed, triedSaved: true);
                return;
            }

            _session?.Dispose();
            _session = session;
            _currentFolder = "";
            _updatingBrowser=true;
            try { _searchBox.Clear(); }
            finally { _updatingBrowser=false; }
            _settings.LastFolder = Path.GetDirectoryName(path);
            SettingsStore.Save(_settings);
            Text = $"KZip 压缩管理器 - {Path.GetFileName(path)} [{session.ArchiveTypeName}]";
            _infoLabel.Text = $"{session.Items.Count} 项 · {(session.IsSolid ? "固实" : "普通")}";
            RebuildTree();
            RefreshList();
            UpdateEditState();
            AddRecent(path);
            _statusLabel.Text = $"已打开 {Path.GetFileName(path)}";
            UpdateWelcomeState();
        }
        catch (Exception ex)
        {
            if (!LooksLikeArchiveHeader(path))
            {
                DndLog.Write($"OpenArchive: not an archive: {path}");
                if (Headless)
                {
                    return;
                }

                if (ArchiveSupport.Worth7zaAttempt(path))
                {
                    var fallback = AppNotice.Show(this,
                        "这个文件不像是一个压缩包（文件头对不上）。\n\n是否仍然用 7-Zip 引擎试着解压到同名文件夹？",
                        "KZip", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (fallback == DialogResult.Yes)
                    {
                        _ = ExtractWith7zAsync(path, Path.Combine(
                            Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
                            Path.GetFileNameWithoutExtension(path)));
                    }

                    return;
                }

                AppNotice.Show(this,
                    $"这个文件不像是一个压缩包，可能已损坏或不是压缩格式。\n\n{ex.Message}",
                    "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (LooksLikePasswordError(ex))
            {
                if (triedSaved)
                {
                    PasswordStore.Remove(path);
                }

                if (Headless)
                {
                    DndLog.Write($"Headless: password required: {path}");
                    return;
                }

                var (entered, remember) = PromptForm.AskWithRemember(
                    this,
                    "需要密码",
                    $"“{Path.GetFileName(path)}”已加密，请输入密码：",
                    showRemember: true);
                if (entered is not null)
                {
                    if (remember)
                    {
                        PasswordStore.Set(path, entered);
                    }

                    OpenArchive(path, entered, triedSaved: true);
                    return;
                }

                return;
            }

            DndLog.Write($"OpenArchive failed: {path}: {ex}");
            if (Headless)
            {
                return;
            }

            if (ArchiveSupport.Worth7zaAttempt(path))
            {
                var answer = AppNotice.Show(this,
                    $"SharpCompress 无法打开这个格式：{ex.Message}\n\n是否用 7-Zip 引擎解压到同名文件夹？",
                    "KZip", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer == DialogResult.Yes)
                {
                    _ = ExtractWith7zAsync(path, Path.Combine(
                        Path.GetDirectoryName(path) ?? Environment.CurrentDirectory,
                        Path.GetFileNameWithoutExtension(path)));
                    return;
                }
            }

            AppNotice.Show(this, $"无法打开压缩包：{ex.Message}", "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OfferExtractOnly(string path)
    {
        DndLog.Write($"OpenArchive: extract-only format: {path}");

        if (Headless)
        {
            _statusLabel.Text = $"{Path.GetFileName(path)} 只能解压，不能浏览。";
            return;
        }

        using var dialog=new ExtractDestinationForm(path,null);
        if(dialog.ShowDialog(this)==DialogResult.OK)
            _=ExtractWith7zAsync(path,dialog.SelectedPath);
    }

    private static bool LooksLikePasswordError(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SharpCompress.Common.CryptographicException)
            {
                return true;
            }

            var message = current.Message;
            if (message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("encrypt", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void CloseArchive()
    {
        _session?.Dispose();
        _session = null;
        _currentFolder = "";
        _searchBox.Text = "";
        _tree.Nodes.Clear();
        _folderNodes.Clear();
        SetBrowserRows([],false);
        UpdateEmptyState();
        _pathBox.Text = "";
        Text = "KZip 压缩管理器";
        _infoLabel.Text = "";
        _statusLabel.Text = "就绪";
        UpdateEditState();
        UpdateWelcomeState();
    }

    private void UpdateWelcomeState()
    {
        var show = _session is null;

        _archiveBar.Visible = !show || _busy;
        _homeCommand.Visible = !show;
        _settingsCommand.Visible = show;
        _pathPanel.Visible = !show;
        _archiveBar.RowStyles[1].Height = show ? 0 : PathRowHeight;

        _split.Visible = !show;
        _welcome.Visible = show;

        _openFolderButton.Enabled = !show;
        if (show)
        {
            _welcome.SetRecent(_settings.RecentFiles);
            _welcome.BringToFront();
        }
    }

    internal (int Before, int After, int LoopEntered, int NodesAdded, int TotalAfter) RebuildTreeForTest()
    {
        var before = _tree.Nodes.Count;
        var loopEntered = 0;
        var nodesAdded = 0;

        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        if (_session is not null)
        {
            var root = new TreeNode(_session.Name) { Tag = "" };
            var nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase) { [""] = root };
            var candidates = _session.Folders
                .Where(f => f.Length > 0)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
            loopEntered = candidates.Count;

            foreach (var folder in candidates)
            {
                var parent = ArchiveSession.ParentOf(folder);
                if (!nodes.TryGetValue(parent, out var parentNode))
                {
                    parentNode = root;
                }

                var node = new TreeNode(folder[(folder.LastIndexOf('/') + 1)..]) { Tag = folder };
                parentNode.Nodes.Add(node);
                nodes[folder] = node;
                nodesAdded++;
            }

            _tree.Nodes.Add(root);
            root.Expand();
            _tree.SelectedNode = root;
        }

        _tree.EndUpdate();

        var total = 0;
        void Count(TreeNode node)
        {
            total++;
            foreach (TreeNode child in node.Nodes)
            {
                Count(child);
            }
        }

        foreach (TreeNode node in _tree.Nodes)
        {
            Count(node);
        }

        return (before, _tree.Nodes.Count, loopEntered, nodesAdded, total);
    }

    private void NavigateUp()
    {
        if (_currentFolder.Length == 0)
        {
            return;
        }

        SelectTreeNode(ArchiveSession.ParentOf(_currentFolder));
    }

    internal string CurrentFolderForTest => _currentFolder;

    internal WelcomePanel WelcomeForTest => _welcome;

    internal Panel PathPanelForTest => _pathPanel;

    internal bool HasArchiveForTest => _session is not null;

    internal void OpenArchiveForTest(string path) => OpenArchive(path);

    internal void CloseArchiveForTest() => CloseArchive();

    internal void ActivateSelectionForTest() => ActivateSelection();

    internal ToolStripButton OpenFolderButtonForTest => _openFolderButton;

    internal void OpenContainingFolderForTest() => OpenContainingFolder();

    internal string StatusTextForTest => _statusLabel.Text ?? "";

    internal ToolStripMenuItem ExtractMenuForTest => _extractMenu;

    internal Task CreateArchiveForTest(CreateArchiveForm form) => CreateFromFormAsync(form);

    internal Task ExtractForTest(List<ArchiveItem> items, string destination) =>
        ExtractAsync(items, destination);

    internal List<ArchiveItem> VisibleItemsForTest()
    {
        return _visibleRows.OfType<ArchiveItem>().ToList();
    }

    private void ActivateSelection()
    {
        if (_session is null || _list.SelectedIndices.Count == 0)
        {
            return;
        }

        var row = _list.Items[_list.SelectedIndices[0]];
        if (ReferenceEquals(row.Tag, ParentRowTag))
        {
            NavigateUp();
            return;
        }

        if (row.Tag is string folder)
        {
            SelectTreeNode(folder);
            return;
        }

        if (row.Tag is ArchiveItem item && !item.IsDirectory)
        {
            if (IsImageFile(item.Name) || IsTextFile(item.Name))
            {
                Preview(item);
                return;
            }

            try
            {
                var temp = _session.ExtractSingleToTemp(item);

                MarkOfTheWeb.Apply(temp);

                if (IsExecutable(item.Name) && !ConfirmRunFromArchive(item.Name))
                {
                    _statusLabel.Text = $"已解压到临时目录（未执行）：{temp}";
                    return;
                }

                Process.Start(new ProcessStartInfo(temp) { UseShellExecute = true });
                _statusLabel.Text = $"已解压到临时目录：{temp}";
            }
            catch (Exception ex)
            {
                AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private static bool IsExecutable(string name)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();

        return ext is
            ".exe" or ".com" or ".scr" or ".pif" or
            ".bat" or ".cmd" or ".ps1" or ".psm1" or ".vbs" or ".vbe" or
            ".js" or ".jse" or ".wsf" or ".wsh" or ".hta" or ".msi" or
            ".cpl" or ".msc" or ".reg" or ".jar" or ".lnk" or ".url" or ".application";
    }

    private bool ConfirmRunFromArchive(string name)
    {
        var answer = AppNotice.Show(
            this,
            $"「{name}」是可执行文件，从压缩包中直接运行它可能有风险。" +
            $"{Environment.NewLine}{Environment.NewLine}" +
            $"如果它来自不可信的来源，请点「否」，先解压出来再用杀毒软件检查。" +
            $"{Environment.NewLine}{Environment.NewLine}确定要现在运行吗？",
            "KZip — 确认运行",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        return answer == DialogResult.Yes;
    }

    private static bool IsImageFile(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return extension is ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tif" or ".tiff"
            or ".ico" or ".webp";
    }

    private static bool IsTextFile(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return extension is ".txt" or ".log" or ".csv" or ".tsv" or ".json" or ".xml" or ".md"
            or ".ini" or ".cfg" or ".conf" or ".yaml" or ".yml" or ".html" or ".htm" or ".css"
            or ".js" or ".ts" or ".cs" or ".c" or ".h" or ".cpp" or ".py" or ".java" or ".sql"
            or ".bat" or ".cmd" or ".ps1" or ".sh";
    }

    private void PreviewSelected()
    {
        if (_session is null || _list.SelectedIndices.Count != 1)
        {
            return;
        }

        if (_list.Items[_list.SelectedIndices[0]].Tag is ArchiveItem item && !item.IsDirectory)
        {
            Preview(item);
        }
    }

    private void Preview(ArchiveItem item)
    {
        if (_session is null)
        {
            return;
        }

        using Form form = IsImageFile(item.Name)
            ? new PreviewForm(_session, item)
            : new TextPreviewForm(_session, item);
        form.ShowDialog(this);
    }

    private void ShowArchiveInfo()
    {
        if (_session is null)
        {
            return;
        }

        using var form = new ArchiveInfoForm(_session);
        form.ShowDialog(this);
    }

    private void EditComment()
    {
        if (_session is null)
        {
            return;
        }

        if (!Path.GetExtension(_session.Path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            AppNotice.Show(this, "目前只支持编辑 ZIP 的注释。", "KZip");
            return;
        }

        var path = _session.Path;
        var reopenFolder = _currentFolder;

        _session.Dispose();
        _session = null;

        var changed = false;
        try
        {
            using var form = new CommentForm(path);
            changed = form.ShowDialog(this) == DialogResult.OK;
        }
        finally
        {
            try
            {
                OpenArchive(path);
                if (reopenFolder.Length > 0)
                {
                    SelectTreeNode(reopenFolder);
                }
            }
            catch (Exception ex)
            {
                CloseArchive();
                AppNotice.Show(this, "重新打开压缩包失败：" + ex.Message, "KZip",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        if (changed)
        {
            _statusLabel.Text = "注释已保存。";
        }
    }

    private void CopySelectedPath()
    {
        var items=SelectedItems();
        if(items.Count==0) return;
        Clipboard.SetText(string.Join(Environment.NewLine,items.Select(i=>i.Key)));
        _statusLabel.Text="路径已复制";
    }

    private void SelectListItemByKey(string key)
    {
        try
        {
            _list.SelectedIndices.Clear();

            for (var i = 0; i < _list.Items.Count; i++)
            {
                if (_visibleRows[i] is ArchiveItem item &&
                    item.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    _list.Items[i].Selected = true;
                    _list.Items[i].Focused = true;
                    _list.EnsureVisible(i);
                    return;
                }
            }
        }
        catch
        {
        }
    }

    private List<ArchiveItem> TreeTargetItems()
    {
        if (_session is null)
        {
            return [];
        }

        var tag = (_tree.SelectedNode?.Tag as string) ?? _currentFolder ?? string.Empty;

        List<ArchiveItem> items;

        if (tag.StartsWith(FileNodePrefix, StringComparison.Ordinal))
        {
            var key = tag[FileNodePrefix.Length..];
            var one = _session.Items.FirstOrDefault(i =>
                !i.IsDirectory && i.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

            items = one is null ? [] : [one];
        }
        else
        {
            items = _session.ContentsUnder(tag).ToList();
        }

        if (items.Count == 0)
        {
            _statusLabel.Text = string.IsNullOrEmpty(tag)
                ? "这个压缩包里没有可解压的文件。"
                : $"「{tag}」里没有文件。";
        }

        return items;
    }

    private void ExtractTreeSelection(bool toDialog = false, bool smart = false)
    {
        if (_session is null || _busy)
        {
            return;
        }

        var items = TreeTargetItems();

        if (items.Count == 0)
        {
            return;
        }

        var parent = Path.GetDirectoryName(_session.Path) ?? Environment.CurrentDirectory;
        var archiveName = Path.GetFileNameWithoutExtension(_session.Path);

        if (toDialog)
        {
            using var dialog = new ExtractDestinationForm(_session.Path,items,_session);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _ = ExtractAsync(items, dialog.SelectedPath);
            }

            return;
        }

        if (smart)
        {
            var folder = _currentFolder ?? string.Empty;
            var leaf = folder.Length == 0 ? archiveName : folder.Replace('/', '\\').TrimEnd('\\');
            leaf = Path.GetFileName(leaf);

            if (string.IsNullOrWhiteSpace(leaf))
            {
                leaf = archiveName;
            }

            var dest = Path.Combine(parent, leaf);
            _statusLabel.Text = $"智能解压到 {dest}";
            _ = ExtractAsync(items, dest);

            return;
        }

        _ = ExtractAsync(items, parent);
    }

    private void DeleteTreeSelection()
    {
        if (_session is null || !CanEditArchive || _busy)
        {
            return;
        }

        var tag = (_tree.SelectedNode?.Tag as string) ?? _currentFolder ?? string.Empty;

        var isFileNode = tag.StartsWith(FileNodePrefix, StringComparison.Ordinal);

        var display = isFileNode
            ? tag[FileNodePrefix.Length..]
            : string.IsNullOrEmpty(tag) ? "整个压缩包的内容" : tag;

        var confirm = AppNotice.Show(
            this,
            $"要从压缩包里删除「{display}」吗？{Environment.NewLine}{Environment.NewLine}" +
            "这会直接改写压缩包文件，操作不可撤销。",
            "KZip — 删除压缩包内容",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var items = TreeTargetItems();

        if (items.Count == 0)
        {
            return;
        }

        _ = EditDeleteAsync(items);
    }
    private void ExtractToDialog()
    {
        if (_session is null)
        {
            return;
        }

        var items = SelectionOrCurrentFolder();
        if(items.Count==0) return;
        using var dialog = new ExtractDestinationForm(_session.Path,items,_session);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _ = ExtractAsync(items,dialog.SelectedPath);
        }
    }

    private void ExtractHere()
    {
        if (_session is null)
        {
            return;
        }

        var dest = Path.GetDirectoryName(_session.Path) ?? Environment.CurrentDirectory;
        _ = ExtractAsync(SelectionOrCurrentFolder(), dest);
    }

    private void ExtractToSubfolder()
    {
        if (_session is null)
        {
            return;
        }

        var parent = Path.GetDirectoryName(_session.Path) ?? Environment.CurrentDirectory;
        var name = Path.GetFileNameWithoutExtension(_session.Path);
        _ = ExtractAsync(SelectionOrCurrentFolder(), Path.Combine(parent, name));
    }

    private void ExtractSmart()
    {
        if (_session is null)
        {
            return;
        }

        SmartExtract.Plan plan;
        try
        {
            plan = SmartExtract.BuildPlan(_session.Path);
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _statusLabel.Text = $"智能解压：{plan.Note}";
        _ = ExtractAsync(SelectionOrCurrentFolder(), plan.Destination);
    }

    private async Task ExtractAsync(List<ArchiveItem> items, string destination)
    {
        if (_session is null || items.Count == 0 || _busy)
        {
            if(!_busy && _session!=null) _statusLabel.Text="没有可解压的条目";
            return;
        }

        if(!ChooseOverwrite(destination,out var overwrite)) return;

        if (_settings.ScanBeforeExtract && AmsiScanner.IsAvailable &&
            !await ScanForMalwareAsync(_session, items))
        {
            return;
        }

        using var progressForm = new ExtractProgressForm();
        progressForm.Show(this);
        SetBusy(true, "解压中...");
        var session = _session;
        var operation=_cts=CancellationTokenSource.CreateLinkedTokenSource(progressForm.Cts.Token);
        string? outcome=null;
        var progress = new Progress<ExtractProgress>(p =>
        {
            if (_cts!=operation || progressForm.IsDisposed || outcome!=null) return;
            _progress.Value=p.TotalBytes<=0 ? 0 : (int)Math.Clamp(1000d*p.DoneBytes/p.TotalBytes,0,1000);
            var index=Math.Min(p.FilesDone+1,p.FilesTotal);
            _statusLabel.Text = $"解压中 {index}/{p.FilesTotal}  {p.Current}";
            progressForm.UpdateProgress(p);
        });

        try
        {
            var result = await Task.Run(() => session.Extract(
                items, destination, overwrite, progress, progressForm.Pause, operation.Token));
            var message = result.Extracted==0 && result.Errors.Count==0 && result.Skipped==0 && items.All(i=>i.IsDirectory)
                ? "空目录已解压" : $"已解压 {result.Extracted} 个文件";
            if (result.Skipped > 0)
            {
                message += $"，跳过 {result.Skipped} 个";
            }

            if (result.Errors.Count > 0)
            {
                message += $"，{result.Errors.Count} 个错误";
            }

            outcome = message;
            if (_settings.OpenFolderAfterExtract && result.Errors.Count == 0)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
                }
                catch
                {
                }
            }

            if (result.Errors.Count > 0)
            {
                progressForm.Finish();
                AppNotice.Show(this, message + "\n\n" + string.Join("\n", result.Errors.Take(20)), "解压未完成",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            outcome = "已取消解压，已完成的文件保留在目标目录中";
        }
        catch (Exception ex)
        {
            outcome="解压失败";
            progressForm.Finish();
            AppNotice.Show(this, ex.Message, "解压失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!progressForm.IsDisposed) progressForm.Finish();
            SetBusy(false);
            if (outcome!=null) _statusLabel.Text=outcome;
        }
    }

    private async void TestArchive()
    {
        if (_session is null || _busy)
        {
            return;
        }

        SetBusy(true, "测试中...");
        _cts = new CancellationTokenSource();
        var session = _session;
        string? outcome=null;

        try
        {
            var result = await Task.Run(() => session.TestArchive(_cts.Token));
            var message = $"测试完成：{result.Tested} 个文件通过";
            if (result.Errors.Count > 0)
            {
                message += $"，{result.Errors.Count} 个错误";
                AppNotice.Show(this, message + "\n\n" + string.Join("\n", result.Errors.Take(20)), "KZip",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                Notify.Completion(this, message);
            }

            outcome = message;
        }
        catch (OperationCanceledException)
        {
            outcome = "已取消测试";
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            if (outcome!=null) _statusLabel.Text=outcome;
        }
    }

    private async void CreateArchive()
    {
        if (_busy)
        {
            return;
        }

        using var form = new CreateArchiveForm(_settings.CompressionLevel, null,
            Enum.TryParse<OutFormat>(_settings.DefaultFormat, out var defaultFormat) ? defaultFormat : OutFormat.Zip);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _settings.CompressionLevel = form.Level;
        SettingsStore.Save(_settings);

        await CreateFromFormAsync(form);
    }

    public void BeginNewArchive(IReadOnlyList<string> sources)
    {
        if (sources.Count == 0)
        {
            CreateArchive();
            return;
        }

        using var form = new CreateArchiveForm(_settings.CompressionLevel, sources.ToArray(),
            Enum.TryParse<OutFormat>(_settings.DefaultFormat, out var defaultFormat) ? defaultFormat : OutFormat.Zip);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _settings.CompressionLevel = form.Level;
        SettingsStore.Save(_settings);
        _ = CreateFromFormAsync(form);
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _busy = busy;
        _archiveBar.Visible = _session is not null || busy;
        foreach (ToolStripButton b in _archiveBar.Controls.OfType<ToolStrip>().Single().Items.OfType<ToolStripButton>())
            b.Enabled = b == _cancelButton || (!busy && (b != _openFolderButton || _session is not null));
        _welcome.Enabled = !busy;
        _homeCommand.Enabled = !busy;
        if (MainMenuStrip is { } menu) menu.Enabled = !busy;
        _progressHost.Visible = busy;
        _cancelButton.Visible = busy;
        if (busy)
        {
            _progress.Value = 0;
            _statusLabel.Text = status ?? "处理中...";
        }
        else
        {
            _cts?.Dispose();
            _cts = null;
            UpdateStatus();
        }

        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        UseWaitCursor = busy;
        UpdateEditState();
    }

    private void UpdateStatus()
    {
        if (_busy)
        {
            return;
        }

        if (_session is null)
        {
            return;
        }

        var selected = SelectedItems();
        if (selected.Count > 0)
        {
            var (count,total)=_session.Summarize(selected);
            _statusLabel.Text=selected.Any(i=>i.IsDirectory)
                ? $"已选择 {selected.Count} 项，包含 {count:N0} 个文件，共 {ArchiveItem.FormatSize(total)}"
                : $"已选择 {selected.Count} 项，共 {ArchiveItem.FormatSize(total)}";
        }
        else if(!string.IsNullOrWhiteSpace(_searchBox.Text))
        {
            _statusLabel.Text=$"找到 {Math.Max(0,VisibleContentCount)} 项";
        }
        else
        {
            _statusLabel.Text = $"{_session.FoldersIn(_currentFolder).Count} 个文件夹    {_session.FilesIn(_currentFolder).Count} 个文件";
        }
    }

    private void OnItemDrag(object? sender, ItemDragEventArgs e)
    {
        if (_session is null || _busy)
        {
            return;
        }

        var selected = SelectedItems();
        DndLog.Write($"ItemDrag: selected={selected.Count} dirs={selected.Count(i => i.IsDirectory)}");
        if (selected.Count == 0)
        {
            return;
        }

        var files = selected.Where(i => !i.IsDirectory).ToList();
        var hasDirectory = selected.Any(i => i.IsDirectory);

        if (_settings.FastDragDrop && !hasDirectory)
        {
            var payload = DragPayloadBuilder.Build(_session, selected,
                includeDirectories: Environment.GetEnvironmentVariable("KZIP_DND_FOLDER_DIRS") == "1");
            if (payload.Count == 0)
            {
                return;
            }

            DndLog.Write($"ItemDrag FAST: {payload.Count} payload item(s) ({files.Count} files, dirs={hasDirectory}), session={_session.Path}");
            var data = new FastDragDataObject(_session, payload);
            _pendingDrags.Add(data);
            var effect = NativeDrag.DoDragDrop(data, NativeDrag.DropEffectCopy);
            DndLog.Write($"ItemDrag FAST finished effect={effect}");

            _ = Task.Delay(TimeSpan.FromMinutes(10)).ContinueWith(_ =>
            {
                try
                {
                    data.Dispose();
                }
                catch
                {
                }
            });

            if (effect == 0)
            {
                _statusLabel.Text = "目标没有接受拖放。可在 设置→解压 关闭快速拖放后重试（兼容模式）。";
            }
            else
            {
                _statusLabel.Text = "拖放结束（快速模式）";
            }
        }
        else
        {
            DragViaTemp(selected, hasDirectory);
        }
    }

    private void DragViaTemp(List<ArchiveItem> selected, bool hasDirectory)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        DragDropToTarget.Run(this, session, selected, hasDirectory,
            text => _statusLabel.Text = text,
            DndLog.Write,
            out _);
    }

    private void OnFileDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            e.Effect = DragDropEffects.Copy;
        }
    }

    private void OnFileDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
        {
            return;
        }

        if (paths.Length == 1 && File.Exists(paths[0]) && IsArchiveLike(paths[0]))
        {
            OpenArchive(paths[0]);
            return;
        }

        if (_session is not null && CanEditArchive && paths.Any(p => !IsArchiveLike(p)))
        {
            var answer = AppNotice.Choose(this,"要把拖入的文件添加到当前 ZIP，还是另建压缩包？","添加到当前 ZIP","新建压缩包");

            if (answer == DialogResult.Cancel)
            {
                return;
            }

            if (answer == DialogResult.Yes)
            {
                _ = EditAddAsync(paths);
                return;
            }
        }

        using var form = new CreateArchiveForm(_settings.CompressionLevel, paths,
            Enum.TryParse<OutFormat>(_settings.DefaultFormat, out var defaultFormat) ? defaultFormat : OutFormat.Zip);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            _settings.CompressionLevel = form.Level;
            SettingsStore.Save(_settings);
            _ = CreateFromFormAsync(form);
        }
    }

    private async Task CreateFromFormAsync(CreateArchiveForm form)
    {
        var jobs = BuildJobs(form);

        var options = new
        {
            form.Format, form.Level, form.Password, form.EncryptNames, form.ZipAes, form.VolumeSizeBytes,
            form.Sfx, form.TestAfterCreate, form.DeleteSourcesAfterCreate, form.Sources, _settings.UseVolumeShadow
        };

        SetBusy(true, "压缩中...");
        _cts = new CancellationTokenSource();

        using var dialog = new CompressProgressForm();
        var progress = new Progress<CreateProgress>(dialog.UpdateProgress);
        IProgress<string> jobName = new Progress<string>(dialog.ResetForNextJob);

        var created = new List<string>();
        string? inFlight = null;
        var staged = options.Format!=OutFormat.Rar;
        var verify=options.TestAfterCreate || (staged && options.DeleteSourcesAfterCreate);
        var numbered = ArchiveService.UsesNumberedVolumes(options.Format,options.VolumeSizeBytes);

        var skippedLock = new object();
        var skipped = new List<string>();

        try
        {
            var work = Task.Run(() =>
            {
                ArchiveService.ValidateTargets(jobs.Select(job=>job.Output),options.Sources,options.DeleteSourcesAfterCreate);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token,dialog.Cts.Token);
                var snapshot=options.DeleteSourcesAfterCreate ? SourceSnapshot.Capture(options.Sources,linked.Token) : null;
                if (numbered)
                    foreach (var job in jobs) SevenZipOutput.RejectExistingParts(job.Output);
                for (var i = 0; i < jobs.Count; i++)
                {
                    var (output, sources) = jobs[i];
                    inFlight = staged || File.Exists(output) ? null : output;

                    if (i > 0)
                    {
                        jobName.Report(Path.GetFileName(output));
                    }

                    ArchiveService.Create(
                        output, options.Format, sources, options.Level,
                        progress, linked.Token, options.Password, options.EncryptNames,
                        options.ZipAes, options.VolumeSizeBytes, options.Sfx, dialog.Pause,
                        files =>
                        {
                            lock (skippedLock)
                            {
                                skipped.AddRange(files);
                            }
                        },
                        options.UseVolumeShadow,verifyBeforeCommit:staged && verify);

                    created.Add(numbered ? output+".001" : output);
                    inFlight = null;

                    if ((options.TestAfterCreate || options.DeleteSourcesAfterCreate) && !staged)
                    {
                        TestOrThrow(output, options.Password);
                    }
                    snapshot?.RecordOutput(created[^1],numbered);
                }
                if (snapshot!=null && skipped.Count==0) snapshot.Confirm(linked.Token);
                linked.Token.ThrowIfCancellationRequested();
            });

            _ = work.ContinueWith(_ => dialog.Finish(), TaskScheduler.Default);

            UseWaitCursor = false;
            Cursor = Cursors.Default;
            dialog.ShowDialog(this);

            await work;

            var skippedCount = WarnIfFilesSkipped(skippedLock, skipped);

            if (options.DeleteSourcesAfterCreate && created.Count == jobs.Count && skippedCount == 0)
            {
                dialog.Cts.Token.ThrowIfCancellationRequested();
                _cts.Token.ThrowIfCancellationRequested();
                if (!created.All(File.Exists))
                    throw new IOException("保存后找不到完整输出，已保留原始文件。");
                DeleteSourceFiles(options.Sources);
            }
            else if (options.DeleteSourcesAfterCreate && skippedCount > 0)
            {
                _statusLabel.Text = "有文件被跳过，未删除原始文件";
            }

            if (numbered && created.Count>0)
            {
                _statusLabel.Text=$"已创建 {created.Count} 组分卷，首卷为 {Path.GetFileName(created[0])}";
                if (Notify.AskCompletion(this,$"分卷已保存，解压时请将所有分卷放在同一目录。\n\n首卷  {created[0]}\n\n是否打开所在文件夹？"))
                    RevealInExplorer(created[0]);
            }
            else if (created.Count == 1)
            {
                OpenArchive(created[0]);

                if (skippedCount == 0)
                {
                    _statusLabel.Text = string.Empty;
                }
            }
            else if (created.Count > 1)
            {
                OpenArchive(created[0]);
                _statusLabel.Text = $"已创建 {created.Count} 个压缩文件";

                var names = string.Join(Environment.NewLine, created.Select(Path.GetFileName));

                if (Notify.AskCompletion(
                        this,
                        $"已创建 {created.Count} 个压缩文件（每个源一个）：{Environment.NewLine}{Environment.NewLine}" +
                        $"{names}{Environment.NewLine}{Environment.NewLine}是否打开所在文件夹？"))
                {
                    RevealInExplorer(created[0]);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "已取消压缩";

            if (inFlight is not null)
            {
                TryDeletePartialOutput(inFlight);
            }
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private int WarnIfFilesSkipped(object gate, List<string> skipped)
    {
        List<string> missed;
        lock (gate)
        {
            missed = [.. skipped];
        }

        if (missed.Count == 0)
        {
            return 0;
        }

        const int MaxShown = 10;
        var shown = string.Join(Environment.NewLine,
            missed.Take(MaxShown).Select(p => "  • " + Path.GetFileName(p)));
        var more = missed.Count > MaxShown ? $"{Environment.NewLine}  …另有 {missed.Count - MaxShown} 个" : string.Empty;

        AppNotice.Show(
            this,
            $"有 {missed.Count} 个文件正被其他程序独占，无法读取，已跳过：{Environment.NewLine}{Environment.NewLine}" +
            $"{shown}{more}{Environment.NewLine}{Environment.NewLine}" +
            "压缩包已正常生成，但不包含上面这些文件。" + Environment.NewLine +
            "关掉占用它们的程序后重新压缩即可。",
            "KZip",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

        _statusLabel.Text = $"已跳过 {missed.Count} 个被占用的文件";
        return missed.Count;
    }

    private static void RevealInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "explorer.exe"),
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    internal static (string Arguments, string? Path)? PlanRevealTarget(string? archivePath, Func<string, bool>? fileExists = null, Func<string, bool>? directoryExists = null)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
        {
            return null;
        }

        fileExists ??= File.Exists;
        directoryExists ??= Directory.Exists;

        if (fileExists(archivePath))
        {
            return ($"/select,\"{archivePath}\"", archivePath);
        }

        var folder = Path.GetDirectoryName(archivePath);
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        return directoryExists(folder) ? ($"\"{folder}\"", folder) : null;
    }

    private void OpenContainingFolder()
    {
        var plan = PlanRevealTarget(_session?.Path);
        if (plan is null)
        {
            _statusLabel.Text = "没有可打开的目录：压缩文件已被移动或删除。";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "explorer.exe"),
                Arguments = plan.Value.Arguments,
                UseShellExecute = true,
            });
            _statusLabel.Text = $"已在资源管理器中定位：{plan.Value.Path}";
        }
        catch (Exception ex)
        {
            _statusLabel.Text = "打开所在目录失败：" + ex.Message;
        }
    }

    internal static List<(string Output, List<string> Sources)> BuildJobs(CreateArchiveForm form)
    {
        if (!form.ArchiveEachSource)
        {
            return [(form.OutputPath, form.Sources.ToList())];
        }

        var inputs = form.Sources;
        var outs = CreateArchiveForm.PlanIndependentOutputs(inputs, form.OutputPath);
        var list = new List<(string, List<string>)>(outs.Count);
        for (var i = 0; i < outs.Count; i++)
        {
            list.Add((outs[i], [inputs[i]]));
        }

        return list;
    }

    private static void TestOrThrow(string output, string password)
    {
        var ok = false;
        try
        {
            ok = ArchiveSession.TestQuick(output, password.Length > 0 ? password : null);
        }
        catch
        {
            ok = false;
        }

        if (!ok)
        {
            throw new InvalidOperationException(
                $"{Path.GetFileName(output)} 未能完成校验。已保留输出，请先检查再使用。");
        }
    }

    private void DeleteSourceFiles(IReadOnlyList<string> sources)
    {
        var (moved, errors) = RecycleBin.DeleteMany(sources);

        if (errors.Count > 0)
        {
            AppNotice.Show(
                this,
                $"以下 {errors.Count} 项未能移到回收站：" + Environment.NewLine +
                string.Join(Environment.NewLine, errors.Take(10)),
                "KZip",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        if (moved.Count > 0)
        {
            _statusLabel.Text = $"已把 {moved.Count} 项移到回收站";
        }
    }

    private static void TryDeletePartialOutput(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static bool IsArchiveLike(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".zip" or ".zipx" or ".7z" or ".rar" or ".tar" or ".gz" or ".tgz" or ".bz2" or ".xz"
            or ".lzma" or ".zst" or ".cab" or ".iso" or ".wim" or ".jar" or ".apk";
    }

    private static bool LooksLikeArchiveHeader(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (stream.Length == 0)
            {
                return false;
            }

            Span<byte> head = stackalloc byte[8];
            var read = stream.Read(head);
            if (read >= 4 && head[0] == 'P' && head[1] == 'K' &&
                (head[2] is 3 or 5 or 7) && (head[3] is 4 or 6 or 8))
            {
                return true;
            }

            if (read >= 4 && head[0] == '7' && head[1] == 'z' && head[2] == 0xBC && head[3] == 0xAF)
            {
                return true;
            }

            if (read >= 7 && head[0] == 'R' && head[1] == 'a' && head[2] == 'r' && head[3] == '!' &&
                head[4] == 0x1A && head[5] == 0x07)
            {
                return true;
            }

            if (read >= 2 && head[0] == 0x1F && head[1] == 0x8B)
            {
                return true;
            }

            if (read >= 3 && head[0] == 'B' && head[1] == 'Z' && head[2] == 'h')
            {
                return true;
            }

            if (read >= 6 && head[0] == 0xFD && head[1] == '7' && head[2] == 'z' && head[3] == 'X' &&
                head[4] == 'Z' && head[5] == 0)
            {
                return true;
            }

            if (read >= 4 && head[0] == 0x28 && head[1] == 0xB5 && head[2] == 0x2F && head[3] == 0xFD)
            {
                return true;
            }

            if (stream.Length >= 265)
            {
                stream.Seek(257, SeekOrigin.Begin);
                Span<byte> tar = stackalloc byte[5];
                if (stream.Read(tar) == 5 && tar[0] == 'u' && tar[1] == 's' && tar[2] == 't' &&
                    tar[3] == 'a' && tar[4] == 'r')
                {
                    return true;
                }
            }

            return false;
        }
        catch
        {
            return true;
        }
    }

    private void RepairArchive()
    {
        using var form = new RepairForm();
        form.ShowDialog(this);
    }

    private void OpenSettings()
    {
        using var form = new SettingsForm(_settings);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            SettingsStore.Save(_settings);
            ApplySettings();
            _statusLabel.Text = "设置已保存。";
        }
    }

    private async Task<bool> ScanForMalwareAsync(ArchiveSession session, List<ArchiveItem> items)
    {
        var files = new List<ArchiveItem>();
        foreach (var item in items)
        {
            if (item.IsDirectory)
            {
                files.AddRange(session.AllFilesUnder(item.Key));
            }
            else
            {
                files.Add(item);
            }
        }

        if (files.Count == 0)
        {
            return true;
        }

        SetBusy(true, "AMSI 扫描中...");
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var progress = new Progress<string>(message => _statusLabel.Text = message);
        IProgress<string> scanProgress = progress;
        var detected = new List<string>();
        string? scanError = null;

        try
        {
            await Task.Run(() =>
            {
                var index = 0;
                foreach (var file in files)
                {
                    token.ThrowIfCancellationRequested();
                    scanProgress.Report($"AMSI 扫描 {++index}/{files.Count}：{file.Name}");

                    if (file.Size == 0 || file.Entry is null)
                    {
                        continue;
                    }

                    using var stream = file.Entry.OpenEntryStream();
                    var length = (int)Math.Min(32L * 1024 * 1024, file.Size);
                    var buffer = new byte[length];
                    var read = 0;
                    while (read < length)
                    {
                        var count = stream.Read(buffer, read, length - read);
                        if (count <= 0)
                        {
                            break;
                        }

                        read += count;
                    }

                    var outcome = AmsiScanner.ScanBytes(read == length ? buffer : buffer[..read], file.Name);
                    if (!outcome.Available)
                    {
                        scanError = outcome.Error;
                        return;
                    }

                    if (outcome.Detected)
                    {
                        detected.Add(file.Name);
                    }
                }
            }, token);
        }
        catch (OperationCanceledException)
        {
            SetBusy(false);
            return false;
        }
        catch (Exception ex)
        {
            scanError = ex.Message;
        }
        finally
        {
            SetBusy(false);
        }

        if (!string.IsNullOrEmpty(scanError))
        {
            AppNotice.Show(this, $"AMSI 扫描不可用：{scanError}\n\n将继续解压。" +
                                  "\n\n说明：AMSI 是 Windows 的通用杀毒接口，KZip 已对接；" +
                                  "不可用意味着本机杀毒软件没有注册 AMSI 提供程序。" +
                                  "\n· 若停用了 Windows Defender，把它启动即可；" +
                                  "\n· 若用第三方杀软（如火绒），需确认其 AMSI 组件已注册。",
                "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        if (detected.Count > 0)
        {
            AppNotice.Show(this,
                "检测到可疑文件，已停止解压：\n\n" + string.Join("\n", detected.Take(20)),
                "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        _statusLabel.Text = $"AMSI 扫描通过：{files.Count} 个文件";
        return true;
    }

    private void OpenPasswordManager()
    {
        using var form = new PasswordManagerForm();
        form.ShowDialog(this);
    }

    private bool ChooseOverwrite(string destination,out bool overwrite)
    {
        overwrite = true;
        bool ask;
        try
        {
            ask=_settings.ConfirmOverwrite && Directory.Exists(destination) &&
                Directory.EnumerateFileSystemEntries(destination).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppNotice.Show(this,ex.Message,"无法访问目标文件夹",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
        if (ask)
        {
            var answer = AppNotice.Choose(this,"目标文件夹中已有文件。遇到同名文件时，如何处理？","覆盖","跳过");

            if (answer == DialogResult.Cancel)
            {
                return false;
            }

            overwrite = answer == DialogResult.Yes;
        }

        return true;
    }

    private void ExtractWith7zDialog()
    {
        using var open = new OpenFileDialog { Title = "选择压缩包/镜像", Filter = "所有文件|*.*" };
        if (open.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        using var folder = new ExtractDestinationForm(open.FileName,null);
        if (folder.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _ = ExtractWith7zAsync(open.FileName, folder.SelectedPath);
    }

    private async Task ExtractWith7zAsync(string archivePath, string destination)
    {
        await Task.Yield();

        if(_busy || IsDisposed || !ChooseOverwrite(destination,out var overwrite)) return;
        using var form=new ExtractProgressForm();
        form.PrepareExternal();
        form.Show(this);
        SetBusy(true,"正在检查压缩包…");
        var operation=_cts=CancellationTokenSource.CreateLinkedTokenSource(form.Cts.Token);
        string outcome="解压失败";
        try
        {
            var result=await ExternalExtractRunner.RunAsync(form,archivePath,destination,null,operation.Token,overwrite,p=>
            {
                if(_cts!=operation) return;
                _progress.Value=p.Total==0 ? 0 : (int)Math.Clamp(1000d*p.Done/p.Total,0,1000);
                _statusLabel.Text=p.Phase==ExternalPhase.Publishing ? $"正在保存文件 {p.Done}/{p.Total}" :
                    p.Phase==ExternalPhase.Checking ? "正在检查压缩包…" : $"正在解压 {Path.GetFileName(archivePath)}";
            });
            outcome=$"已解压 {result.Extracted} 个文件";
            if(result.Skipped>0) outcome+=$"，跳过 {result.Skipped} 个";
            outcome+=$" · {destination}";
            if(_settings.OpenFolderAfterExtract)
            {
                try { Process.Start(new ProcessStartInfo(destination) { UseShellExecute=true }); }
                catch { outcome+="，未能打开目标文件夹"; }
            }
        }
        catch(OperationCanceledException)
        {
            outcome="已取消解压，已完成的文件保留在目标目录中";
        }
        catch(Exception ex)
        {
            form.Finish();
            AppNotice.Show(this,ex.Message,"解压失败",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
        finally
        {
            if(!form.IsDisposed) form.Finish();
            SetBusy(false);
            _statusLabel.Text=outcome;
        }
    }

    private async void MergeVolumes()
    {
        if (_busy) return;
        using var dialog = new MergeVolumesForm();
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string first = dialog.First, outputPath = dialog.Output;
        SetBusy(true, "合并分卷中...");
        _cts = new CancellationTokenSource();
        var progress = new Progress<string>(message => _statusLabel.Text = message);

        try
        {
            var output = await Task.Run(() =>
                SplitMergeService.Merge(first, outputPath, progress, _cts.Token));
            SetBusy(false);
            _statusLabel.Text = $"合并完成：{output}";
            if (Notify.AskCompletion(this, $"合并完成：\n{output}\n\n现在打开？"))
            {
                OpenArchive(output);
            }
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "已取消。";
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ApplySettings()
    {
        _list.GridLines = _settings.GridLines;
        _list.FullRowSelect = _settings.FullRowSelect;
        ApplyColumns();
        ApplyTheme();
    }

    internal void SetThemeForTest(string name)
    {
        _settings.Theme = name;
        ApplyTheme();
    }

    internal List<(string Label, int Argb)> ContentColorsForTest()
    {
        var skin = _paintSkin;
        return new List<(string, int)>
        {
            ("tree", _tree.BackColor.ToArgb()),
            ("list", _list.BackColor.ToArgb()),
            ("split-panel1", _split.Panel1.BackColor.ToArgb()),
            ("split-panel2", _split.Panel2.BackColor.ToArgb()),
            ("path-panel", _pathPanel.BackColor.ToArgb()),
        };
    }

    internal List<(string Label, int Argb)> ExpectedContentColorsForTest()
    {
        var skin = _paintSkin;
        return new List<(string, int)>
        {
            ("tree", skin.Surface.ToArgb()),
            ("list", skin.Surface.ToArgb()),
            ("split-panel1", skin.Back.ToArgb()),
            ("split-panel2", skin.Back.ToArgb()),
            ("path-panel", skin.Back.ToArgb()),
        };
    }

    internal Color LastHeaderBackForTest { get; private set; } = SystemColors.Control;

    internal Color LastHeaderTextForTest { get; private set; } = SystemColors.ControlText;

    internal bool HeaderOwnerDrawnForTest => _list.OwnerDraw;

    internal (int RowsDrawn, int LastRowBack, string FirstRowText) ListRowsDrawnForTest()
    {
        var first = _list.Items.Count > 0 ? _list.Items[0].Text : string.Empty;
        return (_rowsDrawn, _lastRowBackArgb, first);
    }

    internal void ResetRowsDrawnForTest() => _rowsDrawn = 0;

    internal List<(string Text, bool HasImage, int OpaquePixels, int DominantArgb)> ToolButtonIconsForTest()
    {
        var result = new List<(string, bool, int, int)>();
        foreach (ToolStrip strip in DescendantStrips(this))
        {
            foreach (ToolStripItem item in strip.Items)
            {
                if (item is not ToolStripButton button)
                {
                    continue;
                }

                var opaque = 0;
                var argb = 0;
                if (button.Image is Bitmap bmp)
                {
                    var counts = new Dictionary<int, int>();
                    for (var y = 0; y < bmp.Height; y++)
                    {
                        for (var x = 0; x < bmp.Width; x++)
                        {
                            var p = bmp.GetPixel(x, y);
                            if (p.A <= 128)
                            {
                                continue;
                            }

                            opaque++;
                            var rgb = p.ToArgb() & 0x00FFFFFF;
                            counts[rgb] = counts.TryGetValue(rgb, out var n) ? n + 1 : 1;
                        }
                    }

                    foreach (var kv in counts)
                    {
                        if (kv.Value > (counts.TryGetValue(argb & 0x00FFFFFF, out var cur) ? cur : 0))
                        {
                            argb = kv.Key;
                        }
                    }
                }

                result.Add((button.Text ?? "", button.Image is not null, opaque, argb));
            }
        }

        return result;
    }

    internal (int StripHeight, List<(string Text, int W, int H, bool ImageAbove, int ImgW)> Buttons) ToolbarLayoutForTest()
    {
        var buttons = new List<(string, int, int, bool, int)>();
        var stripHeight = 0;
        foreach (ToolStrip strip in DescendantStrips(this))
        {
            stripHeight = Math.Max(stripHeight, strip.Height);
            foreach (ToolStripItem item in strip.Items)
            {
                if (item is not ToolStripButton b)
                {
                    continue;
                }

                buttons.Add((b.Text ?? "", b.Width, b.Visible ? b.Height : 0,
                    b.TextImageRelation == TextImageRelation.ImageAboveText,
                    b.Image?.Width ?? 0));
            }
        }

        return (stripHeight, buttons);
    }

    private static IEnumerable<ToolStrip> DescendantStrips(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is ToolStrip strip and not MenuStrip and not StatusStrip)
            {
                yield return strip;
            }

            foreach (var nested in DescendantStrips(child))
            {
                yield return nested;
            }
        }
    }

    internal void ForceListRepaintForTest()
    {
        _list.Invalidate();
        _list.Update();
        _list.Refresh();
        Application.DoEvents();
    }

    private void SetHoveredRow(int index)
    {
        if (_hoverIndex == index) return;
        int previous = _hoverIndex;
        _hoverIndex = index;
        _hoverSwitchCount++;

        if ((uint)previous < (uint)_list.Items.Count) _list.RedrawItems(previous,previous,true);
        if ((uint)index < (uint)_list.Items.Count) _list.RedrawItems(index,index,true);
    }

    private void OnListDrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        var swStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _drawItemCalls++;
        var skin = _paintSkin;

        var back = e.Item.Selected
            ? Skin.Blend(skin.Surface, skin.Accent, 0.16f)
            : e.ItemIndex == _hoverIndex ? Skin.Blend(skin.Surface,skin.Accent,.07f) : skin.Surface;

        e.Graphics.FillRectangle(BrushFor(back), e.Bounds);

        _rowsDrawn++;
        _lastRowBackArgb = back.ToArgb();

        if (e.Item.Focused && e.Item.Selected)
        {
            var r = e.Bounds;
            r.Width--;
            r.Height--;
            using var pen = new Pen(skin.Accent);
            e.Graphics.DrawRectangle(pen, r);
        }

        if (e.ItemIndex < 0 || _list.Columns.Count == 0)
        {
            return;
        }

        var nameBounds = new Rectangle(
            e.Bounds.X + 10,
            e.Bounds.Y,
            Math.Max(10, _list.Columns[0].Width - 12),
            e.Bounds.Height);

        var imageList = _list.SmallImageList;
        if (imageList is not null && e.Item.ImageIndex >= 0 && e.Item.ImageIndex < imageList.Images.Count)
        {
            var iconSize = imageList.ImageSize.Height;
            var iconY = e.Bounds.Y + (e.Bounds.Height - iconSize) / 2;
            imageList.Draw(e.Graphics, nameBounds.X, iconY, e.Item.ImageIndex);
            nameBounds.X += imageList.ImageSize.Width + 8;
            nameBounds.Width -= imageList.ImageSize.Width + 8;
        }

        TextRenderer.DrawText(
            e.Graphics,
            e.Item.Text,
            e.Item.Font,
            nameBounds,
            skin.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.NoPrefix);

        for (var col = 1; col < _list.Columns.Count && col < e.Item.SubItems.Count; col++)
        {
            if (_list.Columns[col].Width <= 0) continue;
            var sub = e.Item.SubItems[col];
            var bounds = sub.Bounds;
            if (bounds.Right <= 0 || bounds.Left >= _list.ClientSize.Width) continue;
            var colRect = new Rectangle(bounds.X + 9, e.Bounds.Y, Math.Max(1,bounds.Width-18), e.Bounds.Height);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            if(_list.Columns[col].TextAlign==HorizontalAlignment.Right) flags|=TextFormatFlags.Right;

            TextRenderer.DrawText(e.Graphics, sub.Text, sub.Font, colRect, skin.Text, flags);
        }

        _drawItemSeconds += (System.Diagnostics.Stopwatch.GetTimestamp() - swStart)
                            / (double)System.Diagnostics.Stopwatch.Frequency;
    }

    private void OnListDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        var skin = _paintSkin;
        LastHeaderBackForTest = skin.Back;
        LastHeaderTextForTest = skin.Text;
        e.Graphics.FillRectangle(BrushFor(skin.Back), e.Bounds);

        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        if (e.Header?.TextAlign == HorizontalAlignment.Right)
        {
            flags |= TextFormatFlags.Right;
        }

        var header = Rectangle.Inflate(e.Bounds, -8, 0);
        if (e.ColumnIndex == _sortColumn) header.Width = Math.Max(0, header.Width - 14);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text, e.Font, header, skin.Text, flags);

        if (e.ColumnIndex == _sortColumn && _sortColumn >= 0 && _sortColumn < _list.Columns.Count)
        {
            var b = e.Bounds;
            var size = 7;
            var x = b.Right - size - 6;
            var y = b.Top + b.Height / 2 - size / 2;

            var arrow = BrushFor(skin.Text);
            Span<Point> tri = stackalloc Point[3];
            if (!_sortAscending)
            {
                tri[0] = new Point(x, y);
                tri[1] = new Point(x + size, y);
                tri[2] = new Point(x + size / 2, y + size);
            }
            else
            {
                tri[0] = new Point(x, y + size);
                tri[1] = new Point(x + size, y + size);
                tri[2] = new Point(x + size / 2, y);
            }

            e.Graphics.FillPolygon(arrow, tri.ToArray());
        }

        using var line = new Pen(skin.Border);
        e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private void AttachBackdrop()
    {
        var t = _paintTheme;
        var needs = (t.Wallpaper is { IsUsable: true, Opacity: > 0 })
                    || t.Opacity < 100
                    || t.TintStrength > 0;

        if (_backdropPaint is not null)
        {
            Paint -= _backdropPaint;
            _backdropPaint = null;
        }

        if (!needs)
        {
            BackColor = t.Back;
            Invalidate();
            return;
        }

        DoubleBufferHelper.Enable(this);

        BackColor = t.Back;
        Invalidate(true);
    }

    private PaintEventHandler? _backdropPaint;

    private void ApplyToolbarStyle()
    {
        var style = _paintTheme.Toolbar ?? ToolbarStyle.Default;

        var strip = _archiveBar.Controls.OfType<ToolStrip>().Single();
        ArchiveChrome.StyleToolbar(strip, style, Font, _paintTheme.Id is "InkNavy" or "Dark" || _paintTheme.Id.StartsWith("KZip.",StringComparison.Ordinal));
    }

    private void ApplyTheme()
    {
        InvalidatePaintCache();

        var skin = _paintSkin;
        var dark = skin.Surface.GetBrightness() < .5;

        var formBack = skin.Back;
        var textColor = skin.Text;
        var listBack = skin.Surface;
        var boxBack = skin.Input;

        BackColor = formBack;
        ForeColor = textColor;
        _tree.BackColor = listBack;
        _tree.ForeColor = textColor;
        UpdateEmptyState();
        _list.BackColor = listBack;
        _list.ForeColor = textColor;
        _pathBox.BackColor = boxBack;
        _pathBox.ForeColor = textColor;
        _searchBox.BackColor = boxBack;
        _searchBox.ForeColor = textColor;
        _split.BackColor = formBack;

        _split.Panel1.BackColor = formBack;
        _split.Panel2.BackColor = formBack;
        _pathPanel.BackColor = formBack;

        _pathPanel.ForeColor = textColor;

        var toolBack = skin.EffectiveToolBar;
        WindowChrome.Apply(this, skin, dark, _paintTheme.Window);
        WindowChrome.ApplyBackdrop(this, _paintTheme.Backdrop ?? BackdropKind.None);

        AttachBackdrop();

        SkinHooks.Attach(this, _paintTheme);

        ApplyToolbarStyle();

        if (MainMenuStrip is MotionMenuStrip menuBar) menuBar.SetMotion(_paintTheme.AnimationLevel);
        var renderer = new ArchiveChrome(skin);

        _activeIconSet = IconSetFor(_settings.Theme);

        ApplyToolStripSkin(this, skin, renderer);
        foreach (ToolStripMenuItem command in MainMenuStrip!.Items.OfType<ToolStripMenuItem>())
            if (command.HasDropDownItems) renderer.StyleCommands(command.DropDown);
        renderer.StyleCommands(_tree.ContextMenuStrip!);
        renderer.StyleCommands(_list.ContextMenuStrip!);
        renderer.StyleCommands(_archiveBar.Controls.OfType<ToolStrip>().Single().OverflowButton.DropDown);

        _progress.Accent=skin.Accent;
        _progress.Track=Skin.Blend(skin.Back,skin.Muted,.18f);
        _statusLabel.ForeColor = skin.Muted;
        _versionLabel.ForeColor = skin.Muted;
        _homeCommand.ForeColor = skin.Accent;
        _searchBox.ForeColor = skin.Text;
        _infoLabel.ForeColor = skin.Muted;
        _welcome.ApplyTheme(_paintTheme, dark);
    }

    private static void ApplyToolStripSkin(Control root, Skin skin, ToolStripRenderer renderer)
    {
        foreach (Control control in root.Controls)
        {
            switch (control)
            {
                case MenuStrip menu:
                    menu.RenderMode = ToolStripRenderMode.Professional;
                    menu.BackColor = skin.EffectiveMenuBar;
                    menu.ForeColor = skin.Text;
                    menu.Renderer = renderer;
                    PaintItems(menu, skin);
                    break;
                case StatusStrip status:

                    status.RenderMode = ToolStripRenderMode.Professional;
                    status.BackColor = skin.Back;
                    status.ForeColor = skin.Text;
                    status.Renderer = renderer;
                    PaintItems(status, skin);
                    break;
                case ToolStrip strip:

                    strip.RenderMode = ToolStripRenderMode.Professional;
                    strip.BackColor = skin.EffectiveToolBar;
                    strip.ForeColor = skin.Text;
                    strip.Renderer = renderer;
                    PaintItems(strip, skin);
                    RepaintToolIcons(strip, skin, _activeIconSet);
                    break;
            }

            ApplyToolStripSkin(control, skin, renderer);
        }
    }

    private static void PaintItems(ToolStrip strip, Skin skin)
    {
        foreach (ToolStripItem item in strip.Items)
        {
            item.ForeColor = skin.Text;
            if (item is ToolStripMenuItem menuItem)
            {
                foreach (ToolStripItem sub in menuItem.DropDownItems)
                {
                    sub.ForeColor = skin.Text;
                }
            }
        }
    }

    private static void RepaintToolIcons(ToolStrip strip, Skin skin, IconSet iconSet)
    {
        ToolIcons.ClearCache();
        foreach (ToolStripItem item in strip.Items)
        {
            if (item is not ToolStripButton button)
            {
                continue;
            }

            var icon = button.Tag as ToolIcons.ToolIcon? ?? GuessIcon(button.Text ?? "");
            if (icon is null)
            {
                continue;
            }

            button.Image = ToolIcons.Get(
                icon.Value, icon == ToolIcons.ToolIcon.Extract ? skin.Accent : skin.Text,
                strip.ImageScalingSize.Width, iconSet);
        }
    }

    private static IconSet IconSetFor(string? themeId)
    {
        try
        {
            var theme = Theme.Parse(themeId);
            return theme.Toolbar?.IconSet ?? IconSet.Line;
        }
        catch
        {
            return IconSet.Line;
        }
    }

    private static ToolIcons.ToolIcon? GuessIcon(string text) => text switch
    {
        "打开" => ToolIcons.ToolIcon.Open,
        "新建" => ToolIcons.ToolIcon.New,
        "解压" => ToolIcons.ToolIcon.Extract,
        "测试" => ToolIcons.ToolIcon.Test,
        "修复" => ToolIcons.ToolIcon.Repair,
        "设置" => ToolIcons.ToolIcon.Settings,
        "打开所在目录" => ToolIcons.ToolIcon.Reveal,
        "取消" => ToolIcons.ToolIcon.Cancel,
        _ => null,
    };

    internal sealed class SkinColorTable : ProfessionalColorTable
    {
        private readonly Skin _skin;

        public SkinColorTable(Skin skin) => _skin = skin;

        private Color Hover => Skin.Blend(_skin.EffectiveToolBar, _skin.Accent, 0.16f);
        private Color Pressed => Skin.Blend(_skin.EffectiveToolBar, _skin.Accent, 0.28f);

        private Color DropBack => Skin.Blend(_skin.EffectiveMenuBar, _skin.Text, 0.04f);

        public override Color MenuStripGradientBegin => _skin.EffectiveMenuBar;
        public override Color MenuStripGradientEnd => _skin.EffectiveMenuBar;
        public override Color ToolStripGradientBegin => _skin.EffectiveToolBar;
        public override Color ToolStripGradientMiddle => _skin.EffectiveToolBar;
        public override Color ToolStripGradientEnd => _skin.EffectiveToolBar;
        public override Color StatusStripGradientBegin => _skin.Back;
        public override Color StatusStripGradientEnd => _skin.Back;
        public override Color ToolStripDropDownBackground => DropBack;
        public override Color ImageMarginGradientBegin => DropBack;
        public override Color ImageMarginGradientMiddle => DropBack;
        public override Color ImageMarginGradientEnd => DropBack;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Pressed;
        public override Color MenuItemPressedGradientEnd => Pressed;
        public override Color MenuItemBorder => Hover;
        public override Color MenuBorder => _skin.Border;
        public override Color ToolStripBorder => _skin.Border;
        public override Color ButtonSelectedHighlight => Hover;
        public override Color ButtonPressedHighlight => Pressed;
        public override Color ButtonSelectedBorder => Hover;
        public override Color SeparatorDark => _skin.Border;
        public override Color SeparatorLight => _skin.Back;
        public override Color GripDark => _skin.Border;
        public override Color GripLight => _skin.Back;
        public override Color OverflowButtonGradientBegin => _skin.Back;
        public override Color OverflowButtonGradientEnd => _skin.Back;
    }

    private bool _fitName;
    private void FitNameColumn()
    {
        if (!_fitName || _list.Columns.Count!=6 || _list.ClientSize.Width<=0) return;
        var width=_list.ClientSize.Width-3;
        for(int i=1;i<6;i++) width-=_list.Columns[i].Width;
        width=Math.Max(UiPx(160),width);
        if (_list.Columns[0].Width!=width) _list.Columns[0].Width=width;
    }

    private void ApplyColumns()
    {
        if (_list.Columns.Count < 6)
        {
            return;
        }

        int[] defaults = [285, 92, 92, 177, 94, 110];
        var visible = new[]
        {
            true, true, _settings.ShowCompressedSize, _settings.ShowModified, _settings.ShowMethod, _settings.ShowCrc,
        };
        IReadOnlyList<int> widths = _settings.ColumnWidths.Count == 6 ? _settings.ColumnWidths : defaults;
        _originalColumnWidths=null;
        _fitName=false;
        for (var i = 0; i < 6; i++)
        {
            int min = i switch
            {
                1 or 2 => TextRenderer.MeasureText("888.88 MB",_list.Font).Width + 17,
                3 => TextRenderer.MeasureText("2000-12-31 23:59",_list.Font).Width + 19,
                5 => TextRenderer.MeasureText("DDDDDDDD",_list.Font).Width + 17,
                _ => 40,
            };
            _list.Columns[i].Width = visible[i] ? Math.Max(min, _settings.ColumnWidths.Count == 6 ? SavedPixels(widths[i]) : UiPx(widths[i])) : 0;
        }
        _fitName=widths[0]==defaults[0];
        FitNameColumn();
    }

    private void AddRecent(string path)
    {
        var full = Path.GetFullPath(path);
        _settings.RecentFiles.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        _settings.RecentFiles.Insert(0, full);
        if (_settings.RecentFiles.Count > 10)
        {
            _settings.RecentFiles.RemoveRange(10, _settings.RecentFiles.Count - 10);
        }

        SettingsStore.Save(_settings);
        RebuildRecentMenu();
    }

    private void RebuildRecentMenu()
    {
        _welcome.SetRecent(_settings.RecentFiles);

        while (_recentMenu.DropDownItems.Count > 0) _recentMenu.DropDownItems[0].Dispose();
        if (MainMenuStrip?.Renderer is ArchiveChrome chrome) chrome.StyleCommands(_recentMenu.DropDown);
        if (_settings.RecentFiles.Count == 0)
        {
            _recentMenu.DropDownItems.Add(new ToolStripMenuItem("（空）") { Enabled = false });
            return;
        }

        foreach (var path in _settings.RecentFiles)
        {
            var item = new ToolStripMenuItem($"{Path.GetFileName(path)}    —    {Path.GetDirectoryName(path)}".Replace("&","&&"))
            {
                ToolTipText = path,
            };
            var captured = path;
            item.Click += (_, _) =>
            {
                if (File.Exists(captured))
                {
                    OpenArchive(captured);
                }
                else
                {
                    AppNotice.Show(this, "文件已不存在：" + captured, "KZip");
                }
            };
            _recentMenu.DropDownItems.Add(item);
        }

        _recentMenu.DropDownItems.Add(new ToolStripSeparator());
        _recentMenu.DropDownItems.Add(MenuItem("清空最近记录", Keys.None, (_, _) =>
        {
            _settings.RecentFiles.Clear();
            SettingsStore.Save(_settings);
            RebuildRecentMenu();
        }));
    }

    internal (int FolderCount, int TopNodes, int TotalNodes, string[] Sample) SessionFoldersForTest()
    {
        var folders = _session is null
            ? Array.Empty<string>()
            : _session.Folders.Where(f => f.Length > 0).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();

        var total = 0;
        void Count(TreeNode node)
        {
            total++;
            foreach (TreeNode child in node.Nodes)
            {
                Count(child);
            }
        }

        foreach (TreeNode node in _tree.Nodes)
        {
            Count(node);
        }

        return (folders.Length, _tree.Nodes.Count, total, folders.Take(8).ToArray());
    }

    internal List<(string Key, bool IsDir, string Parent)> EntryKeysForTest(int take = 12)
    {
        var result = new List<(string, bool, string)>();
        if (_session is null)
        {
            return result;
        }

        foreach (var entry in _session.RawEntriesForTest())
        {
            var key = ArchiveSession.NormalizeKey(entry.Key);
            if (key.Length == 0)
            {
                continue;
            }

            result.Add((key, entry.IsDirectory, ArchiveSession.ParentOf(key)));
            if (result.Count >= take)
            {
                break;
            }
        }

        return result;
    }

    internal bool TreeVisibleForTest => _tree.Visible && _tree.Width > 0;

    internal int TreeWidthForTest => _tree.Width;

    internal void ReloadThemeForTest()
    {
        var fresh = SettingsStore.Load();
        _settings.Theme = fresh.Theme;

        ApplyTheme();
        Invalidate(true);
    }

    private void OpenSkinManager()
    {
        using var form = new ThemeStudioForm(_settings);
        form.ShowDialog(this);
        ApplyTheme();
    }

    private bool CanEditArchive
    {
        get
        {
            if (_session is null)
            {
                return false;
            }

            var extension = Path.GetExtension(_session.Path);
            return extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) ||
                   extension.Equals(".7z", StringComparison.OrdinalIgnoreCase);
        }
    }

    private void UpdateEditState()
    {
        var canEdit = CanEditArchive && !_busy;
        _addFilesMenu.Enabled = canEdit;
        _addFolderMenu.Enabled = canEdit;
        _deleteEntryMenu.Enabled = canEdit;
    }

    private void AddFilesToArchive()
    {
        if (!CanEditArchive || _busy)
        {
            return;
        }

        using var dialog = new OpenFileDialog { Multiselect = true, Title = "添加到压缩包" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _ = EditAddAsync(dialog.FileNames);
        }
    }

    private void AddFolderToArchive()
    {
        if (!CanEditArchive || _busy)
        {
            return;
        }

        using var dialog = new FolderBrowserDialog { Description = "选择要添加的文件夹" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _ = EditAddAsync([dialog.SelectedPath]);
        }
    }

    private void DeleteSelectedEntries()
    {
        if (!CanEditArchive || _busy)
        {
            return;
        }

        var selected = SelectedItems();
        if (selected.Count == 0)
        {
            AppNotice.Show(this, "请先在列表里选中要删除的文件或文件夹。", "KZip");
            return;
        }

        var answer = AppNotice.Show(
            this,
            $"从压缩包里删除 {selected.Count} 个条目？\n\n（ZIP 会重建并备份为 .kzip-bak；7Z 直接调用 7za 删除）",
            "KZip",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        _ = EditDeleteAsync(selected);
    }

    private async Task EditAddAsync(IReadOnlyList<string> paths)
    {
        if (_session is null || !CanEditArchive || _busy)
        {
            return;
        }

        var archive = _session.Path;
        var is7z = Path.GetExtension(archive).Equals(".7z", StringComparison.OrdinalIgnoreCase);

        var password = is7z ? _session.Password : null;

        SetBusy(true, "正在添加到压缩包...");
        _cts = new CancellationTokenSource();

        using var dialog = new CompressProgressForm();
        dialog.Text = "正在添加到压缩包";
        var progress = new Progress<string>(message => dialog.SetFileText(message));
        IProgress<CreateProgress>? createProgress = new Progress<CreateProgress>(dialog.UpdateProgress);

        try
        {
            var work = Task.Run(async () =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, dialog.Cts.Token);

                if (is7z)
                {
                    await Task.Run(() => SevenZipCli.AddTo7z(archive, paths, password, createProgress, linked.Token));
                }
                else
                {
                    await Task.Run(() => ZipEditService.AddFiles(archive, paths, progress, createProgress, linked.Token));
                }
            });

            _ = work.ContinueWith(_ => dialog.Finish(), TaskScheduler.Default);
            dialog.ShowDialog(this);
            await work;

            OpenArchive(archive, password);
            _statusLabel.Text = "已添加到压缩包。";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "已取消。";
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task EditDeleteAsync(IReadOnlyList<ArchiveItem> selected)
    {
        if (_session is null || !CanEditArchive || _busy)
        {
            return;
        }

        var archive = _session.Path;
        var is7z = Path.GetExtension(archive).Equals(".7z", StringComparison.OrdinalIgnoreCase);

        var password = is7z ? _session.Password : null;

        SetBusy(true, "正在删除条目...");
        _cts = new CancellationTokenSource();

        using var dialog = new CompressProgressForm();
        dialog.Text = "正在从压缩包删除";
        var progress = new Progress<string>(message => dialog.SetFileText(message));
        IProgress<CreateProgress>? createProgress = new Progress<CreateProgress>(dialog.UpdateProgress);

        try
        {
            var keys7z = selected
                .Select(i => i.IsDirectory
                    ? i.Key.Replace('/', '\\') + "\\*"
                    : i.Key.Replace('/', '\\'))
                .ToList();
            var keysZip = selected.Select(i => i.Key).ToList();

            var work = Task.Run(async () =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, dialog.Cts.Token);

                if (is7z)
                {
                    await Task.Run(() => SevenZipCli.DeleteFrom7z(archive, keys7z, password, createProgress, linked.Token));
                }
                else
                {
                    await Task.Run(() => ZipEditService.DeleteEntries(archive, keysZip, progress, createProgress, linked.Token));
                }
            });

            _ = work.ContinueWith(_ => dialog.Finish(), TaskScheduler.Default);
            dialog.ShowDialog(this);
            await work;

            OpenArchive(archive, password);
            _statusLabel.Text = "已删除选中的条目。";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "已取消。";
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RegisterShellMenu()
    {
        try
        {
            ShellIntegration.Register();
            AppNotice.Show(this, "已注册右键菜单（当前用户，无需管理员）。\n在资源管理器里右键文件/文件夹/压缩包即可看到 KZip。",
                "KZip", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UnregisterShellMenu()
    {
        try
        {
            ShellIntegration.Unregister();
            AppNotice.Show(this, "已取消右键菜单。", "KZip");
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenDndLog()
    {
        DndLog.Write("user opened log");
        if (File.Exists(DndLog.LogPath))
        {
            StartWithSystemTool("notepad.exe", DndLog.LogPath);
        }
        else
        {
            AppNotice.Show(this, "还没有拖放日志。先拖一个文件试试。", "KZip");
        }
    }

    private void ShowAbout()
    {
        using var about=new AboutForm();
        about.ShowDialog(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        foreach (var drag in _pendingDrags)
        {
            try
            {
                drag.Dispose();
            }
            catch
            {
            }
        }

        _pendingDrags.Clear();
        _session?.Dispose();
        var normal = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (normal.Width > 0 && normal.Height > 0)
        {
            _settings.WindowWidth = normal.Width;
            _settings.WindowHeight = normal.Height;
            _settings.WindowDpi = DeviceDpi;
        }

        _settings.WindowMaximized = WindowState == FormWindowState.Maximized;
        _settings.SplitterDistance = _split.SplitterDistance;
        int[] defaults = [285, 92, 92, 177, 94, 110];
        var widths = new List<int>();
        for (var i = 0; i < _list.Columns.Count && i < 6; i++)
        {
            widths.Add(i==0 && _fitName ? defaults[0] : _list.Columns[i].Width > 0 ? _list.Columns[i].Width : UiPx(defaults[i]));
        }

        if (widths.Count == 6)
        {
            _settings.ColumnWidths = widths;
        }

        SettingsStore.Save(_settings);
        base.OnFormClosing(e);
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
