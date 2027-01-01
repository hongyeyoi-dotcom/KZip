using System.Drawing.Drawing2D;
using static KZip.ArchiveArtwork;

namespace KZip;

internal sealed class WelcomePanel : Panel
{
    private Theme _theme = Theme.InkNavy;
    private HomeLayout _layout;
    private Bitmap? _banner;
    private readonly HomeAction _open, _create, _more;
    private readonly List<HomeAction> _rows = [], _tools = [];
    private readonly ContextMenuStrip _recentMenu = new() { ShowImageMargin = false, ShowCheckMargin = false };
    private readonly System.Windows.Forms.Timer _hoverTimer = new() { Interval = 220 };
    private readonly ToolTip _tips = new();
    private string[] _recent = [];
    private bool _dragging;

    public event Action? OpenRequested, CreateRequested, RecentCleared;
    public event Action<string>? RecentRequested;
    public event Action<string[]>? FilesDropped;

    internal bool IsHomeVisible => Visible;
    internal Rectangle OpenCardBounds => _open.Bounds;
    internal Rectangle CreateCardBounds => _create.Bounds;
    internal bool RecentMenuVisible => _recentMenu.Visible;
    internal bool ArrowHovered => _open.ArrowHot;
    internal void HoverArrowForTest() => _open.HoverArrowForTest();
    internal void LeaveArrowForTest() => _open.LeaveForTest();
    internal IReadOnlyList<string> RecentMenuTexts =>
        _recentMenu.Items.Cast<ToolStripItem>().Select(i => i.Text ?? "").ToList();
    internal void CloseRecentForTest() => _recentMenu.Close();
    internal ContextMenuStrip RecentMenuForTest => _recentMenu;
    internal bool ClickRecentForTest(int index)
    {
        if (index < 0 || index >= _recentMenu.Items.Count ||
            _recentMenu.Items[index] is not ToolStripMenuItem { Enabled: true } item) return false;
        item.PerformClick();
        return true;
    }

    public WelcomePanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        _open = new HomeAction("打开压缩包", (g,b) => DrawButton(g,b,true), () => OpenRequested?.Invoke()) { SplitWidth = 31 };
        _create = new HomeAction("新建压缩包", (g,b) => DrawButton(g,b,false), () => CreateRequested?.Invoke());
        _more = new HomeAction("全部最近记录", (g,b) =>
            Label(g,"查看全部  ›", b.ClientRectangle, 13, b.Hot ? _theme.Text : _theme.Accent, right:true),
            () => ShowRecent(_more!));
        Controls.AddRange([_open, _create, _more]);
        _tips.SetToolTip(_open, "打开压缩包  Ctrl+O     最近打开  Alt+↓");
        _tips.SetToolTip(_create, "新建压缩包  Ctrl+N");
        _open.ArrowClicked += () => ShowRecent(_open);
        _open.ArrowChanged += () => { _hoverTimer.Stop(); if (_open.ArrowHot) _hoverTimer.Start(); };
        _hoverTimer.Tick += (_,_) => { _hoverTimer.Stop(); ShowRecent(_open); };

        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var row = new HomeAction("", (g,b) => DrawRecent(g,b,index), () => {
                if (index < _recent.Length) RecentRequested?.Invoke(_recent[index]);
            });
            Controls.Add(row);
            _rows.Add(row);
        }
        WireDrop(this);
        foreach (Control c in Controls) WireDrop(c);
        SetRecent([]);
    }

    internal void AddTool(string name, string hint, string glyph, int tint, Action action)
    {
        var button = new HomeAction(name, (g,b) => DrawRow(g,b,name,hint,glyph,Rgb(tint),false), action);
        _tips.SetToolTip(button, hint);
        WireDrop(button);
        _tools.Add(button);
        Controls.Add(button);
        Arrange();
    }

    private void WireDrop(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += (_,e) => {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) != true) return;
            e.Effect = DragDropEffects.Copy;
            _dragging = true;
            Invalidate();
        };
        target.DragLeave += (_,_) => { _dragging = false; Invalidate(); };
        target.DragDrop += (_,e) => {
            _dragging = false;
            Invalidate();
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
                FilesDropped?.Invoke(paths);
        };
    }

    public void ApplyTheme(bool dark) => ApplyTheme(Theme.Parse(SettingsStore.Load().Theme), dark);
    public void ApplyTheme(Theme theme, bool dark = false)
    {
        _theme = theme;
        BackColor = theme.Back;
        _more.BackColor = theme.Surface;
        foreach (var row in _rows) row.BackColor = theme.Surface;
        foreach (var tool in _tools) tool.BackColor = theme.Surface;
        _banner?.Dispose();
        _banner = null;
        new ArchiveChrome(theme.ToSkin()).StyleCommands(_recentMenu);
        _recentMenu.BackColor = theme.Surface;
        _recentMenu.ForeColor = theme.Text;
        Arrange();
        Invalidate(true);
    }

    public void SetRecent(IReadOnlyList<string> paths)
    {
        _hoverTimer.Stop();
        _recent = paths.ToArray();
        for (int i = 0; i < _rows.Count; i++)
        {
            var path = i < _recent.Length ? _recent[i] : "";
            _rows[i].AccessibleName = path;
            _tips.SetToolTip(_rows[i], path);
        }
        _more.Visible = _recent.Length > 0;
        Arrange();
        Invalidate(true);
    }

    private void ShowRecent(Control anchor)
    {
        if (_recentMenu.Visible || !anchor.IsHandleCreated || !anchor.Visible) return;
        while (_recentMenu.Items.Count > 0) _recentMenu.Items[0].Dispose();
        if (_recent.Length == 0)
            _recentMenu.Items.Add(new ToolStripMenuItem("还没有打开过压缩文件") { Enabled = false });
        foreach (var path in _recent)
        {
            var item = new ToolStripMenuItem($"{Path.GetFileName(path)}    —    {Path.GetDirectoryName(path)}".Replace("&","&&"))
                { ToolTipText = path, ForeColor = _theme.Text };
            item.Click += (_,_) => { _recentMenu.Hide(); RecentRequested?.Invoke(path); };
            _recentMenu.Items.Add(item);
        }
        if (_recent.Length > 0)
        {
            _recentMenu.Items.Add(new ToolStripSeparator());
            _recentMenu.Items.Add("清除历史记录", null, (_,_) => { _recentMenu.Hide(); RecentCleared?.Invoke(); });
        }
        _recentMenu.Show(anchor, new Point(0, anchor.Height));
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }
    private void Arrange()
    {
        if (_more is null || Width < 1 || Height < 1) return;
        var l = _layout = HomeLayout.Measure(ClientSize,Font.Height,FindForm()?.DeviceDpi ?? DeviceDpi);
        SuspendLayout();
        try
        {
            _open.SplitWidth = l.Px(31);
            _open.Bounds = l.Open;
            _create.Bounds = l.Create;
            _more.Bounds = new(l.Recent.Right - l.Px(108),l.Recent.Y+2,l.Px(84),l.Header - 4);
            for (int i=0; i<_rows.Count; i++)
            {
                var row = _rows[i];
                row.Visible = i < Math.Min(l.Rows,_recent.Length);
                if (i < Math.Min(l.Rows,_recent.Length)) row.Bounds = l.Row(l.Recent,i,l.Rows);
            }
            for (int i=0; i<_tools.Count; i++) _tools[i].Bounds = l.Row(l.Tools,i,_tools.Count);
        }
        finally { ResumeLayout(false); }
    }

    internal bool DrawButtonBase(Graphics g, Rectangle bounds)
    {
        var hero = _layout.Banner;
        if (_banner == null || !hero.Contains(bounds)) return false;
        float sx = (float)_banner.Width / hero.Width, sy = (float)_banner.Height / hero.Height;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_banner, new Rectangle(0,0,bounds.Width,bounds.Height),
            (bounds.Left-hero.Left)*sx, (bounds.Top-hero.Top)*sy, bounds.Width*sx, bounds.Height*sy, GraphicsUnit.Pixel);
        return true;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Arrange();
        Invalidate(true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        var l = _layout;
        if (_theme.Opacity == 100 && _theme.TintStrength == 0 && _theme.Wallpaper is null)
            g.Clear(_theme.Back);
        else
            BackdropPainter.Paint(g, ClientRectangle, _theme);
        if (l.Banner.Width <= 0 || l.Banner.Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (e.ClipRectangle.IntersectsWith(l.Banner))
        {
            if (_banner == null || (_banner.Size != l.Banner.Size && !BackdropPainter.InResizeLoop))
            {
                _banner?.Dispose();
                _banner = Banner(l.Banner.Size, _theme.Accent);
            }
            if (_banner.Size == l.Banner.Size) g.DrawImageUnscaled(_banner,l.Banner.Location);
            else
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_banner,l.Banner);
            }
            if (_dragging)
            {
                using var p = Round(Rectangle.Inflate(l.Banner,-7,-7),13);
                using var border = new Pen(Color.White,2) { DashStyle = DashStyle.Dash };
                g.DrawPath(border,p);
            }
            var title = new Rectangle(l.Open.X,l.TextTop,l.Banner.Width/2,l.Heading);
            Label(g, _dragging ? "松开以添加文件" : "拖放文件到这里", title, l.Heading*.7f/l.Scale, Color.White, true);
            Label(g, "拖入压缩包浏览内容，或拖入文件和文件夹新建压缩包",
                new(title.X,title.Bottom, l.Banner.Width*57/100,l.Caption),Math.Clamp(l.Caption*.55f/l.Scale,13,16),Rgb(0xd4deff));
        }
        void Section(Rectangle box, string caption)
        {
            if (!e.ClipRectangle.IntersectsWith(box)) return;
            Tile(g,new Rectangle(box.X,box.Y+2,box.Width,box.Height),15,Color.FromArgb(9,24,33,76));
            Tile(g,box,15,_theme.Surface,_theme.Border);
            Label(g,caption,new(box.X+l.Px(22),box.Y+2,box.Width-l.Px(95),l.Header-2),17,_theme.Text,true);
        }
        Section(l.Recent,"最近打开");
        Section(l.Tools,"常用工具");
        if (_recent.Length == 0)
        {
            int x = l.Recent.X+l.Recent.Width/2, y = (l.Recent.Y + l.Header + l.Recent.Bottom)/2;
            if (l.Recent.Height - l.Header > l.Px(112))
                Glyph(g,"\uE81C",new(x-l.Px(25),y-l.Px(57),l.Px(50),l.Px(45)),35,Skin.Blend(_theme.Muted,_theme.Surface,.35f));
            Label(g,"暂无最近记录",new(l.Recent.Left,y-l.Px(6),l.Recent.Width,l.Px(24)),15,_theme.Text,true,center:true);
            Label(g,"打开过的压缩包会显示在这里",new(l.Recent.Left,y+l.Px(19),l.Recent.Width,l.Px(23)),13,_theme.Muted,center:true);
        }
    }

    private void Label(Graphics g, string text, Rectangle r, float size, Color color,
        bool bold = false, bool center = false, bool right = false, string? family = null)
    {
        using var font = new Font(family ?? AppFont.Family, size * Math.Max(.8f,_layout.Scale), bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
            TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping |
            (center ? TextFormatFlags.HorizontalCenter : right ? TextFormatFlags.Right : TextFormatFlags.Left));
    }

    private void Glyph(Graphics g,string text,Rectangle r,int size,Color color) =>
        Label(g,text,r,size,color,center:true,family:"Segoe MDL2 Assets");

    private void DrawButton(Graphics g, HomeAction b, bool open)
    {
        Color ink = open ? Rgb(0x24367e) : Color.White;
        var fill = open ? (b.Hot ? Rgb(0xe7edff) : Color.White) : Color.FromArgb(b.Hot ? 68 : 27,Color.White);
        if (b.Pressed) fill = open ? Rgb(0xc8d6ff) : Color.FromArgb(92,Color.White);
        Tile(g,new Rectangle(1,1,b.Width-2,b.Height-2),9,fill,Color.FromArgb(135,Color.White));
        int w = b.Width - b.SplitWidth;
        int start = (w - _layout.Px(94))/2;
        Glyph(g,open ? "\uE8E5" : "\uE710",new(start,0,_layout.Px(21),b.Height),17,ink);
        Label(g,open ? "打开压缩包" : "新建压缩包",new(start+_layout.Px(26),0,_layout.Px(82),b.Height),14,ink,true);
        if (open)
        {
            using var p = new Pen(Rgb(0xc5cfea));
            g.DrawLine(p,w,10,w,b.Height-10);
            if (b.ArrowHot) Tile(g,new(w+2,4,b.SplitWidth-6,b.Height-8),6,Rgb(0xd1dcff));
            Glyph(g,"\uE70D",new(w,0,b.SplitWidth,b.Height),12,ink);
        }
    }

    private void DrawRecent(Graphics g, HomeAction b,int i)
    {
        if (i >= _recent.Length) return;
        var path = _recent[i];
        var type = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        var tint = type switch { "7Z" => 0x138875, "RAR" => 0x9752ce, "ZIP" => 0x4661de, _ => 0xb56a12 };
        DrawRow(g,b,Path.GetFileName(path),Path.GetDirectoryName(path) ?? "",
            type.Length is > 0 and <= 4 ? type : "FILE",Rgb(tint),true);
    }

    private void DrawRow(Graphics g, HomeAction b,string title,string hint,string glyph,Color tint,bool file)
    {
        int h = b.Height, w = b.Width;
        if (b.Hot || b.Focused) Tile(g,new(0,0,w-1,h-1),9,Skin.Blend(_theme.Surface,_theme.Accent,b.Pressed ? .16f : .08f));
        int P(int n) => _layout.Px(n);
        int d = Math.Max(1,Math.Min(P(40),h-P(6))), y = (h-d)/2;
        var icon = new Rectangle(P(12),y,d,d);
        Color ink = _theme.Surface.GetBrightness() < .5f ? Skin.Blend(tint,Color.White,.50f) : tint;
        Tile(g,icon,10,Skin.Blend(_theme.Surface,ink,.11f));
        if (file) Label(g,glyph,icon,Math.Min(12,d*.34f/_layout.Scale),ink,true,true,family:"Segoe UI");
        else Glyph(g,glyph,icon,Math.Clamp((int)(d/_layout.Scale)-5,1,20),ink);
        int x = icon.Right + P(13);
        bool detail = h >= P(47);
        Label(g,title,new(x,detail ? h/2-P(22) : 0,w-x-P(31),detail ? P(23) : h),15,_theme.Text,!file);
        if (detail) Label(g,hint,new(x,h/2+1,w-x-P(31),P(20)),13,_theme.Muted);
        Glyph(g,"\uE76C",new(w-P(28),0,P(20),h),12,b.Hot ? _theme.Accent : _theme.Muted);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hoverTimer.Dispose();
            _recentMenu.Dispose();
            _tips.Dispose();
            _banner?.Dispose();
        }
        base.Dispose(disposing);
    }
}
