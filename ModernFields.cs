using System.Drawing.Drawing2D;

namespace KZip;

internal static class FieldArt
{
    internal static int Height => Math.Max(38,AppFont.LineHeight+15);

    public static void Check(Graphics g,int x,int y,Color color)
    {
        using var pen = new Pen(color,2f) { StartCap = LineCap.Round,EndCap = LineCap.Round,LineJoin = LineJoin.Round };
        g.DrawLines(pen,new Point[] { new(x-5,y),new(x-1,y+4),new(x+6,y-4) });
    }
    public static void Chevron(Graphics g,int x,int y,Color color,bool right=false,bool up=false)
    {
        using var pen = new Pen(color,1.8f) { StartCap = LineCap.Round,EndCap = LineCap.Round,LineJoin = LineJoin.Round };
        int d = up ? -1 : 1;
        g.DrawLines(pen,right ? new Point[] { new(x-2,y-4),new(x+2,y),new(x-2,y+4) }
            : new Point[] { new(x-5,y-2*d),new(x,y+3*d),new(x+5,y-2*d) });
    }
    internal static Color Background(Control c,Skin skin) =>
        c.Enabled ? skin.Input : Skin.Blend(skin.Input,skin.Muted,.08f);
    internal static void Draw(Control c,Graphics g,Skin skin,bool hot,bool focus)
    {
        var bg = c.Parent?.BackColor ?? skin.Surface;
        g.Clear(bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (c.Width < 20 || c.Height < 20) return;
        var border = !c.Enabled ? skin.Border : focus ? skin.Accent :
            hot ? Skin.Blend(skin.Border,skin.Accent,.52f) : Skin.Blend(skin.Border,skin.Muted,.11f);
        ArchiveArtwork.Tile(g,new(1,1,c.Width-3,c.Height-3),9,Background(c,skin),border);
    }
    internal static void Chip(Graphics g, Rectangle rect, Skin skin,bool active)
    {
        ArchiveArtwork.Tile(g,rect,7,Skin.Blend(skin.Input,skin.Accent,active ? .15f : .065f));
    }
}

internal sealed class ChoiceOption(string label, bool active) : ToolStripMenuItem(label)
{
    internal bool Active => active;
}

internal sealed class StudioChoice : ComboBox
{
    internal Skin Palette = Skin.BuiltIn[0];
    private bool _hot;
    private ContextMenuStrip? _popup;
    private long _closedAt;
    public StudioChoice()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = FieldArt.Height - 8;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool open = _popup?.Visible == true;
        FieldArt.Draw(this,g,Palette,_hot,Focused || open);
        if (Width < 30) return;
        var ink = Enabled ? Palette.Text : Palette.Muted;
        var accent = Enabled ? Palette.Accent : Palette.Muted;
        var text = SelectedIndex >= 0 ? GetItemText(SelectedItem) : Text;
        TextRenderer.DrawText(g,text,Font,new Rectangle(13,0,Math.Max(1,Width-57),Height),ink,
            TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        int x = Width-21;
        if (Enabled) FieldArt.Chip(g,new(x-14,(Height-26)/2,28,26),Palette,_hot || open);
        FieldArt.Chevron(g,x,Height/2,accent,up:open);
    }
    protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
    protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void WndProc(ref Message m)
    {
        const int MouseDown = 0x201, Double = 0x203, ShowDropDown = 0x14f, IsDropped = 0x157;
        switch (m.Msg)
        {
            case MouseDown:
            case Double:
                if (Enabled && Environment.TickCount64-_closedAt > 130) OpenList();
                return;
            case IsDropped when _popup?.Visible == true:
                m.Result = 1;
                return;
            case ShowDropDown:
                if (m.WParam != IntPtr.Zero) OpenList(); else _popup?.Close();
                return;
        }
        base.WndProc(ref m);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Space or Keys.F4 || keyData == (Keys.Alt | Keys.Down))
        {
            OpenList();
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
    internal void OpenList()
    {
        if (!Enabled || !Visible || Items.Count==0 || _popup?.Visible==true) return;
        Focus();
        var drop = _popup = new ContextMenuStrip { Font = Font, ShowImageMargin = false };
        drop.MinimumSize = new Size(Math.Max(144,Width),0);
        int start = SelectedIndex;
        for (int i=0;i<Items.Count;i++)
        {
            int index = i;
            var option = new ChoiceOption((GetItemText(Items[i]) ?? "").Replace("&","&&"),index==start);
            option.Click += (_,_) =>
            {
                drop.Close();
                if (IsDisposed || index>=Items.Count) return;
                SelectedIndex = index;
                OnSelectionChangeCommitted(EventArgs.Empty);
            };
            drop.Items.Add(option);
        }
        new ArchiveChrome(Palette).StyleCommands(drop);
        drop.Closed += (_,_) =>
        {
            _closedAt = Environment.TickCount64;
            _popup = null;
            if (IsHandleCreated && !IsDisposed) BeginInvoke(() => drop.Dispose());
            else drop.Dispose();
            Invalidate();
        };
        var screen = Screen.FromControl(this).WorkingArea;
        int height = drop.GetPreferredSize(Size.Empty).Height;
        var bottom = PointToScreen(new(0,Height+4));
        drop.Show(this,new Point(0,bottom.Y+height > screen.Bottom && bottom.Y-screen.Top > height+Height
            ? -height-4 : Height+4));
        if (start>=0 && start<drop.Items.Count) drop.Items[start].Select();
        Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _popup?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class NumberField : Panel
{
    internal Skin Palette = Skin.BuiltIn[0];
    private readonly NumericUpDown _value;
    private readonly Panel _clip = new();
    private readonly Step _minus;
    private readonly Step _plus;
    public NumberField(NumericUpDown value)
    {
        DoubleBuffered = ResizeRedraw = true;
        MinimumSize = MaximumSize = new Size(0,FieldArt.Height);
        _value = value;
        _value.BorderStyle = BorderStyle.None;
        _value.Dock = DockStyle.None;
        _value.Margin = Padding.Empty;
        _value.TabIndex = 0;
        _value.Enter += (_,_) => Invalidate();
        _value.Leave += (_,_) => Invalidate();
        _value.ValueChanged += (_,_) => Invalidate(true);
        _value.EnabledChanged += (_,_) => Invalidate(true);
        _clip.Controls.Add(_value);
        _minus = new Step(this,-1);
        _plus = new Step(this,1);
        Controls.AddRange([_clip,_minus,_plus]);
        Resize += (_,_) => Arrange();
        FontChanged += (_,_) => Arrange();
        Arrange();
    }
    private void Arrange()
    {
        _clip.Bounds = new Rectangle(13,(Height-_value.Height)/2,Math.Max(1,Width-92),_value.Height);
        _value.Bounds = new Rectangle(0,0,_clip.Width+SystemInformation.VerticalScrollBarWidth+8,_value.Height);
        _minus.Bounds = new Rectangle(Width-71,(Height-28)/2,29,28);
        _plus.Bounds = new Rectangle(Width-37,(Height-28)/2,29,28);
    }
    public override Size GetPreferredSize(Size proposedSize) => new(136,FieldArt.Height);
    protected override void OnPaint(PaintEventArgs e)
    {
        FieldArt.Draw(this,e.Graphics,Palette,ClientRectangle.Contains(PointToClient(MousePosition)),ContainsFocus);
    }
    protected override void OnClick(EventArgs e) { base.OnClick(e); _value.Focus(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }

    private sealed class Step : Control
    {
        private readonly NumberField _field;
        private readonly int _direction;
        private bool _hot;
        private readonly System.Windows.Forms.Timer _repeat = new();
        internal Step(NumberField field,int direction)
        {
            _field = field; _direction = direction;
            AccessibleName = direction>0 ? "增加" : "减少";
            AccessibleRole = AccessibleRole.PushButton;
            DoubleBuffered = true;
            TabStop = false;
            Cursor = Cursors.Hand;
            _repeat.Tick += (_,_) => { _repeat.Interval=85; if (_hot) Change(); };
        }
        private bool Available => _field._value.Enabled && (_direction > 0
            ? _field._value.Value < _field._value.Maximum : _field._value.Value > _field._value.Minimum);
        private void Change()
        {
            if (!Available) return;
            var number = _field._value;
            if (_direction>0) number.UpButton(); else number.DownButton();
            number.Focus();
            number.Select(0,number.Text.Length);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !Available) return;
            Capture=true;
            Change();
            _repeat.Interval=450;
            _repeat.Start();
        }
        protected override void OnMouseUp(MouseEventArgs e) { Capture=false; _repeat.Stop(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) _repeat.Stop(); base.OnMouseCaptureChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { _hot=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hot=false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var skin = _field.Palette;
            g.Clear(FieldArt.Background(_field,skin));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            FieldArt.Chip(g,new Rectangle(0,0,Width-1,Height-1),skin,_hot && Available);
            using var p = new Pen(Available ? skin.Accent : Skin.Blend(skin.Muted,skin.Input,.6f),1.8f)
                { StartCap=LineCap.Round,EndCap=LineCap.Round };
            int x=Width/2,y=Height/2;
            g.DrawLine(p,x-5,y,x+5,y);
            if (_direction>0) g.DrawLine(p,x,y-5,x,y+5);
        }
        protected override void Dispose(bool disposing) { if (disposing) _repeat.Dispose(); base.Dispose(disposing); }
    }
}
