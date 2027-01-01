using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

internal static class TextLayout
{
    public static int ButtonWidth(string text, Font? font = null, int extra = 0)
    {
        var owned = font is null ? AppFont.Base : null;
        try
        {
            var f = font ?? owned!;
            var measured = TextRenderer.MeasureText(text, f);
            return measured.Width + 16 + extra;
        }
        finally
        {
            owned?.Dispose();
        }
    }

    public static int LineHeight => AppFont.LineHeight;

    public static int HeightFor(string text, Font? font = null, int minLines = 1)
    {
        var lines = text.Split('\n').Length;
        var per = font is null ? LineHeight : (int)Math.Ceiling(font.GetHeight() * 1.32f);
        return Math.Max(minLines, lines) * per;
    }

    public static Label Hint(string text, int left, int top, int width, Font? font = null, Color? color = null)
    {
        var effectiveFont = font ?? DefaultFont;
        var label = new Label
        {
            Text = text,
            Left = left,
            Top = top,
            Font = effectiveFont,
            ForeColor = color ?? SystemColors.GrayText,
            AutoSize = true,
            MaximumSize = new Size(width, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        return label;
    }

    private static Font? _defaultMaster;

    public static Font DefaultFont
    {
        get
        {
            _defaultMaster ??= new Font("Microsoft YaHei UI", 10F);
            return (Font)_defaultMaster.Clone();
        }
    }

    public static int ButtonHeight { get; } = DefaultFont.Height + 10;
    public static int ButtonHeightFor(Font font) => font.Height + 10;
    public static int InputHeight { get; } = DefaultFont.Height + 12;
    public static List<Control> FindTightInputs(Control root)
    {
        var found = new List<Control>();
        foreach (Control c in root.Controls)
        {
            if (c is TextBoxBase or ComboBox or NumericUpDown && c.ClientSize.Height < c.Font.Height)
            {
                found.Add(c);
            }

            if (c.Controls.Count > 0)
            {
                found.AddRange(FindTightInputs(c));
            }
        }

        return found;
    }

    public static void FixInputHeights(Control root)
    {
    }

    public static int LabelHeight { get; } = LabelHeightFor(DefaultFont);

    public static int LabelHeightFor(Font font)
    {
        var m = TextRenderer.MeasureText("Ag国", font, new Size(1000, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        return Math.Max(12, m.Height + 4);
    }

    public static int MeasuredLineHeight(Font font)
    {
        var m = TextRenderer.MeasureText("Ag国", font);
        return Math.Max(12, m.Height);
    }

    public static int HeightForWidth(string text, int widthPx, Font? font = null)
    {
        var f = font ?? DefaultFont;

        var measured = TextRenderer.MeasureText(
            text,
            f,
            new Size(Math.Max(1, widthPx), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);

        return Math.Max(MeasuredLineHeight(f) + 2, measured.Height + 4);
    }

    public static int LinesFor(string text, int widthPx, Font? font = null)
    {
        var per = font is null ? LineHeight : (int)Math.Ceiling(font.GetHeight() * 1.32f);

        var charPx = font is null ? 14.5f : font.Size * 1.45f;
        var used = 0f;
        var lines = 1;
        foreach (var ch in text)
        {
            if (ch == '\n')
            {
                lines++;
                used = 0;
                continue;
            }

            var w = ch > 0x2E80 ? charPx : charPx * 0.55f;
            used += w;
            if (used > widthPx)
            {
                lines++;
                used = w;
            }
        }

        return lines;
    }
}
