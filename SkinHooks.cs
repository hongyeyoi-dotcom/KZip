using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

internal static class SkinExclusions
{
    public static bool IsExcluded(Control control) =>
        control is ProgressBar

        || control is ColorSwatch;

    public static IReadOnlyList<string> ExcludedNames(Control root)
    {
        var list = new List<string>();
        Walk(root, c =>
        {
            if (IsExcluded(c))
            {
                list.Add(c.Name.Length > 0 ? c.Name : c.GetType().Name);
            }
        });
        return list;
    }

    internal static void Walk(Control root, Action<Control> visit)
    {
        foreach (Control child in root.Controls)
        {
            visit(child);
            Walk(child, visit);
        }
    }
}

internal static class SkinHooks
{
    private sealed class Host
    {
        public Host(Skin skin) => Skin = skin;
        public Skin Skin { get; set; }

        public Theme? Theme { get; set; }

        public readonly HashSet<Control> Bound = new();
    }

    private const string HostKey = "KZip.SkinHooks.Host";

    public static void Attach(Form form, Skin skin)
        => Attach(form, Theme.FromSkin(skin));

    public static void Attach(Form form, Theme theme)
    {
        if (form.IsDisposed) return;

        var skin = theme.ToSkin();
        var previous = form.Tag as Host;
        if(previous==null)
        {
            if (form.AutoScaleMode is AutoScaleMode.None or AutoScaleMode.Inherit)
            {
                form.AutoScaleMode=AutoScaleMode.Dpi;
                form.AutoScaleDimensions=new SizeF(form.DeviceDpi,form.DeviceDpi);
            }
            form.Icon=ArchiveArtwork.WindowIcon;
        }
        var host = previous ?? new Host(skin);
        host.Bound.RemoveWhere(c => c.IsDisposed);
        host.Skin = skin;
        host.Theme = theme;
        form.Tag = host;

        Walk(form, c => Bind(c, host));
        if (previous is null) form.ControlAdded += (_, e) => { if (e.Control != null) BindTree(e.Control, host); };

        ApplyColors(form, skin);

        MaterialRenderer.ClearCache();

        TabSkin.Apply(form, skin, skin.Button ?? ButtonStyle.Default);

        ScrollBarTheme.Apply(form,skin.Accent,skin.Muted);

        if (previous == null)
        {
            form.HandleCreated += (_,_) => ApplyChrome(form,host);
            form.Shown += (_,_) => ApplyChrome(form,host);
        }
        ApplyChrome(form,host);

        var winStyle = theme.Window ?? WindowStyle.Default;
        if (winStyle.Borderless || WindowChromeLayout.GetTitleHeight(form) > 0)
        {
            BorderlessWindow.Apply(form, theme);
        }

        AttachBackdrop(form, theme);
    }

    private static bool IsDarkColor(Color c) => c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128;

    private static void AttachBackdrop(Form form, Theme theme)
    {
        form.Paint -= PaintBackdrop;
        var needsCustomPaint = (theme.Wallpaper is { IsUsable: true, Opacity: > 0 })
                               || theme.Opacity < 100
                               || theme.TintStrength > 0;

        if (!needsCustomPaint)
        {
            form.BackColor = theme.Back;
            return;
        }

        DoubleBufferHelper.Enable(form);

        form.Paint += PaintBackdrop;
    }

    private static void PaintBackdrop(object? sender, PaintEventArgs e)
    {
        if (sender is not Form form || form.Tag is not Host { Theme: { } theme }) return;
        BackdropPainter.Paint(e.Graphics, form, theme);
        BorderlessWindow.RepaintTitleBar(form, e.Graphics);
    }

    private static void ApplyChrome(Form form, Host host)
    {
        if (!form.IsHandleCreated || form.IsDisposed || host.Theme is not { } theme) return;
        WindowChrome.Apply(form,host.Skin,IsDarkColor(host.Skin.Back),theme.Window);
        WindowChrome.ApplyBackdrop(form,theme.Backdrop ?? BackdropKind.None);
    }

    internal static void AttachPage(TabPage page)
    {
        if (page.FindForm()?.Tag is not Host host) return;
        var layouts = new List<Control>();
        Walk(page,c => {
            if (!c.HasChildren) return;
            c.SuspendLayout();
            layouts.Add(c);
        });
        try
        {
            BindTree(page,host);
            ApplyColors(page,host.Skin);
            ScrollBarTheme.Apply(page,host.Skin.Accent,host.Skin.Muted);
        }
        finally
        {
            for (int i=layouts.Count-1;i>=0;i--) layouts[i].ResumeLayout(false);
        }
    }

    private static void BindTree(Control root, Host host)
    {
        Bind(root, host);
        Walk(root, c => Bind(c, host));
    }

    private static void Bind(Control control, Host host)
    {
        if (!host.Bound.Add(control)) return;

        if (SkinExclusions.IsExcluded(control)) return;

        if (control is CheckBox { Tag:"Extension" } option)
            SecondaryControls.Extension(option,()=>host.Skin);
        else if (control is CheckBox box && box.FindForm() is SettingsForm or ThemeStudioForm or CreateArchiveForm or PromptForm
            && (box.Parent is not FlowLayoutPanel || box.FindForm() is CreateArchiveForm))
            DialogKit.BindToggle(box, () => host.Skin);
        if (control is ListView details && details.FindForm() is CreateArchiveForm or PasswordManagerForm)
            SecondaryControls.Details(details,()=>host.Skin);
        if (control is ListBox schemes && schemes.FindForm() is SkinManagerForm)
            SecondaryControls.SchemeList(schemes,()=>host.Skin);
        if (control is TextBoxBase input && input.FindForm() is MainForm or SettingsForm or ThemeStudioForm
            or CreateArchiveForm or PromptForm or TextPreviewForm or NoticeForm or RepairForm or CommentForm
            or SfxWizardForm or ArchiveInfoForm or MergeVolumesForm or ExtractDestinationForm)
            SecondaryControls.TextCommands(input,()=>host.Skin);
        if (control is ComboBox combo) combo.FlatStyle = FlatStyle.Flat;
        if (control is Button button)
        {
            BindButton(button, host);
        }
    }

    private static void BindButton(Button button, Host host)
    {
        var state = new ButtonState();
        button.Tag = button.Tag is ButtonState ? button.Tag : state;
        state.Owner = button;

        button.Cursor = Cursors.Hand;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.UseVisualStyleBackColor = false;

        button.MouseEnter += (_, _) =>
        {
            state.Hover = true;
            StartFade(button, state, host, to: 1f);
        };

        button.MouseLeave += (_, _) =>
        {
            state.Hover = false;
            state.Press = false;
            StartFade(button, state, host, to: 0f);
        };

        button.MouseDown += (_, _) => { state.Press = true; button.Invalidate(); };
        button.MouseUp += (_, _) => { state.Press = false; button.Invalidate(); };
        button.EnabledChanged += (_, _) => button.Invalidate();

        button.Paint += (_, e) => PaintButton(button, state, host.Skin, e.Graphics);

        button.Disposed += (_, _) => StopFade(state);
    }

    private static void StartFade(Button button, ButtonState state, Host host, float to)
    {
        var level = host.Theme?.AnimationLevel ?? 0;

        if (level <= 0)
        {
            state.Fade = to;
            button.Invalidate();
            return;
        }

        state.TargetFade = to;

        if (state.Animating)
        {
            return;
        }

        state.Animating = true;

        var step = level switch
        {
            1 => 0.34f,
            2 => 0.5f,
            _ => 1f,
        };

        var timer = new System.Windows.Forms.Timer { Interval = 16 };
        state.Timer = timer;

        timer.Tick += (_, _) =>
        {
            if (button.IsDisposed)
            {
                StopFade(state);
                return;
            }

            var diff = state.TargetFade - state.Fade;
            if (Math.Abs(diff) <= step)
            {
                state.Fade = state.TargetFade;
                StopFade(state);
            }
            else
            {
                state.Fade += Math.Sign(diff) * step;
            }

            button.Invalidate();
        };

        timer.Start();
    }

    private static void StopFade(ButtonState state)
    {
        state.Animating = false;
        if (state.Timer is not null)
        {
            state.Timer.Stop();
            state.Timer.Dispose();
            state.Timer = null;
        }
    }

    private sealed class ButtonState
    {
        public Button? Owner;
        public bool Hover;
        public bool Press;

        public float Fade;

        public bool Animating;

        public float TargetFade;

        public System.Windows.Forms.Timer? Timer;
    }

    private static void PaintButton(Button button, ButtonState state, Skin skin, Graphics g)
    {
        var style = skin.Button ?? ButtonStyle.Default;
        var rect = new Rectangle(0, 0, button.Width, button.Height);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        var primary = button.FindForm()?.AcceptButton == button || (button.FindForm()?.AcceptButton == null && button.DialogResult is DialogResult.OK or DialogResult.Yes)
                      || button.Text is "确定" or "开始" or "开始压缩" or "暂停" or "继续" or "开始修复" or "开始恢复" or "保存";

        var baseFill = primary ? skin.Accent : skin.Surface;
        var baseText = primary ? skin.OnAccent : skin.Text;
        if (!button.Enabled)
        {
            baseFill = Skin.Blend(baseFill, skin.Back, 0.55f);
            baseText = skin.Muted;
        }
        else if (state.Press)
        {
            baseFill = Skin.Blend(baseFill, baseText, 0.18f);
        }
        else if (state.Hover || state.Fade > 0)
        {
            var k = state.Fade > 0 ? state.Fade : (state.Hover ? 1f : 0f);
            if (k > 0)
            {
                baseFill = Skin.Blend(baseFill, primary ? skin.OnAccent : skin.Accent, 0.16f * k);
            }
        }

        var parentBg = button.Parent?.BackColor ?? skin.Back;
        using (var erase = new SolidBrush(parentBg))
        {
            g.FillRectangle(erase, rect);
        }

        var material = style.ResolveMaterial();
        var radius = Math.Min(
            style.ResolveRadius(button.Height),
            Math.Min(rect.Width, rect.Height) / 2);

        var borderColor = primary ? Skin.Blend(skin.Accent, skin.Text, 0.3f) : skin.Border;

        MaterialRenderer.PaintBackground(
            g,
            rect,
            radius,
            material,
            baseFill,
            baseText,
            borderColor,
            parentBg,
            primary,
            state.Press,
            button.Focused,

            button);

        var textRect = new Rectangle(
            rect.X + style.HorizontalPadding / 2,
            rect.Y,
            Math.Max(1, rect.Width - style.HorizontalPadding),
            rect.Height);

        TextRenderer.DrawText(
            g,
            button.Text,
            button.Font,
            textRect,
            baseText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis);
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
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
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void ApplyColors(Control root, Skin skin)
    {
        root.BackColor = skin.Back;
        root.ForeColor = skin.Text;

        Walk(root, c =>
        {
            if (SkinExclusions.IsExcluded(c)) return;
            PaintColor(c, skin);
        });
    }

    private static void PaintColor(Control control, Skin skin)
    {
        static bool InPage(Control c)
        {
            for (var parent=c.Parent; parent!=null; parent=parent.Parent)
                if (parent is SectionSurface) return true;
                else if (parent is TabPage page) return !page.Controls.OfType<SectionViewport>().Any() && page.Text != "文件关联";
            return false;
        }
        switch (control)
        {
            case ActivityRail rail:
                rail.Accent=skin.Accent;
                rail.Track=Skin.Blend(skin.Back,skin.Muted,.18f);
                break;
            case SectionViewport viewport:
                viewport.BackColor=skin.Back;
                break;
            case SectionStack stack:
                stack.BackColor = skin.Back;
                break;
            case SectionSurface card:
                card.Palette = skin;
                card.BackColor = skin.Surface;
                break;
            case SectionHeading heading:
                heading.Palette = skin;
                break;
            case StudioSlider slider:
                slider.Palette=skin;
                break;
            case StudioChoice choice:
                choice.Palette = skin;
                choice.BackColor = skin.Input;
                choice.ForeColor = skin.Text;
                break;
            case NumberField number:
                number.Palette = skin;
                number.BackColor = skin.Input;
                break;
            case Panel clip when clip.Parent is NumberField:
                clip.BackColor = skin.Input;
                break;
            case TransferMeter meter:
                meter.Palette = skin;
                break;
            case DialogIntro intro:
                intro.Palette = skin;
                intro.BackColor = skin.Back;
                break;
            case FieldSurface surface:
                surface.Palette = skin;
                surface.BackColor = skin.Input;
                break;
            case Button button:

                button.ForeColor = skin.Text;
                break;

            case TextBoxBase input when input.ContextMenuStrip?.Renderer is ArchiveChrome:
                new ArchiveChrome(skin).StyleCommands(input.ContextMenuStrip);
                input.BackColor = skin.Input;
                input.ForeColor = skin.Text;
                break;
            case TextBoxBase:
            case ComboBox:
            case NumericUpDown:
                control.BackColor = skin.Input;
                control.ForeColor = skin.Text;
                break;

            case ListBox:
            case ListView:
            case TreeView:
                control.BackColor = skin.Surface;
                control.ForeColor = skin.Text;
                break;

            case Label label:
                label.ForeColor = label.Tag is "PageNote" || label.ForeColor == SystemColors.GrayText || label.ForeColor == Color.DimGray
                    ? skin.Muted : skin.Text;
                break;

            case CheckBox or RadioButton:
                control.ForeColor = skin.Text;
                break;

            case GroupBox:
                control.ForeColor = skin.Text;
                break;

            case Panel or TableLayoutPanel or FlowLayoutPanel or SplitContainer:
                control.BackColor = control.Parent is FieldSurface ? skin.Input : InPage(control) ? skin.Surface : skin.Back;
                break;
        }
    }

    private static void Walk(Control root, Action<Control> visit) => SkinExclusions.Walk(root, visit);
}
