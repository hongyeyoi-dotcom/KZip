using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

internal static class PageLayout
{
    public static TabPage Tab(string title, params Control[] rows)
    {
        var page = new TabPage(title)
        {
            Padding = new Padding(5,4,5,6),
            BackColor = SystemColors.Control,
        };

        var body = SectionSurface.Build(rows);
        body.AutoScroll=false;
        body.Dock=DockStyle.Top;
        body.AutoSize=true;
        body.AutoSizeMode=AutoSizeMode.GrowAndShrink;

        var viewport = new SectionViewport();
        viewport.Controls.Add(body);
        page.Controls.Add(viewport);
        return page;
    }

    public static TableLayoutPanel Body(params Control[] rows)
    {
        var tlp = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            AutoScroll = true,
            Margin = new Padding(0),
            Padding = new Padding(0),
        };

        tlp.ColumnStyles.Clear();
        tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        tlp.RowStyles.Clear();

        var list = rows.Where(r => r is not null).ToArray();
        for (var i = 0; i < list.Length; i++)
        {
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var row = list[i];

            row.Dock = DockStyle.None;
            row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            row.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
            if (row is Label {AutoSize:true} note)
            {
                void Wrap() => note.MaximumSize = new Size(Math.Max(220,tlp.ClientSize.Width-24),0);
                tlp.ClientSizeChanged += (_,_) => Wrap();
            }
            tlp.Controls.Add(row, 0, i);
        }

        return tlp;
    }

    public static Label Note(string text, Color? color = null)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,

            MaximumSize = new Size(int.MaxValue, 0),
            ForeColor = color ?? SystemColors.GrayText,
            Tag = color is null ? "PageNote" : null,
            Font = new Font(AppFont.Family,Math.Max(9,AppFont.Size-1)),
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
    }

    public static Label Heading(string text)
    {
        return new Label
        {
            Text = text,
            Tag = "PageHeading",
            AutoSize = true,
            Font = new Font(AppFont.Family,AppFont.Size, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, UiMetrics.Gap / 2),
        };
    }

    public static FlowLayoutPanel CheckGroup(params CheckBox[] items)
    {
        var flp = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
            Padding = new Padding(0),
        };

        foreach (var cb in items)
        {
            cb.AutoSize = true;
            cb.Margin = new Padding(0, 0, UiMetrics.Gap * 2, UiMetrics.Gap / 2);
            flp.Controls.Add(cb);
        }

        return flp;
    }

    public static TableLayoutPanel Field(string label, Control field, params Control[] trailing)
    {
        var row = UiLayout.FieldRow(label.TrimEnd('：'), field, trailing);
        if (label.Length > 0) row.ColumnStyles[0] = new ColumnStyle(SizeType.Absolute,
            Math.Max(136,TextRenderer.MeasureText(label,field.Font).Width+14));

        if (field is StudioChoice or NumericUpDown && trailing.Length == 0)
        {
            row.ColumnStyles[0] = new ColumnStyle(SizeType.Percent,48);
            row.ColumnStyles[1] = new ColumnStyle(SizeType.Percent,52);
        }
        row.Dock = DockStyle.None;
        row.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        row.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
        return row;
    }

    public static TabPage TabWithScrollingBody(
        string title, Control scrollRow, Control[] fixedRows, params Control[] beforeRows)
    {
        var page = new TabPage(title)
        {
            Padding = new Padding(UiMetrics.Pad),
            BackColor = SystemColors.Control,
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Margin = new Padding(0),
        };
        grid.ColumnStyles.Clear();
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.RowStyles.Clear();

        var row = 0;

        foreach (var b in beforeRows)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            b.Dock = DockStyle.None;
            b.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            b.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
            grid.Controls.Add(b, 0, row++);
        }

        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        scrollRow.Dock = DockStyle.Fill;
        scrollRow.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
        grid.Controls.Add(scrollRow, 0, row++);

        foreach (var f in fixedRows)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            f.Dock = DockStyle.None;
            f.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            f.Margin = new Padding(0, 0, 0, 0);
            grid.Controls.Add(f, 0, row++);
        }

        page.Controls.Add(grid);
        return page;
    }

    public static Control Spacer(int height = -1)
    {
        return new Panel
        {
            Tag = "PageSpacer",
            Height = height < 0 ? UiMetrics.Gap : height,
            Margin = new Padding(0),
        };
    }
}
