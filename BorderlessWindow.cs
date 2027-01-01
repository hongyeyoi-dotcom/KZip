using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KZip;

internal static class BorderlessWindow
{
    private const int WM_NCHITTEST = 0x0084;

    private const int HTCLIENT = 1;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;
    private const int HTCAPTION = 2;

    private const int EdgeDip = 6;

    private const int WM_ENTERSIZEMOVE = 0x0231;
    private const int WM_EXITSIZEMOVE = 0x0232;

    private static readonly Dictionary<Form, SnapPreview> SnapPreviews = new();

    private enum CaptionButtonKind
    {
        Minimize,
        Maximize,
        Close,
    }

    private readonly record struct CaptionButton(CaptionButtonKind Kind, Rectangle Bounds);

    private sealed class State
    {
        public Theme Theme { get; set; } = Theme.Parse("Default");
        public int TitleHeight { get; set; }
        public bool Resizable { get; init; }
        public required NcCalcHook Hook { get; init; }
        public bool Maximized { get; set; }
        public int Dpi { get; set; }
    }

    private static readonly Dictionary<Form, State> States = new();

    private static readonly Dictionary<Form, CaptionButtonKind?> Hovered = new();

    public static void Apply(Form form, Theme theme)
    {
        if(form.IsDisposed) return;
        if(States.TryGetValue(form,out var existing))
        {
            existing.Theme=theme;
            UpdateMetrics(form,existing);
            form.Invalidate();
            return;
        }

        var state = new State {
            Theme=theme,
            Resizable=form.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow,
            Hook=new NcCalcHook(form)
        };
        States.Add(form,state);
        DoubleBufferHelper.Enable(form);
        form.FormBorderStyle=FormBorderStyle.None;
        UpdateMetrics(form,state);

        void Attach()
        {
            if(form.IsDisposed || !form.IsHandleCreated) return;
            if(state.Hook.Handle!=form.Handle)
            {
                if(state.Hook.Handle!=0) state.Hook.ReleaseHandle();
                state.Hook.AssignHandle(form.Handle);
            }
            if(state.Resizable) ApplyThickFrame(form);
            UpdateMetrics(form,state);
        }

        form.HandleCreated+=(_,_)=>Attach();
        form.HandleDestroyed+=(_,_)=>{
            if(state.Hook.Handle!=0) state.Hook.ReleaseHandle();
            state.Hook.EndResize();
        };
        form.Shown+=(_,_)=>Attach();
        form.SizeChanged+=(_,_)=>{
            if(state.Maximized!=(form.WindowState==FormWindowState.Maximized))
                UpdateMetrics(form,state);
        };
        form.MouseDown+=(_,e)=>OnMouseDown(form,e,state.TitleHeight);
        form.MouseMove+=(_,e)=>OnMouseMove(form,e,state.TitleHeight);
        form.MouseLeave+=(_,_)=>OnMouseLeave(form,state.TitleHeight);
        form.MouseDoubleClick+=(_,e)=>OnDoubleClick(form,e,state.TitleHeight);
        form.Paint+=(_,e)=>{
            if(e.ClipRectangle.Top<state.TitleHeight)
                PaintTitleBar(form,e.Graphics,state.TitleHeight);
            PaintWindowBorder(form,e.Graphics);
        };
        void Cleanup()
        {
            if(!States.Remove(form)) return;
            Hovered.Remove(form);
            if(SnapPreviews.Remove(form,out var preview)) preview.Dispose();
            if(state.Hook.Handle!=0) state.Hook.ReleaseHandle();
            state.Hook.EndResize();
        }
        form.FormClosed+=(_,_)=>Cleanup();
        form.Disposed+=(_,_)=>Cleanup();
        Attach();
    }

    private static void UpdateMetrics(Form form,State state)
    {
        state.Dpi=form.DeviceDpi;
        state.Maximized=form.WindowState==FormWindowState.Maximized;
        var height=state.Theme.Window?.TitleBarHeight ?? 0;
        state.TitleHeight=height>0 ? WindowMetrics.Px(Math.Max(24,height),state.Dpi)
            : Math.Max(WindowMetrics.Px(36,state.Dpi),form.Font.Height+WindowMetrics.Px(16,state.Dpi));

        int edge=state.Resizable && !state.Maximized ? WindowMetrics.Px(EdgeDip,state.Dpi) : 0;
        var padding=new Padding(edge,state.TitleHeight,edge,edge);
        WindowChromeLayout.SetTitleHeight(form,state.TitleHeight);
        if(form.Padding!=padding) form.Padding=padding;
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd,int msg,IntPtr wParam,IntPtr lParam);

    private const int GWL_STYLE = -16;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WM_NCCALCSIZE = 0x0083;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd,int nIndex,IntPtr dwNewLong);

    private const int SWP_NOSIZE = 0x0001;
    private const int SWP_NOMOVE = 0x0002;
    private const int SWP_NOZORDER = 0x0004;
    private const int SWP_NOACTIVATE = 0x0010;
    private const int SWP_FRAMECHANGED = 0x0020;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    private static long FrameStyle(long style) =>
        (style | WS_THICKFRAME) & ~(WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);

    private static void ApplyThickFrame(Form form)
    {
        if (form.IsDisposed || !form.IsHandleCreated)
        {
            return;
        }

        try
        {
            var style = GetWindowLongPtr(form.Handle, GWL_STYLE).ToInt64();

            var want = FrameStyle(style);

            if (want == style)
            {
                return;
            }

            SetWindowLongPtr(form.Handle, GWL_STYLE, (IntPtr)want);

            SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }
        catch
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    private const int WM_GETMINMAXINFO = 0x0024;

    private sealed class NcCalcHook : NativeWindow
    {
        private const int WM_NCACTIVATE = 0x0086;

        private readonly Form _form;

        public NcCalcHook(Form form) => _form = form;

        private bool _sizing;
        internal void EndResize()
        {
            if(!_sizing) return;
            _sizing=false;
            BackdropPainter.InResizeLoop=false;
            if(_form.IsHandleCreated && !_form.IsDisposed) _form.Invalidate(true);
        }

        protected override void WndProc(ref Message m)
        {
            switch(m.Msg)
            {
                case 0x007C when m.WParam == GWL_STYLE && m.LParam != 0:
                    base.WndProc(ref m);
                    if (States.TryGetValue(_form,out var chrome) && chrome.Resizable)
                    {
                        const int styleNew = sizeof(int);
                        int proposed = Marshal.ReadInt32(m.LParam, styleNew);
                        Marshal.WriteInt32(m.LParam, styleNew, (int)FrameStyle(proposed));
                    }
                    return;
                case WM_NCCALCSIZE:
                    m.Result=0;
                    return;
                case WM_NCACTIVATE:
                    m.Result=1;
                    return;
                case WM_GETMINMAXINFO:

                    base.WndProc(ref m);
                    if(m.LParam==0 || !_form.IsHandleCreated) return;
                    var screen=Screen.FromHandle(m.HWnd);
                    var wa=screen.WorkingArea;
                    var info=Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
                    info.ptMaxPosition.X=wa.Left-screen.Bounds.Left;
                    info.ptMaxPosition.Y=wa.Top-screen.Bounds.Top;
                    info.ptMaxSize.X=wa.Width;
                    info.ptMaxSize.Y=wa.Height;
                    info.ptMinTrackSize.X=Math.Max(info.ptMinTrackSize.X,_form.MinimumSize.Width);
                    info.ptMinTrackSize.Y=Math.Max(info.ptMinTrackSize.Y,_form.MinimumSize.Height);
                    Marshal.StructureToPtr(info,m.LParam,false);
                    return;
                case 0x02E0:
                    base.WndProc(ref m);
                    if(States.TryGetValue(_form,out var state))
                    {
                        UpdateMetrics(_form,state);
                        if(state.Resizable) ApplyThickFrame(_form);
                        _form.Invalidate(true);
                    }
                    return;
                case WM_ENTERSIZEMOVE:
                    _sizing=true;
                    BackdropPainter.InResizeLoop=true;
                    break;
                case WM_EXITSIZEMOVE:
                    EndResize();
                    break;
                case WM_NCHITTEST:
                    if(_form.IsHandleCreated && !_form.IsDisposed)
                    {
                        long lp=m.LParam.ToInt64();
                        var client=_form.PointToClient(new Point((short)lp,(short)(lp>>16)));
                        m.Result=HitTest(_form,client);
                        return;
                    }
                    break;
            }
            base.WndProc(ref m);
        }
    }

    private static void OnMouseDown(Form form, MouseEventArgs e, int titleHeight)
    {
        if (e.Button != MouseButtons.Left || e.Y >= titleHeight)
        {
            return;
        }

        foreach (var b in CaptionButtons(form, titleHeight))
        {
            if (!b.Bounds.Contains(e.Location))
            {
                continue;
            }

            switch (b.Kind)
            {
                case CaptionButtonKind.Minimize:
                    form.WindowState = FormWindowState.Minimized;
                    break;
                case CaptionButtonKind.Maximize:
                    form.WindowState = form.WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    break;
                case CaptionButtonKind.Close:
                    form.Close();
                    break;
            }

            return;
        }

        ReleaseCapture();

        StartSnapTracking(form);

        SendMessage(form.Handle, 0xA1  , (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    private static void StartSnapTracking(Form form)
    {
        if (!SnapPreviews.TryGetValue(form, out var preview))
            SnapPreviews[form]=preview=new SnapPreview();

        var timer = new System.Windows.Forms.Timer { Interval = 16 };
        var lastRect = Rectangle.Empty;

        timer.Tick += (_, _) =>
        {
            if (Control.MouseButtons != MouseButtons.Left || form.IsDisposed)
            {
                timer.Stop();
                timer.Dispose();
                preview.HidePreview();
                return;
            }

            var target = ComputeSnapTarget(form);

            if (target is null)
            {
                preview.HidePreview();
                lastRect = Rectangle.Empty;
                return;
            }

            if (target.Value != lastRect)
            {
                lastRect = target.Value;
                preview.ShowAt(lastRect);
            }
        };

        timer.Start();
    }

    private static void OnMouseMove(Form form, MouseEventArgs e, int titleHeight)
    {
        CaptionButtonKind? hit = null;

        if (e.Y < titleHeight)
        {
            foreach (var b in CaptionButtons(form, titleHeight))
            {
                if (b.Bounds.Contains(e.Location))
                {
                    hit = b.Kind;
                    break;
                }
            }
        }

        Hovered.TryGetValue(form, out var prev);
        if (prev != hit)
        {
            Hovered[form] = hit;
            form.Invalidate(new Rectangle(0, 0, form.ClientSize.Width, titleHeight));
        }
    }

    private static void OnMouseLeave(Form form, int titleHeight)
    {
        if (Hovered.TryGetValue(form, out var prev) && prev is not null)
        {
            Hovered[form] = null;
            form.Invalidate(new Rectangle(0, 0, form.ClientSize.Width, titleHeight));
        }
    }

    private static void OnDoubleClick(Form form, MouseEventArgs e, int titleHeight)
    {
        if (e.Y < titleHeight && form.MaximizeBox)
        {
            form.WindowState = form.WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
        }
    }

    private static List<CaptionButton> CaptionButtons(Form form, int height)
    {
        int w=WindowMetrics.Px(46,form.DeviceDpi);
        var list = new List<CaptionButton>();
        var x = form.ClientSize.Width;

        list.Add(new CaptionButton(CaptionButtonKind.Close, new Rectangle(x - w, 0, w, height)));
        x -= w;

        if (form.MaximizeBox)
        {
            list.Add(new CaptionButton(CaptionButtonKind.Maximize, new Rectangle(x - w, 0, w, height)));
            x -= w;
        }

        if (form.MinimizeBox)
        {
            list.Add(new CaptionButton(CaptionButtonKind.Minimize, new Rectangle(x - w, 0, w, height)));
        }

        return list;
    }

    private static void PaintWindowBorder(Form form, Graphics g)
    {
        var theme = States.TryGetValue(form, out var st) ? st.Theme : Theme.Parse("Default");
        var skin = theme.ToSkin();
        var width = Math.Clamp(skin.WindowBorderWidth, 0, 6);

        if (width <= 0 || form.ClientSize.Width <= 0 || form.ClientSize.Height <= 0)
        {
            return;
        }

        g.SmoothingMode = SmoothingMode.None;

        var borderColor = skin.EffectiveWindowBorder;

        if (borderColor.A == 0)
        {
            return;
        }

        using var brush = new SolidBrush(borderColor);

        var w = form.ClientSize.Width;
        var h = form.ClientSize.Height;

        g.FillRectangle(brush, 0, 0, w, width);

        g.FillRectangle(brush, 0, h - width, w, width);

        g.FillRectangle(brush, 0, 0, width, h);

        g.FillRectangle(brush, w - width, 0, width, h);
    }

    internal static void RepaintTitleBar(Form form, Graphics g)
    {
        if (form.IsDisposed || !States.TryGetValue(form, out var st))
        {
            return;
        }

        PaintTitleBar(form, g, st.TitleHeight);
    }

    private static void PaintTitleBar(Form form, Graphics g, int height)
    {
        var theme = States.TryGetValue(form, out var st) ? st.Theme : Theme.Parse("Default");
        var skin = theme.ToSkin();
        var win = theme.Window ?? WindowStyle.Default;

        var rect = new Rectangle(0, 0, form.ClientSize.Width, height);

        var barBack = theme.TitleBarBackColor;
        var barText = theme.TitleBarTextColor;

        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var brush = new SolidBrush(barBack))
        {
            g.FillRectangle(brush, rect);
        }

        using (var pen = new Pen(skin.Border))
        {
            g.DrawLine(pen, 0, height - 1, rect.Width, height - 1);
        }

        var buttons = CaptionButtons(form, height);
        var bx = rect.Right;

        Hovered.TryGetValue(form, out var hoveredKind);

        foreach (var b in buttons)
        {
            bx -= b.Bounds.Width;
            var bRect = new Rectangle(bx, 0, b.Bounds.Width, height);

            if (hoveredKind == b.Kind)
            {
                var hoverBack = b.Kind == CaptionButtonKind.Close
                    ? theme.EffectiveCaptionCloseHover
                    : Skin.Blend(barBack, barText, 0.14f);

                using var hb = new SolidBrush(hoverBack);
                g.FillRectangle(hb, bRect);
            }

            var glyphColor = hoveredKind == b.Kind && b.Kind == CaptionButtonKind.Close
                ? Color.White
                : barText;

            DrawGlyph(g, bRect, b.Kind, glyphColor,form.DeviceDpi);
        }

        if (win.ShowTitleText)
        {
            var reserve = buttons.Sum(b => b.Bounds.Width) + 8;
            var x = WindowMetrics.Px(16,form.DeviceDpi);
            if (form is MainForm)
            {
                var side = Math.Min(WindowMetrics.Px(26,form.DeviceDpi),height-6);
                ArchiveArtwork.Mark(g, new Rectangle(x,(height-side)/2,side,side));
                x += side + 10;
            }
            var textRect = new Rectangle(x, 0, Math.Max(10, rect.Width - reserve - x), height);
            using var caption = new Font(form.Font, FontStyle.Bold);

            TextRenderer.DrawText(
                g,
                form.Text,
                caption,
                textRect,
                barText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
    }

    private static void DrawGlyph(Graphics g, Rectangle rect, CaptionButtonKind kind, Color color,int dpi)
    {
        var cx = rect.X + rect.Width / 2;
        var cy = rect.Y + rect.Height / 2;
        int s=WindowMetrics.Px(9,dpi);

        using var pen = new Pen(color, 1.2f);

        switch (kind)
        {
            case CaptionButtonKind.Minimize:
                g.DrawLine(pen, cx - s / 2f, cy, cx + s / 2f, cy);
                break;

            case CaptionButtonKind.Maximize:
                g.DrawRectangle(pen, cx - s / 2f, cy - s / 2f, s, s);
                break;

            case CaptionButtonKind.Close:
                g.DrawLine(pen, cx - s / 2f, cy - s / 2f, cx + s / 2f, cy + s / 2f);
                g.DrawLine(pen, cx + s / 2f, cy - s / 2f, cx - s / 2f, cy + s / 2f);
                break;
        }
    }

    internal static int HitTest(Form form, Point clientPoint)
    {
        var w = form.ClientSize.Width;
        var h = form.ClientSize.Height;

        if(form.WindowState!=FormWindowState.Normal ||
            States.TryGetValue(form,out var state) && !state.Resizable) return HTCLIENT;
        int edge=WindowMetrics.Px(EdgeDip,form.DeviceDpi);
        int corner=edge*2;
        int x=clientPoint.X,y=clientPoint.Y;
        if(x<0 || y<0 || x>=w || y>=h) return HTCLIENT;
        var left=x<edge;
        var right=x>=w-edge;
        var top=y<edge;
        var bottom=y>=h-edge;
        if(left || right) { top=y<corner; bottom=y>=h-corner; }
        else if(top || bottom) { left=x<corner; right=x>=w-corner; }

        return (left, top, right, bottom) switch
        {
            (true, true, _, _) => HTTOPLEFT,
            (_, true, true, _) => HTTOPRIGHT,
            (true, _, _, true) => HTBOTTOMLEFT,
            (_, _, true, true) => HTBOTTOMRIGHT,
            (true, _, _, _) => HTLEFT,
            (_, _, true, _) => HTRIGHT,
            (_, true, _, _) => HTTOP,
            (_, _, _, true) => HTBOTTOM,
            _ => HTCLIENT,
        };
    }

    private sealed class SnapPreview : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TRANSPARENT = 0x00000020;

        public SnapPreview()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(80, 120, 190);
            Opacity = 0.42;
            TopMost = true;
            Visible = false;

            var cp = CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
            CreateParamsOverride = cp;
        }

        private CreateParams? CreateParamsOverride { get; }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;

                if (CreateParamsOverride is not null)
                {
                    cp.ExStyle |= CreateParamsOverride.ExStyle;
                }
                else
                {
                    cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                }

                return cp;
            }
        }

        public void ShowAt(Rectangle screenRect)
        {
            if (screenRect.Width <= 0 || screenRect.Height <= 0)
            {
                if (Visible)
                {
                    Visible = false;
                }

                return;
            }

            Bounds = screenRect;

            if (!Visible)
            {
                Visible = true;
            }
        }

        public void HidePreview()
        {
            if (Visible)
            {
                Visible = false;
            }
        }
    }

    private static Rectangle? ComputeSnapTarget(Form form)
    {
        const int Threshold = 16;

        var screen = Screen.FromControl(form);
        var wa = screen.WorkingArea;
        var b = form.Bounds;

        var cursor = Cursor.Position;

        var atLeft = cursor.X <= wa.Left + Threshold;
        var atRight = cursor.X >= wa.Right - Threshold;
        var atTop = cursor.Y <= wa.Top + Threshold;
        var atBottom = cursor.Y >= wa.Bottom - Threshold;

        var halfW = wa.Width / 2;
        var halfH = wa.Height / 2;

        if (atLeft && atTop)
        {
            return new Rectangle(wa.Left, wa.Top, halfW, halfH);
        }

        if (atRight && atTop)
        {
            return new Rectangle(wa.Left + halfW, wa.Top, wa.Width - halfW, halfH);
        }

        if (atLeft && atBottom)
        {
            return new Rectangle(wa.Left, wa.Top + halfH, halfW, wa.Height - halfH);
        }

        if (atRight && atBottom)
        {
            return new Rectangle(wa.Left + halfW, wa.Top + halfH, wa.Width - halfW, wa.Height - halfH);
        }

        if (atLeft)
        {
            return new Rectangle(wa.Left, wa.Top, halfW, wa.Height);
        }

        if (atRight)
        {
            return new Rectangle(wa.Left + halfW, wa.Top, wa.Width - halfW, wa.Height);
        }

        if (atTop)
        {
            return wa;
        }

        return null;
    }

    internal static Rectangle? ComputeSnapTargetForTest(Form form) => ComputeSnapTarget(form);

    internal static int StateCount() => States.Count;
}
