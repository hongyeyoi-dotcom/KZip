using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class ArchiveField : Control
{
    private readonly TextBox _editor;
    private readonly string _glyph;
    private readonly Func<Skin> _palette;
    private readonly Label? _reset;
    private readonly Label? _hint;

    internal ArchiveField(TextBox editor, string glyph, Func<Skin> palette)
    {
        _editor = editor;
        _glyph = glyph;
        _palette = palette;
        Dock = DockStyle.Fill;
        TabStop = false;
        Margin = Padding.Empty;
        DoubleBuffered = true;
        ResizeRedraw = true;
        editor.BorderStyle = BorderStyle.None;
        editor.Enter += (_,_) => Invalidate();
        editor.Leave += (_,_) => Invalidate();
        editor.SizeChanged += (_,_) => AlignEditor();
        Controls.Add(editor);
        if(!editor.ReadOnly)
        {
            _reset=new Label { Text="×",Cursor=Cursors.Hand,TextAlign=ContentAlignment.MiddleCenter,
                AccessibleName="清除搜索",AccessibleRole=AccessibleRole.PushButton,Visible=false };
            _hint=new Label { Text=editor.PlaceholderText,Cursor=Cursors.IBeam,TextAlign=ContentAlignment.MiddleLeft,
                AutoEllipsis=true,UseMnemonic=false };
            Controls.Add(_reset);
            Controls.Add(_hint);
            _hint.BringToFront();
            _reset.Click+=(_,_)=> { editor.Clear(); editor.Focus(); };
            _hint.Click+=(_,_)=>editor.Focus();
            _reset.MouseEnter+=(_,_)=>_reset.ForeColor=_palette().Accent;
            _reset.MouseLeave+=(_,_)=>_reset.ForeColor=_palette().Muted;
            editor.TextChanged+=(_,_)=>AlignEditor();
            editor.Enter+=(_,_)=>AlignEditor();
            editor.Leave+=(_,_)=>AlignEditor();
        }
        Click += (_,_) => editor.Focus();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); AlignEditor(); }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        AlignEditor();
        Invalidate();
    }

    private int P(int value)=>WindowMetrics.Rescale(value,WindowMetrics.DesignDpi,FindForm()?.DeviceDpi ?? DeviceDpi);
    private void AlignEditor()
    {
        if (_editor == null) return;
        bool hasText=_editor.TextLength>0;
        int reserved=hasText && _reset!=null ? P(26) : 0;
        bool hint=_hint!=null && !hasText && !_editor.Focused;
        _editor.SetBounds(P(35),Math.Max(0,(Height-_editor.PreferredHeight)/2),hint ? 1 : Math.Max(1,Width-P(44)-reserved),_editor.PreferredHeight);
        if(_reset==null || _hint==null) return;
        _reset.SetBounds(Width-P(32),3,P(28),Math.Max(1,Height-6));
        _reset.Visible=hasText;
        _hint.SetBounds(P(36),4,Math.Max(1,Width-P(43)),Math.Max(1,Height-8));
        _hint.Visible=hint;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var skin = _palette();
        var g = e.Graphics;
        g.Clear(skin.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        ArchiveArtwork.Tile(g,new(1,1,Width-2,Height-2),7,skin.Input,_editor.Focused ? skin.Accent : skin.Border);
        var color=_editor.Focused ? skin.Accent : skin.Muted;
        using var pen=new Pen(color,1.6f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        float scale=(FindForm()?.DeviceDpi ?? DeviceDpi)/(float)WindowMetrics.DesignDpi;
        g.ScaleTransform(scale,scale);
        int y=(int)Math.Round(Height/(2*scale));
        if(_glyph=="\uE721")
        {
            g.DrawEllipse(pen,10,y-8,12,12);
            g.DrawLine(pen,21,y+3,26,y+8);
            if(_hint!=null && _reset!=null)
            {
                _hint.BackColor=_reset.BackColor=skin.Input;
                _hint.ForeColor=_reset.ForeColor=skin.Muted;
            }
        }
        else
        {
            g.DrawPolygon(pen,new Point[]{new(10,y-7),new(16,y-7),new(19,y-4),new(27,y-4),new(27,y+7),new(10,y+7)});
            g.DrawLine(pen,11,y-1,26,y-1);
        }
    }
}
