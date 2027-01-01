using System.Drawing.Drawing2D;

namespace KZip;

internal static class DialogKit
{
    internal static TableLayoutPanel Stack(int flexible, params Control[] children)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(22,17,22,16), Margin = Padding.Empty,
            ColumnCount = 1, RowCount = children.Length, AutoScroll = true,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for (int i = 0; i < children.Length; i++)
        {
            var child = children[i];
            layout.RowStyles.Add(i == flexible ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
            if (i == flexible || child is not (Label or CheckBox or Button)) child.Dock = DockStyle.Fill;
            else child.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            child.Margin = new Padding(0,0,0,i == children.Length-1 ? 0 : 12);
            layout.Controls.Add(child,0,i);
        }
        return layout;
    }

    internal static Control Intro(string icon,string title,string description) => new DialogIntro(icon,title,description);
    internal static Control Input(TextBox text)
    {
        var frame = Frame(text);
        frame.Margin = text.Margin;
        text.Margin = Padding.Empty;
        frame.Padding = new Padding(10,6,10,5);
        frame.Height = Math.Max(36,AppFont.LineHeight + 13);
        frame.MinimumSize = frame.MaximumSize = new Size(0,frame.Height);
        return frame;
    }

    internal static Control Frame(Control child)
    {
        var frame = new FieldSurface { Dock = DockStyle.Fill, Padding = new Padding(13,10,13,10) };
        if (child is TextBoxBase input) input.BorderStyle = BorderStyle.None;
        if (child is ListView list) list.BorderStyle = BorderStyle.None;
        child.Dock = DockStyle.Fill;
        child.Enter += (_,_) => frame.Invalidate();
        child.Leave += (_,_) => frame.Invalidate();
        frame.Controls.Add(child);
        return frame;
    }

    internal static void Fit(Form form, int width, int height)
    {
        Size screen = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        form.ClientSize = new Size(Math.Min(width,Math.Max(360,screen.Width-42)),
            Math.Min(height,Math.Max(280,screen.Height-54)));
    }

    internal static void BindToggle(CheckBox box, Func<Skin> palette) =>
        SharedVisuals.Toggle(box,() =>
        {
            var skin=palette();
            return (skin.Accent,skin.Text,skin.Muted);
        },box.Parent is SectionSurface);
}

internal sealed class FieldSurface : Panel
{
    internal Skin Palette = Skin.BuiltIn[0];
    public FieldSurface() { DoubleBuffered = true; ResizeRedraw = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Palette.Back);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        ArchiveArtwork.Tile(e.Graphics,new(1,1,Width-3,Height-3),9,Palette.Input, ContainsFocus ? Palette.Accent : Palette.Border);
    }
}

internal sealed class DialogIntro : Control
{
    private readonly string _icon;
    private readonly string _summary;
    internal Skin Palette = Skin.BuiltIn[0];
    internal DialogIntro(string icon,string title,string summary)
    {
        _icon = icon;
        _summary = summary;
        Text = title;
        AccessibleName = title + " " + summary;
        Height = Math.Max(62,AppFont.LineHeight*2+14);
        TabStop = false;
        DoubleBuffered = ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var skin = Palette;
        var top = Height/2-23;
        ArchiveArtwork.Tile(g,new(0,top,46,46),13,Skin.Blend(skin.Surface,skin.Accent,.13f));
        using var glyph = new Font("Segoe MDL2 Assets",22,GraphicsUnit.Pixel);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        if (_icon.Length == 0) ArchiveArtwork.Mark(g,new Rectangle(0,top,46,46));
        else TextRenderer.DrawText(g,_icon,glyph,new Rectangle(0,top,46,46),skin.Accent,flags|TextFormatFlags.HorizontalCenter);
        using var title = new Font(Font.FontFamily,19,FontStyle.Bold,GraphicsUnit.Pixel);
        using var small = new Font(Font.FontFamily,14,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,Text,title,new Rectangle(58,top-5,Width-59,30),skin.Text,flags);
        TextRenderer.DrawText(g,_summary,small,new Rectangle(58,top+25,Width-59,24),skin.Muted,flags);
    }
}

internal sealed class TransferMeter : Control
{
    internal Skin Palette = Skin.BuiltIn[0];
    internal int Maximum => 1000;
    private int _value;
    private bool _indeterminate;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Indeterminate
    {
        get => _indeterminate;
        set
        {
            if(_indeterminate==value) return;
            _indeterminate=value;
            AccessibleDescription=value ? "正在处理" : $"{Value/10d:0.0}%";
            Invalidate();
        }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = Math.Clamp(value,0,Maximum);
            if(!Indeterminate) AccessibleDescription = $"{_value / 10.0:0.0}%";
            Invalidate();
        }
    }
    public TransferMeter()
    {
        TabStop = false;
        DoubleBuffered = ResizeRedraw = true;
        AccessibleRole = AccessibleRole.ProgressBar;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Palette.Back);
        var rect = new Rectangle(0,0,Width-1,Height-1);
        ArchiveArtwork.Tile(g,rect,rect.Height/2f,Skin.Blend(Palette.Back,Palette.Muted,.18f));
        if(Indeterminate)
        {
            int span=Math.Max(1,rect.Width/4);
            rect.X=(int)((rect.Width-span)*(.5-.5*Math.Cos(Environment.TickCount64*Math.PI/1050d)));
            rect.Width=span;
        }
        else
        {
            if(Value==0) return;
            rect.Width=Math.Max(1,rect.Width*Value/Maximum);
        }
        using var path = ArchiveArtwork.Round(rect,Math.Min(rect.Width,rect.Height)/2f);
        using var fill = new LinearGradientBrush(rect,Palette.Accent,Skin.Blend(Palette.Accent,Color.DeepSkyBlue,.43f),0f);
        g.FillPath(fill,path);
    }
}
