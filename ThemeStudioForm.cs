using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed partial class ThemeStudioForm : Form
{
    private readonly AppSettings _settings;

    private Theme _draft;
    private FlatTabControl _tabs = null!;

    private void ReloadEditors()
    {
        _colorButtons.Clear();
        _backdropKind = _cornerRadiusMode = null;
        _borderless = null;
        _titleBarHeight = _windowBorderWidth = null;
        _tabs.ResetPages(1,7);
        SkinHooks.Attach(this,Theme.Parse(_settings.Theme));
        RefreshPreview();
    }

    public string? Chosen { get; private set; }

    public ThemeStudioForm(AppSettings settings)
    {
        _settings = settings;
        _draft = Theme.Parse(settings.Theme);
        new Shell(this).Assemble(this);
    }

    internal Button? FindButtonLike(string text)
    {
        for (int i=1;i<=7;i++) _tabs.EnsurePage(i);
        foreach (var c in AllControls(this))
        {
            if (c is Button b && b.Text.Contains(text, StringComparison.Ordinal))
            {
                return b;
            }
        }

        return null;
    }

    internal ComboBox? FindComboLike(string labelText)
    {
        for (int i=1;i<=7;i++) _tabs.EnsurePage(i);
        foreach (var c in AllControls(this))
        {
            if (c is ComboBox cb && NearestLabel(c) is { } lb
                && lb.Contains(labelText, StringComparison.Ordinal))
            {
                return cb;
            }
        }

        return null;
    }

    internal NumericUpDown? FindNumericLike(string labelText)
    {
        for (int i=1;i<=7;i++) _tabs.EnsurePage(i);
        foreach (var c in AllControls(this))
        {
            if (c is NumericUpDown n && NearestLabel(n) is { } lb
                && lb.Contains(labelText, StringComparison.Ordinal))
            {
                return n;
            }
        }

        return null;
    }

    private static string? NearestLabel(Control control)
    {
        if (control is NumericUpDown && control.AccessibleName is string name) return name;
        if (control.Parent is not TableLayoutPanel tlp)
        {
            return null;
        }

        string? best = null;
        var bestX = int.MinValue;

        foreach (Control sibling in tlp.Controls)
        {
            if (sibling is not Label lb || sibling == control)
            {
                continue;
            }

            if (lb.Left < control.Left && lb.Left > bestX)
            {
                bestX = lb.Left;
                best = lb.Text;
            }
        }

        return best;
    }

    private static System.Collections.Generic.IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (var nested in AllControls(c))
            {
                yield return nested;
            }
        }
    }

    private sealed class Shell : FormShell
    {
        private readonly ThemeStudioForm _owner;

        public Shell(ThemeStudioForm owner) => _owner = owner;

        protected override string Title => "皮肤管理器";

        protected override Size? MinSize => new Size(874, 630);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            var tabs = o._tabs = new FlatTabControl
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };

            tabs.AddPage(o.BuildThemeTab());
            tabs.AddDeferred("配色",o.BuildPaletteTab);
            tabs.AddDeferred("按钮",o.BuildButtonTab);
            tabs.AddDeferred("工具栏",o.BuildToolbarTab);
            tabs.AddDeferred("壁纸",o.BuildWallpaperTab);
            tabs.AddDeferred("透明度",o.BuildOpacityTab);
            tabs.AddDeferred("动画",o.BuildAnimationTab);
            tabs.AddDeferred("图层",o.BuildLayerTab);
            tabs.AddDeferred("字体",o.BuildFontTab);

            o._preview = new SkinPreviewPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };

            o._status.AutoSize = true;
            o._status.MaximumSize = new Size(int.MaxValue, 0);
            o._status.ForeColor = SystemColors.GrayText;

            var apply = new Button { Text = "应用" };
            var save = new Button { Text = "保存为新主题..." };
            var import = new Button { Text = "导入..." };
            var close = new Button { Text = "关闭", DialogResult = DialogResult.Cancel };

            save.Click += (_, _) => o.SaveAs();
            import.Click += (_, _) => o.ImportTheme();
            apply.Click += (_, _) => o.ApplyDraft();

            o.AcceptButton = apply;
            o.CancelButton = close;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            root.ColumnStyles.Clear();
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Clear();
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 122f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0),
            };
            bottom.Padding = new Padding(16,5,16,10);
            bottom.ColumnStyles.Clear();
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottom.RowStyles.Clear();
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.Controls.Add(
                UiLayout.ButtonRow(FlowDirection.RightToLeft, close, apply, save, import), 0, 0);
            bottom.Controls.Add(o._status, 0, 1);

            tabs.Dock = DockStyle.Fill;
            tabs.Margin = new Padding(0, 0, 0, UiMetrics.Gap);

            root.Controls.Add(tabs, 0, 0);
            o._preview.Margin = new Padding(16,0,16,6);
            root.Controls.Add(o._preview, 0, 1);
            root.Controls.Add(bottom, 0, 2);

            return new Control[] { root };
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
            DialogKit.Fit(form,1050,808);
            _owner.RefreshPreview();
        }
    }
}
