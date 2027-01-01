using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

internal static class UiLayout
{
    public static TableLayoutPanel PageControl(params float[] rows)
    {
        var tlp = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = Math.Max(1, rows.Length),
            Padding = new Padding(0),
            Margin = new Padding(0),
        };
        tlp.ColumnStyles.Clear();
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        tlp.RowStyles.Clear();
        for (var i = 0; i < Math.Max(1, rows.Length); i++)
        {
            var h = rows.Length > 0 ? rows[i] : -1f;
            tlp.RowStyles.Add(h < 0
                ? new RowStyle(SizeType.AutoSize)
                : new RowStyle(SizeType.Absolute, h));
        }

        return tlp;
    }

    public static TableLayoutPanel FieldRow(string? label, Control field, params Control[] trailing)
    {
        if (field is NumericUpDown spinner)
        {
            spinner.AccessibleName = label;
            field = new NumberField(spinner);
        }
        if (field is StudioChoice) field.AccessibleName = label;
        var hasLabel = !string.IsNullOrEmpty(label);
        var cols = 1 + (hasLabel ? 1 : 0) + (trailing.Length > 0 ? 1 : 0);

        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = cols,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
            Padding = new Padding(0),
        };
        row.RowStyles.Clear();
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        void FixRowHeight(object? sender, EventArgs e)
        {
            if (row.IsDisposed || row.RowStyles.Count == 0)
            {
                return;
            }

            var need = UiMetrics.RowHeight;

            void Consider(Control c)
            {
                if (c.IsDisposed)
                {
                    return;
                }

                var h = c is FieldSurface or NumberField ? c.MinimumSize.Height : Math.Max(c.Height, c.PreferredSize.Height);

                if (c is ComboBox)
                {
                    h = Math.Max(h, AppFont.LineHeight + 10);
                }

                need = Math.Max(need, h);
            }

            Consider(field);
            foreach (var t in trailing)
            {
                Consider(t);
            }

            if (need > row.RowStyles[0].Height || row.RowStyles[0].Height <= 0)
            {
                row.RowStyles[0] = new RowStyle(SizeType.Absolute, need);
                row.PerformLayout();
            }
        }

        row.ParentChanged += (_, _) => FixRowHeight(null, EventArgs.Empty);
        field.ParentChanged += (_, _) => FixRowHeight(null, EventArgs.Empty);
        foreach (var t in trailing)
        {
            t.ParentChanged += (_, _) => FixRowHeight(null, EventArgs.Empty);
        }

        row.ColumnStyles.Clear();
        var col = 0;

        if (hasLabel)
        {
            var lb = new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, UiMetrics.Gap, 0),
                MinimumSize = new Size(0, UiMetrics.RowHeight),
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(lb, col++, 0);
        }

        field.Dock = DockStyle.Fill;
        field.Margin = new Padding(0, 0, trailing.Length > 0 ? UiMetrics.Gap : 0, 0);
        if (field.Height < UiMetrics.InputHeight) field.MinimumSize = new Size(0, UiMetrics.InputHeight);
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        row.Controls.Add(field, col++, 0);

        if (trailing.Length > 0)
        {
            var flp = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            foreach (var b in trailing)
            {
                b.Margin = new Padding(UiMetrics.MinGap, 0, 0, 0);
                if (b is Button btn && btn.AutoSize == false)
                {
                    var need = TextLayout.ButtonWidth(btn.Text, btn.Font, 16);
                    if (btn.Width < need) btn.Width = need;
                    if (btn.Height < UiMetrics.ButtonHeight) btn.Height = UiMetrics.ButtonHeight;
                }

                flp.Controls.Add(b);
            }

            void FixFlowHeight(object? sender, EventArgs e)
            {
                if (flp.IsDisposed || flp.Controls.Count == 0)
                {
                    return;
                }

                var need = 0;
                foreach (Control child in flp.Controls)
                {
                    var childNeed = child is ComboBox
                        ? Math.Max(child.Height, AppFont.LineHeight + 10)
                        : Math.Max(child.Height, child.PreferredSize.Height);
                    need = Math.Max(need, childNeed);
                }

                if (need > 0 && flp.Height < need)
                {
                    flp.MinimumSize = new Size(0, need);
                    flp.Height = need;
                }
            }

            flp.ParentChanged += (_, _) => FixFlowHeight(null, EventArgs.Empty);
            foreach (var b in trailing)
            {
                b.ParentChanged += (_, _) => FixFlowHeight(null, EventArgs.Empty);
            }

            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(flp, col, 0);
        }

        return row;
    }

    public static FlowLayoutPanel ButtonRow(FlowDirection dir, params Button[] buttons)
    {
        var flp = new FlowLayoutPanel
        {
            FlowDirection = dir,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Anchor = dir == FlowDirection.RightToLeft ? AnchorStyles.Right : AnchorStyles.Left,
            Margin = new Padding(0, UiMetrics.Gap, 0, 0),
            Padding = new Padding(0),
        };

        foreach (var b in buttons)
        {
            b.AutoSize = false;
            b.Height = Math.Max(UiMetrics.ButtonHeight,36);
            b.Width = Math.Max(86,TextLayout.ButtonWidth(b.Text, b.Font, 30));
            b.Margin = new Padding(UiMetrics.MinGap, 0, UiMetrics.MinGap, 0);
            flp.Controls.Add(b);
        }

        return flp;
    }

    public static Label WrappingHint(string text, Color? color = null)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Dock = DockStyle.Top,
            ForeColor = color ?? SystemColors.GrayText,
            Font = TextLayout.DefaultFont,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
    }

    public static TableLayoutPanel Stack(params Control[] items)
    {
        var tlp = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = Math.Max(1, items.Length),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };
        tlp.ColumnStyles.Clear();
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        tlp.RowStyles.Clear();

        for (var i = 0; i < items.Length; i++)
        {
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            items[i].Dock = DockStyle.Fill;
            tlp.Controls.Add(items[i], 0, i);
        }

        return tlp;
    }

    public static GroupBox Group(string title, params Control[] items)
    {
        var gb = new GroupBox
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(UiMetrics.Pad, UiMetrics.Pad + 8, UiMetrics.Pad, UiMetrics.Pad),
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };

        var inner = Stack(items);
        inner.Dock = DockStyle.Fill;
        gb.Controls.Add(inner);

        foreach (var it in items)
        {
            it.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
        }

        return gb;
    }

    public static TabPage TabPageWith(string title, params Control[] rows)
    {
        var page = new TabPage(title)
        {
            Padding = new Padding(UiMetrics.Pad),
            AutoScroll = true,
        };

        var tlp = PageControl(rows.Select(_ => -1f).ToArray());
        tlp.Dock = DockStyle.Fill;

        tlp.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        foreach (var r in rows)
        {
            r.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
            tlp.Controls.Add(r);
        }

        page.Controls.Add(tlp);
        return page;
    }
}
