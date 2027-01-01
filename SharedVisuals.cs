using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace KZip;

internal static class SharedVisuals
{
    internal static void Toggle(CheckBox box,Func<(Color Accent,Color Text,Color Muted)> colors,
        bool trailing=false)
    {
        box.FlatStyle=FlatStyle.Flat;
        box.Padding=new Padding(box.ThreeState?16:40,2,0,2);
        box.MinimumSize=new Size(0,Math.Max(box.MinimumSize.Height,30));
        box.Cursor=Cursors.Hand;
        bool hot=false;
        box.MouseEnter+=(_,_)=>{hot=true;box.Invalidate();};
        box.MouseLeave+=(_,_)=>{hot=false;box.Invalidate();};
        box.Paint+=(_,e)=>
        {
            var (accent,ink,muted)=colors();
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var bg=box.Parent?.BackColor ?? box.BackColor;
            g.Clear(bg);
            var active=box.Checked;
            var fill=active?accent:ArchiveArtwork.Blend(bg,muted,.46f);
            if(!box.Enabled) fill=ArchiveArtwork.Blend(fill,bg,.55f);
            else if(hot) fill=ArchiveArtwork.Blend(fill,active?ink:accent,.24f);
            int y=(box.Height-20)/2;
            if(box.ThreeState)
            {
                ArchiveArtwork.Tile(g,new(1,y,20,20),6,active?fill:bg,fill);
                using var pen=new Pen(Color.White,2) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round };
                if(box.CheckState==CheckState.Indeterminate) g.DrawLine(pen,6,y+10,16,y+10);
                else if(active) g.DrawLines(pen,new Point[]{new(6,y+10),new(10,y+14),new(16,y+6)});
            }
            else
            {
                int x=trailing?Math.Max(2,box.Width-41):2;
                ArchiveArtwork.Tile(g,new(x,y,36,20),10,fill);
                g.FillEllipse(Brushes.White,x+(active?19:3),y+3,14,14);
            }
            int inset=box.ThreeState?30:46;
            TextRenderer.DrawText(g,box.Text,box.Font,new Rectangle(trailing?0:inset,0,Math.Max(1,box.Width-inset-2),box.Height),
                box.Enabled?ink:muted,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            if (box.Focused) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(box.ClientRectangle,-1,-1));
        };
    }
}

internal sealed class ActivityRail : Control
{
    internal Color Accent = ArchiveArtwork.Rgb(0x4153d2);
    internal Color Track = ArchiveArtwork.Rgb(0xe3e7f4);
    private readonly System.Windows.Forms.Timer _clock = new() {Interval=33};
    private int _value;
    internal int Maximum => 1000;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get=>_value;
        set { _value=Math.Clamp(value,0,Maximum);Invalidate(); }
    }
    internal ActivityRail()
    {
        DoubleBuffered=ResizeRedraw=true;
        TabStop=false;
        AccessibleRole=AccessibleRole.ProgressBar;
        Height=7;
        _clock.Tick+=(_,_)=>Invalidate();
    }
    internal void Animate(bool active)
    {
        _clock.Enabled=active;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<3 || Height<3) return;
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);
        int h=Math.Min(8,Height-1),y=(Height-h)/2;
        ArchiveArtwork.Tile(g,new(0,y,Width-1,h),h/2f,Track);
        int width=_clock.Enabled?Width/4:(Width-1)*Value/Maximum;
        int x=_clock.Enabled?(int)((Width-width-1)*(.5-.5*Math.Cos(Environment.TickCount64*.004))):0;
        if(width>0) ArchiveArtwork.Tile(g,new(x,y,width,h),h/2f,Accent);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) _clock.Dispose();
        base.Dispose(disposing);
    }
}
