namespace KZip;

internal sealed class ArchiveEmptyState : Control
{
    private readonly Button _action=new() { AutoSize=false };
    private Skin _skin=Skin.BuiltIn[0];
    private bool _search;
    private string _title="";
    public ArchiveEmptyState(Action reset,Action up)
    {
        DoubleBuffered=ResizeRedraw=true;
        Visible=false;
        TabStop=false;
        SizeChanged+=(_,_)=>PositionButton();
        _action.Click+=(_,_)=> { if(_search) reset(); else up(); };
        Controls.Add(_action);
    }

    internal void Display(bool search,bool up,Skin skin)
    {
        _skin=skin;
        BackColor=skin.Surface;
        _search=search;
        _title=search ? "没有找到匹配项" : up ? "这个文件夹是空的" : "压缩包里没有文件";
        AccessibleName=_title;
        _action.Text=search ? "清除搜索" : "返回上级";
        _action.Visible=search || up;
        PositionButton();
        Invalidate();
    }
    private void PositionButton()
    {
        int height=Math.Max(34,Font.Height+11);
        int width=Math.Min(Width,Math.Max(122,TextRenderer.MeasureText(_action.Text,Font).Width+40));
        _action.SetBounds((Width-width)/2,Math.Min(Height-height,Height/2+30),width,height);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int center=Width/2;
        int y=_action.Visible ? _action.Top-14-Font.Height : Height/2;
        if(y>70)
        {
            var badge=new Rectangle(center-25,y-66,50,50);
            ArchiveArtwork.Tile(g,badge,15,Skin.Blend(_skin.Surface,_skin.Accent,.10f));
            using var pen=new Pen(_skin.Accent,2f)
            {
                StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round,
                LineJoin=System.Drawing.Drawing2D.LineJoin.Round
            };
            int cy=badge.Top+badge.Height/2;
            if(_search)
            {
                g.DrawEllipse(pen,center-11,cy-11,16,16);
                g.DrawLine(pen,center+3,cy+3,center+11,cy+11);
            }
            else
            {
                g.DrawPolygon(pen,new Point[]{new(center-12,cy-9),new(center-4,cy-9),new(center,cy-5),
                    new(center+12,cy-5),new(center+12,cy+9),new(center-12,cy+9)});
                g.DrawLine(pen,center-11,cy-1,center+11,cy-1);
            }
        }
        TextRenderer.DrawText(g,_title,Font,new Rectangle(2,y,Math.Max(1,Width-4),Font.Height+4),_skin.Text,
            TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
}
