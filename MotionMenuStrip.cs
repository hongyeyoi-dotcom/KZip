using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class MotionMenuStrip : MenuStrip
{
    private readonly System.Windows.Forms.Timer _clock = new() { Interval=15 };
    private RectangleF _from, _current, _to;
    private float _alpha, _fromAlpha, _toAlpha;
    private long _started;
    private int _duration, _level;

    internal MotionMenuStrip()
    {
        DoubleBuffered = true;
        _clock.Tick += (_,_) => Advance();
    }

    internal void SetMotion(int level)
    {
        _level = level;
        _clock.Stop();
        _from = _current = _to = RectangleF.Empty;
        _alpha = _fromAlpha = _toAlpha = 0;
        Invalidate();
    }

    private void Target(RectangleF bounds, bool visible)
    {
        float opacity = visible ? 1 : 0;
        if (opacity == _toAlpha && (!visible || bounds == _to)) return;
        if (_clock.Enabled) Advance();
        _from = _current;
        _fromAlpha = _alpha;
        _to = visible ? bounds : _current;
        _toAlpha = opacity;

        if (visible && (_alpha==0 || Math.Abs(bounds.X-_current.X)>Math.Max(bounds.Width,_current.Width)*4.5f))
        {
            _from = _current = bounds;
            _fromAlpha = _alpha = 0;
        }
        if (_level<=0 || SystemInformation.HighContrast || !SystemInformation.IsMenuAnimationEnabled)
        {
            _clock.Stop();
            _current = _to;
            _alpha = _toAlpha;
            return;
        }
        _duration = !visible ? 95 : _fromAlpha == 0 ? 80 : _level switch { 1=>140, 2=>110, _=>90 };
        _started = Stopwatch.GetTimestamp();
        _clock.Start();
    }

    private void Advance()
    {
        float t = Math.Clamp((float)Stopwatch.GetElapsedTime(_started).TotalMilliseconds/_duration,0,1);
        float eased = 1 - (1-t)*(1-t)*(1-t);
        float Mix(float a,float b) => a+(b-a)*eased;
        var old = _current;
        _current = new(Mix(_from.X,_to.X),Mix(_from.Y,_to.Y),Mix(_from.Width,_to.Width),Mix(_from.Height,_to.Height));
        _alpha = Mix(_fromAlpha,_toAlpha);
        if (t>=1) _clock.Stop();
        var dirty=Rectangle.Ceiling(RectangleF.Union(old,_current));
        Invalidate(Rectangle.Inflate(dirty,3,2));
    }

    internal void DrawHighlight(Graphics g, Skin skin)
    {
        ToolStripItem? active=null;
        foreach (ToolStripItem item in DisplayedItems)
        {
            if (!item.Enabled || item is not ToolStripMenuItem) continue;
            if (item.Selected) { active=item; break; }
            if (item.Pressed) active=item;
        }
        Target(active==null ? Rectangle.Empty : Rectangle.Inflate(active.Bounds,-3,-1),active!=null);
        if (_alpha<=0 || _current.Width<2 || _current.Height<2) return;
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        ArchiveArtwork.Tile(g,Rectangle.Round(_current),Math.Min(Height/3f,WindowMetrics.Px(8,DeviceDpi)),
            Skin.Blend(skin.EffectiveMenuBar,skin.Accent,.125f*_alpha));
        g.Restore(state);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _clock.Dispose();
        base.Dispose(disposing);
    }
}
