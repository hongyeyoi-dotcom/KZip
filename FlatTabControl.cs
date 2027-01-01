using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class FlatTabControl : Control
{
    internal const string HostTag = "FlatTabControl.Host";
    private readonly Panel _viewport = new();
    private readonly TabControl _host = new()
    {
        Tag = HostTag, Appearance = TabAppearance.FlatButtons,
        SizeMode = TabSizeMode.Fixed, ItemSize = new Size(1,1), Padding = Point.Empty,
        DrawMode = TabDrawMode.OwnerDrawFixed, TabStop = false
    };
    private readonly List<TabPage> _pages = [];
    private readonly Dictionary<int,Func<TabPage>> _factories = [];
    private readonly List<HomeAction> _links = [];
    private Skin _skin = Skin.BuiltIn[0];
    private int _selected;
    private int Rail => Math.Clamp(Width/5,154,204);
    private int Row => Math.Clamp((Height-26) / Math.Max(1,_pages.Count),31,49);

    public FlatTabControl()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        Controls.Add(_viewport);
        _viewport.Controls.Add(_host);
        _host.Selecting += (_,e)=> { if(e.TabPageIndex>=0) EnsurePage(e.TabPageIndex); };
        _host.SelectedIndexChanged += (_,_) => {
            if (_host.SelectedIndex >= 0) SelectedIndex = _host.SelectedIndex;
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IList<TabPage> TabPages => _pages;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TabPage? SelectedTab => _pages.Count > 0 ? _pages[_selected] : null;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (value < 0 || value >= _pages.Count || value == _selected) return;
            EnsurePage(value);
            var previous = _selected;
            _selected = value;
            _host.SelectedIndex = value;
            _links[previous].Invalidate();
            _links[value].Invalidate();
            Invalidate();
            SelectedIndexChanged?.Invoke(this,EventArgs.Empty);
        }
    }
    public event EventHandler? SelectedIndexChanged;

    public void AddPage(TabPage page)
    {
        int index = _pages.Count;
        _pages.Add(page);
        _host.TabPages.Add(page);
        var link = new HomeAction(page.Text,(g,c) => PaintLink(g,c,index), () => SelectedIndex = index)
        {
            TabIndex = index, AccessibleRole = AccessibleRole.PageTab
        };
        _links.Add(link);
        Controls.Add(link);
        _viewport.TabIndex = index+1;
        Arrange();
    }

    internal void AddDeferred(string title, Func<TabPage> factory)
    {
        _factories.Add(_pages.Count,factory);
        AddPage(new TabPage(title));
    }

    internal void EnsurePage(int index)
    {
        if (!_factories.TryGetValue(index,out var factory)) return;
        var page = _pages[index];
        if (page.HasChildren) return;
        page.SuspendLayout();
        try
        {
            using var content = factory();
            page.Padding = content.Padding;
            page.Controls.AddRange(content.Controls.Cast<Control>().ToArray());
            SkinHooks.AttachPage(page);
        }
        finally { page.ResumeLayout(true); }
    }

    internal void ResetPages(int first, int last)
    {
        for (int i=first;i<=last;i++)
        {
            if (!_factories.ContainsKey(i)) continue;
            var page = _pages[i];
            foreach (Control child in page.Controls.Cast<Control>().ToArray()) child.Dispose();
            page.AutoScrollPosition = Point.Empty;
        }
        EnsurePage(_selected);
    }

    public void ApplyStyle(Skin skin, ButtonStyle style)
    {
        _skin = skin;
        BackColor = skin.Surface;
        _viewport.BackColor = skin.Back;
        foreach (var link in _links) link.BackColor=skin.Surface;
        foreach (var page in _pages) page.BackColor = skin.Back;
        Invalidate(true);
    }

    private static string Icon(string label) => label switch
    {
        "常规" => "\uE713", "解压" => "\uE896", "压缩" => "\uE898", "上下文菜单" => "\uE700",
        "文件关联" => "\uE71B", "安全" => "\uE72E", "查看" => "\uE890", "高级" => "\uE90F",
        "主题" => "\uE790", "配色" => "\uE2B1", "按钮" => "\uE7C9", "工具栏" => "\uE8FD",
        "壁纸" => "\uE91B", "透明度" => "\uE793", "动画" => "\uE768", "图层" => "\uE81E",
        "字体" => "\uE8D2", _ => "\uE71D"
    };

    private void PaintLink(Graphics g,HomeAction link,int index)
    {
        bool selected = index == _selected;
        var accent = Skin.Blend(_skin.Accent,_skin.Text,.13f);
        Color ink = selected ? accent : _skin.Text;
        if (selected || link.Hot || link.Focused)
            ArchiveArtwork.Tile(g,new(0,1,link.Width-1,link.Height-2),9,
                Skin.Blend(_skin.Back,_skin.Accent,selected ? .14f : .065f));
        if (selected) ArchiveArtwork.Tile(g,new(0,link.Height/2-9,3,18),1.5f,accent);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        using var icon = new Font("Segoe MDL2 Assets",17,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,Icon(_pages[index].Text),icon,new Rectangle(15,0,23,link.Height),
            selected ? ink : _skin.Muted,flags);
        using var font = new Font(Font.FontFamily,Math.Min(16,Font.Height*.8f),selected ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,_pages[index].Text,font,new Rectangle(47,0,link.Width-49,link.Height),ink,flags);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_skin.Surface);
        if (_pages.Count == 0) return;
        using var fill = new SolidBrush(_skin.Back);
        g.FillRectangle(fill,Rail,0,Width,Height);
        string current = SelectedTab!.Text;
        var description = current switch
        {
            "常规" => "设置文件列表、任务通知和界面偏好",
            "解压" => "管理文件拖放、覆盖提示和双击解压行为",
            "压缩" => "选择创建压缩包时使用的格式和压缩级别",
            "上下文菜单" => "选择在 Windows 资源管理器右键菜单中显示的操作",
            "文件关联" => "管理默认由 KZip 打开的文件格式",
            "安全" => "设置解压前的文件检查",
            "查看" => "选择文件列表中的信息和界面主题",
            "高级" => "管理配置文件、临时文件和诊断日志",
            "主题" => "选择后立即切换，修改内置主题会另存为自定义副本",
            "配色" => "自定义窗口、文字和控件的颜色",
            "按钮" => "设置按钮形状、材质和交互效果",
            "工具栏" => "选择图标样式，调整尺寸和文字显示",
            "壁纸" => "设置窗口材质、标题栏与背景图片",
            "透明度" => "调整窗口背景的透光程度",
            "动画" => "设置菜单滑动和按钮的颜色过渡效果",
            "图层" => "调整壁纸上方的颜色覆盖效果",
            "字体" => "选择应用的字体和字号",
            _ => ""
        };
        using var heading = new Font(Font.FontFamily,22,FontStyle.Bold,GraphicsUnit.Pixel);
        using var caption = new Font(Font.FontFamily,14,GraphicsUnit.Pixel);
        const TextFormatFlags style = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g,current,heading,new Rectangle(Rail+26,13,Width-Rail-46,33),_skin.Text,style);
        TextRenderer.DrawText(g,description,caption,new Rectangle(Rail+26,48,Width-Rail-46,23),_skin.Muted,style);
        using var edge = new Pen(_skin.Border);
        g.DrawLine(edge,Rail,0,Rail,Height);
    }

    private void Arrange()
    {
        if (Width < 1 || Height < 1) return;
        for (int i = 0; i < _links.Count; i++) _links[i].Bounds = new(12,12+i*Row,Rail-24,Row-2);
        _viewport.Bounds = new(Rail+16,77,Math.Max(1,Width-Rail-32),Math.Max(1,Height-81));
        _host.Bounds = new(-4,-6,_viewport.Width+8,_viewport.Height+10);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Arrange(); }

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        bool nav = _links.Any(x => x.Focused);
        int step = keyData switch
        {
            Keys.Control | Keys.Tab => 1, Keys.Control | Keys.Shift | Keys.Tab => -1,
            Keys.Up when nav => -1, Keys.Down when nav => 1, _ => 0
        };
        if (step == 0 || _pages.Count == 0) return base.ProcessCmdKey(ref msg,keyData);
        SelectedIndex = (_selected + step + _pages.Count) % _pages.Count;
        _links[_selected].Focus();
        return true;
    }
}
