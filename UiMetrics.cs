using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

internal static class UiMetrics
{
    public static int Gap => AppFont.Gap;

    public static int MinGap => AppFont.MinGap;

    public static int Pad => AppFont.Pad;

    public static int RowHeight => AppFont.RowHeight;

    public static int InputHeight => AppFont.InputHeight;

    public static int ButtonHeight => AppFont.ButtonHeight;

    public static int LineHeight => AppFont.LineHeight;

    public static int ComboMinWidth(string longestItem) =>
        TextRenderer.MeasureText(longestItem, AppFont.Base, new Size(4000, 100)).Width + 24;

    public static int NumberMinWidth(decimal max) =>
        TextRenderer.MeasureText(max.ToString("0"), AppFont.Base, new Size(4000, 100)).Width + 22;

    public static int LabelWidth(string text) =>
        TextRenderer.MeasureText(text, AppFont.Base, new Size(4000, 100)).Width + 4;

    public static int ButtonWidth(string text, int extra = 20) =>
        TextLayout.ButtonWidth(text, AppFont.Base, extra);
}
