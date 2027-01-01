using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

internal sealed class ColorSwatch : Panel
{
    public ColorSwatch(Color color)
    {
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable,true);
        AccessibleRole = AccessibleRole.PushButton;
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = color;
        Width = 268;
        Height = UiMetrics.InputHeight + 4;
        Margin = new Padding(0,0,8,4);
        GotFocus += (_,_) => Invalidate();
        LostFocus += (_,_) => Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.SuppressKeyPress = true;
            OnClick(EventArgs.Empty);
        }
        else base.OnKeyDown(e);
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        AccessibleDescription=$"#{BackColor.R:X2}{BackColor.G:X2}{BackColor.B:X2}";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var bg = Parent?.BackColor ?? Color.White;
        g.Clear(bg);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using var mono = new Font("Consolas", Font.SizeInPoints);
        var value = $"#{BackColor.R:X2}{BackColor.G:X2}{BackColor.B:X2}";

        int hex = TextRenderer.MeasureText(g,value,mono,new Size(int.MaxValue,int.MaxValue),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + 6;
        int chip = Math.Clamp((Width-hex)/3,30,74);
        int left = Math.Max(1,Width-hex-chip-18);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(1,0,Math.Max(1,left-5),Height),ForeColor,flags);
        ArchiveArtwork.Tile(g,new(left,2,chip,Height-5),8,BackColor,Skin.Blend(bg,ForeColor,.24f));
        TextRenderer.DrawText(g,value,mono,new Rectangle(left+chip+9,0,hex,Height),ForeColor,flags);
        if (Focused) ControlPaint.DrawFocusRectangle(g,ClientRectangle);
    }
}
