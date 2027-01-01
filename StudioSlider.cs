using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace KZip;

internal sealed class StudioSlider : Control
{
    private int _value;
    internal Skin Palette = Skin.BuiltIn[0];
    internal event EventHandler? ValueChanged;
    internal StudioSlider()
    {
        Height=37;
        MinimumSize=new Size(80,37);
        DoubleBuffered=ResizeRedraw=true;
        TabStop=true;
        AccessibleRole=AccessibleRole.Slider;
        Cursor=Cursors.Hand;
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => _value;
        set
        {
            int v=Math.Clamp(value,0,100);
            if (_value==v) return;
            _value=v;
            AccessibleDescription=v+"%";
            Invalidate();
            ValueChanged?.Invoke(this,EventArgs.Empty);
        }
    }
    public override Size GetPreferredSize(Size proposedSize) => new(200,37);
    private void Seek(int x) => Value=(int)Math.Round(100.0*(x-14)/Math.Max(1,Width-28));
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left) { Focus(); Capture=true; Seek(e.X); }
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (Capture && e.Button==MouseButtons.Left) Seek(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) => Capture=false;
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or
        Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var next = e.KeyCode switch
        {
            Keys.Right or Keys.Up => Value+1, Keys.Left or Keys.Down => Value-1,
            Keys.PageUp => Value+10, Keys.PageDown => Value-10,
            Keys.Home => 0, Keys.End => 100, _ => (int?)null
        };
        if (next.HasValue) { Value=next.Value; e.Handled=true; }
        else base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        var s=Palette;
        g.Clear(Parent?.BackColor ?? s.Surface);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int y=Height/2, length=Width-28, fill=(int)Math.Round(length*Value/100d), x=fill+14;
        ArchiveArtwork.Tile(g,new(14,y-3,length,6),3,Skin.Blend(s.Surface,s.Muted,.22f));
        if(fill>0) ArchiveArtwork.Tile(g,new(14,y-3,fill,6),3,s.Accent);
        if(Focused) ArchiveArtwork.Tile(g,new(x-13,y-13,26,26),13,Skin.Blend(s.Surface,s.Accent,.18f));
        ArchiveArtwork.Tile(g,new(x-9,y-9,18,18),9,s.Accent);
        ArchiveArtwork.Tile(g,new(x-5,y-5,10,10),5,s.Surface);
    }
}
