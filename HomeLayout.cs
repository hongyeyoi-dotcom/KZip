namespace KZip;

internal readonly record struct HomeLayout(Rectangle Banner, Rectangle Open, Rectangle Create,
    Rectangle Recent, Rectangle Tools, int Header, int Rows, int Inset, int TextTop, int Heading, int Caption, float Scale)
{
    public int Px(int value) => (int)Math.Round(value * Scale);
    public static HomeLayout Measure(Size size, int line, int dpi = WindowMetrics.DesignDpi)
    {
        float scale = Math.Clamp(dpi/(float)WindowMetrics.DesignDpi,.8f,Math.Max(.8f,Math.Min(size.Width/710f,size.Height/332f)));
        int P(int n) => (int)Math.Round(n*scale);
        Rectangle R(Rectangle r) => Rectangle.FromLTRB(P(r.Left),P(r.Top),P(r.Right),P(r.Bottom));
        size = new Size((int)Math.Round(size.Width/scale),(int)Math.Round(size.Height/scale));
        line = (int)Math.Round(line/scale);
        int pad = Math.Clamp(Math.Min(size.Width / 28, size.Height / 21), 12, 42);
        int width = Math.Max(1, Math.Min(1120, size.Width - pad * 2));
        int height = Math.Max(1, Math.Min(765, size.Height - pad * 2));
        int x = (size.Width - width) / 2, y = (size.Height - height) / 2;
        int gap = Math.Clamp(height / 27, 12, 22);
        int h = Math.Clamp(height * 42 / 100, 148, 286);
        int header = Math.Clamp(height / 10, 36, 64);
        int right = width * 36 / 100;
        var hero = new Rectangle(x, y, width, h);
        var recent = new Rectangle(x, hero.Bottom + gap, Math.Max(1,width - gap - right), Math.Max(1,height - h - gap));
        var tools = new Rectangle(recent.Right + gap, recent.Top, right, recent.Height);
        int count = Math.Clamp((recent.Height - header - 10) / Math.Max(51, 2*line+9), 1, 6);
        int inset = Math.Clamp(width / 24, 22, 48);
        int bh = Math.Clamp(h / 5, 36, 48);
        int bw = Math.Clamp(width / 5, 132, 175);
        int heading = Math.Clamp(h / 5, 30, 50);
        int caption = Math.Clamp(h / 8, 23, 32);
        int content = heading + caption + h/10 + bh;
        int top = y + (h - content)/2;
        var open = new Rectangle(x + inset, top + content - bh, bw, bh);
        var create = new Rectangle(open.Right + 12, open.Top, bw, bh);
        return new(R(hero),R(open),R(create),R(recent),R(tools),P(header),count,P(inset),P(top),P(heading),P(caption),scale);
    }

    public Rectangle Row(Rectangle area, int index, int count)
    {
        int h = Math.Min(Px(86), Math.Max(1,(area.Height - Header - Px(9)) / count));
        return new(area.X + Px(10), area.Y + Header + index*h, Math.Max(1,area.Width - Px(20)), h);
    }
}

internal sealed class HomeAction : Control
{
    private readonly Action<Graphics, HomeAction> _draw;
    internal bool Hot { get; private set; }
    internal bool Pressed { get; private set; }
    internal bool ArrowHot { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SplitWidth { get; set; }
    internal event Action? ArrowChanged;
    internal event Action? ArrowClicked;

    internal HomeAction(string label, Action<Graphics, HomeAction> draw, Action run)
    {
        _draw = draw;
        SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        AccessibleName = label;
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = true;
        Click += (_, e) => {
            if (e is MouseEventArgs mouse && mouse.X >= Width - SplitWidth) ArrowClicked?.Invoke();
            else run();
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (BackColor.A == 0 && Parent is WelcomePanel panel && panel.DrawButtonBase(e.Graphics, Bounds))
            return;
        base.OnPaintBackground(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        _draw(e.Graphics, this);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle,-4,-4));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.Down) && SplitWidth > 0) { ArrowClicked?.Invoke(); return true; }
        if (keyData is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Pressed = e.Button == MouseButtons.Left;
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Pressed = false; Invalidate(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool arrow = SplitWidth > 0 && e.X >= Width - SplitWidth;
        if (Hot && ArrowHot == arrow) return;
        Hot = true;
        if (ArrowHot != arrow) { ArrowHot = arrow; ArrowChanged?.Invoke(); }
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Hot = Pressed = false;
        if (ArrowHot) { ArrowHot = false; ArrowChanged?.Invoke(); }
        Invalidate();
    }

    internal void HoverArrowForTest() => OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, Width - 8, Height/2, 0));
    internal void LeaveForTest() => OnMouseLeave(EventArgs.Empty);
}
