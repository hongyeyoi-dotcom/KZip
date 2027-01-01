using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KZip;

internal static class TabSkin
{
    public static void Apply(Control root, Skin skin)
    {
        Apply(root, skin, skin.Button ?? ButtonStyle.Default);
    }

    public static void Apply(Control root, Skin skin, ButtonStyle buttonStyle)
    {
        Walk(root, c =>
        {
            if (c is TabControl tabs)
            {
                if (tabs.Tag as string == FlatTabControl.HostTag)
                {
                    return;
                }

                Apply(tabs, skin, buttonStyle);
            }
            else if (c is FlatTabControl flat)
            {
                flat.ApplyStyle(skin, buttonStyle);
            }
        });
    }

    public static void Apply(TabControl tabs, Skin skin, ButtonStyle buttonStyle)
    {
        if (buttonStyle.Radius == RadiusMode.Square)
        {
            DisableNativeTheme(tabs);
        }

        if (tabs.Tag is TabSkinState existing)
        {
            existing.Skin = skin;
            existing.Style = buttonStyle;
            ApplyPageColors(tabs, skin);
            RecalcItemSize(tabs, buttonStyle);
            tabs.Invalidate();
            return;
        }

        var state = new TabSkinState { Skin = skin, Style = buttonStyle };
        tabs.Tag = state;

        tabs.DrawMode = TabDrawMode.OwnerDrawFixed;

        tabs.Appearance = TabAppearance.FlatButtons;

        tabs.Multiline = false;
        tabs.SizeMode = TabSizeMode.Fixed;
        tabs.Padding = new Point(0, 0);
        tabs.SizeMode = TabSizeMode.Normal;

        RecalcItemSize(tabs, buttonStyle);
        tabs.Padding = new Point(Math.Max(10, AppFont.FullWidthChar * 1), 4);

        tabs.DrawItem += (_, e) =>
        {
            var st = state.Style;
            var page = tabs.TabPages[e.Index];
            var selected = e.Index == tabs.SelectedIndex;

            DrawTab(e.Graphics, e.Bounds, page.Text, tabs.Font, selected, state.Skin, st);
        };

        if (tabs.IsHandleCreated)
        {
            HookEraseBackground(tabs, state);
        }
        else
        {
            tabs.HandleCreated += (_, _) => HookEraseBackground(tabs, state);
        }

        ApplyPageColors(tabs, skin);
    }

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? pszSubAppName, string? pszSubIdList);

    private static void DisableNativeTheme(Control control)
    {
        if (!control.IsHandleCreated)
        {
            control.HandleCreated += (_, _) => DisableNativeTheme(control);
            return;
        }

        try
        {
            SetWindowTheme(control.Handle, string.Empty, string.Empty);
            control.Invalidate();
        }
        catch
        {
        }
    }

    private static void HookEraseBackground(TabControl tabs, TabSkinState state)
    {
        if (tabs.Tag is TabSkinState { EraseHooked: true })
        {
            return;
        }

        state.EraseHooked = true;

        var hook = new EraseHook(tabs, state);
        hook.AssignHandle(tabs.Handle);

        tabs.Disposed += (_, _) => hook.ReleaseHandle();
    }

    private sealed class EraseHook : NativeWindow
    {
        private const int WM_ERASEBKGND = 0x0014;

        private readonly TabControl _tabs;
        private readonly TabSkinState _state;

        public EraseHook(TabControl tabs, TabSkinState state)
        {
            _tabs = tabs;
            _state = state;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg != WM_ERASEBKGND || _tabs.IsDisposed)
            {
                base.WndProc(ref m);
                return;
            }

            try
            {
                var st = _state.Skin;
                var barH = Math.Max(24, _tabs.ItemSize.Height + _tabs.Padding.Y);

                var barBack = IsDark(st.Back)
                    ? Skin.Blend(st.Back, Color.Black, 0.28f)
                    : Skin.Blend(st.Back, Color.Black, 0.09f);

                using var g = Graphics.FromHdc(m.WParam);

                using (var brush = new SolidBrush(barBack))
                {
                    g.FillRectangle(brush, new Rectangle(0, 0, _tabs.Width, barH));
                }

                using (var pen = new Pen(st.Border))
                {
                    g.DrawLine(pen, 0, barH - 1, _tabs.Width, barH - 1);
                }

                m.Result = (IntPtr)1;
            }
            catch
            {
                base.WndProc(ref m);
            }
        }
    }

    private static void RecalcItemSize(TabControl tabs, ButtonStyle style)
    {
        var padV = style.Spacing switch
        {
            <= 0 => 6,
            1 => 9,
            2 => 12,
            _ => 15,
        };

        var h = Math.Max(24, AppFont.LineHeight + padV);
        tabs.ItemSize = new Size(0, h);
        tabs.SizeMode = TabSizeMode.Normal;
    }

    private static void DrawTab(
        Graphics g, Rectangle rect, string text, Font font,
        bool selected, Skin skin, ButtonStyle style)
    {
        var material = style.ResolveMaterial();

        var flatModeEarly = style.Radius == RadiusMode.Square;

        Color baseFill;

        if (flatModeEarly)
        {
            baseFill = selected
                ? skin.Surface
                : Skin.Blend(skin.Back, skin.Surface, 0.35f);
        }
        else
        {
            baseFill = selected
                ? skin.Back
                : IsDark(skin.Back)
                    ? Skin.Blend(skin.Back, Color.Black, 0.28f)
                    : Skin.Blend(skin.Back, Color.Black, 0.09f);
        }

        var fore = selected
            ? skin.Text
            : (style.Radius == RadiusMode.Square
                ? Skin.Blend(skin.Muted, skin.Text, 0.45f)
                : skin.Muted);

        var flatMode = style.Radius == RadiusMode.Square;

        var radius = style.ResolveRadius(rect.Height);

        if (radius > 0)
        {
            radius = Math.Min(radius, rect.Height / 2);
            radius = Math.Min(radius, Math.Max(1, rect.Width / 4));
        }
        else
        {
            radius = 0;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var path = TopRoundedRect(rect, radius))
        {
            switch (material.Fill)
            {
                case FillLayer.Gradient:
                {
                    var top = Skin.Blend(baseFill, Color.White, 0.15f);
                    using var brush = new LinearGradientBrush(
                        rect, top, baseFill, LinearGradientMode.Vertical);
                    g.FillPath(brush, path);
                    break;
                }

                case FillLayer.Outline:
                {
                    using var back = new SolidBrush(skin.Back);
                    g.FillPath(back, path);
                    break;
                }

                case FillLayer.Glass:
                {
                    var alpha = (int)Math.Round(
                        255 * Math.Clamp(material.TintAlpha, 0, 100) / 100.0);

                    using (var tint = new SolidBrush(Color.FromArgb(alpha, baseFill)))
                    {
                        g.FillPath(tint, path);
                    }

                    break;
                }

                default:
                {
                    using var brush = new SolidBrush(baseFill);
                    g.FillPath(brush, path);
                    break;
                }
            }

            if (material.InnerGlow && material.Fill == FillLayer.Glass)
            {
                var saved = g.Save();
                g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);

                using (var glow = new Pen(Color.FromArgb(60, Color.White), 1.6f))
                {
                    var inner = new Rectangle(rect.X + 1, rect.Y + 1,
                        Math.Max(1, rect.Width - 2), Math.Max(1, rect.Height - 2));
                    using var innerPath = TopRoundedRect(inner, Math.Max(0, radius - 1));
                    g.DrawPath(glow, innerPath);
                }

                g.Restore(saved);
            }

            if (!flatMode && material.Rim != RimLayer.None)
            {
                var rimColor = material.Rim == RimLayer.Specular
                    ? Skin.Blend(skin.Border, Color.White, selected ? 0.35f : 0.1f)
                    : skin.Border;

                using var pen = new Pen(rimColor, 1f);
                g.DrawPath(pen, path);
            }
        }

        if (selected)
        {
            using var accent = new SolidBrush(skin.Accent);
            var barH = Math.Max(2, style.BorderWidth + 1);
            g.FillRectangle(accent, new Rectangle(rect.X, rect.Bottom - barH, rect.Width, barH));
        }
        else if (!flatMode)
        {
            using var line = new Pen(skin.Border);
            g.DrawLine(line, rect.X, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        var textRect = new Rectangle(
            rect.X + style.HorizontalPadding / 2,
            rect.Y,
            Math.Max(1, rect.Width - style.HorizontalPadding),
            rect.Height);

        TextRenderer.DrawText(
            g,
            text,
            font,
            textRect,
            fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath TopRoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();

        if (radius <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        var d = radius * 2;

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Y + d / 2, rect.Right, rect.Bottom);
        path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
        path.AddLine(rect.X, rect.Bottom, rect.X, rect.Y + d / 2);
        path.CloseFigure();

        return path;
    }

    private static void ApplyPageColors(TabControl tabs, Skin skin)
    {
        foreach (TabPage page in tabs.TabPages)
        {
            page.BackColor = skin.Back;
            page.ForeColor = skin.Text;
        }
    }

    private static bool IsDark(Color c) => c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128;

    private sealed class TabSkinState
    {
        public Skin Skin { get; set; } = Skin.Parse("Default");

        public ButtonStyle Style { get; set; } = ButtonStyle.Default;

        public bool EraseHooked { get; set; }
    }

    private static void Walk(Control root, Action<Control> visit)
    {
        foreach (Control child in root.Controls)
        {
            visit(child);
            Walk(child, visit);
        }
    }
}
