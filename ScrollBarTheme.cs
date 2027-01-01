using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace KZip;

internal static class ScrollBarTheme
{
    private static readonly ConditionalWeakTable<Control,Rails> Bindings = new();
    internal static void Apply(Control root, Color accent, Color muted)
    {
        foreach (Control child in root.Controls)
        {
            if (child is ListView or ListBox or TreeView or ScrollableControl {AutoScroll:true} or TableLayoutPanel {Dock:DockStyle.Fill} or TextBoxBase {Multiline:true})
            {
                var rails = Bindings.GetValue(child,c=>new Rails(c));
                rails.Accent=accent;
                rails.Muted=muted;
                rails.Refresh();
            }
            if (child.HasChildren) Apply(child,accent,muted);
        }
    }
    private sealed class Rails : NativeWindow
    {
        private readonly Control _owner;
        internal Color Accent,Muted;
        private bool _painting;
        private int _hot=-1,_drag=-1,_offset;
        private const int Vertical=1, Horizontal=0;
        private const int HScroll=0x114,VScroll=0x115;
        private const int VerticalStyle=0x200000,HorizontalStyle=0x100000;
        internal Rails(Control owner)
        {
            _owner=owner;
            owner.HandleCreated+=(_,_)=>Attach();
            owner.HandleDestroyed+=(_,_)=>{ if(Handle!=0) ReleaseHandle(); _drag=_hot=-1; };
            if (owner.IsHandleCreated) Attach();
        }
        private void Attach()
        {
            if (Handle==0) AssignHandle(_owner.Handle);
        }

        private readonly record struct Bar(Rectangle Area,Rectangle Thumb,int Min,int Range,int Position,int Travel,int Inset)
        {
            internal int Axis(Point p,int axis)=>axis==Vertical?p.Y:p.X;
            internal int From(int coordinate,int axis)
            {
                var delta=coordinate-(axis==Vertical?Area.Y:Area.X)-Inset;
                return Min+(int)Math.Round(Math.Clamp(delta,0,Travel)*(double)Range/Math.Max(1,Travel));
            }
        }
        private bool Read(int axis,out Bar bar)
        {
            bar=default;
            if (Handle==0) return false;
            int style=GetWindowLongW(Handle,-16);
            if ((style&(axis==Vertical?VerticalStyle:HorizontalStyle))==0) return false;
            var scroll=new ScrollInfo{Size=Marshal.SizeOf<ScrollInfo>(),Mask=7};
            if (!GetScrollInfo(Handle,axis,ref scroll) || !GetWindowRect(Handle,out var win)) return false;
            var origin=_owner.PointToScreen(Point.Empty);
            int left=origin.X-win.L, top=origin.Y-win.T;
            var client=_owner.ClientSize;
            var area=axis==Vertical
                ? new Rectangle(left+client.Width,top,win.R-origin.X-client.Width-left,client.Height)
                : new Rectangle(left,top+client.Height,client.Width,win.B-origin.Y-client.Height-left);
            int P(int pixels) => WindowMetrics.Rescale(pixels,WindowMetrics.DesignDpi,_owner.DeviceDpi);
            int inset=P(3);
            int length=(axis==Vertical?area.Height:area.Width)-2*inset;
            if (area.Width<4 || area.Height<4 || length<10) return false;
            long span=Math.Max(1L,1L+scroll.Max-scroll.Min);
            int range=(int)Math.Clamp(span-Math.Max(1,scroll.Page),0,int.MaxValue);
            int size=Math.Clamp((int)(length*(long)scroll.Page/span),Math.Min(P(28),length),length);
            int travel=length-size;
            int start=inset+(int)Math.Round(travel*(double)Math.Clamp(scroll.Position-scroll.Min,0,range)/Math.Max(1,range));
            int breadth=Math.Min(axis==Vertical?area.Width-2:area.Height-2,P(_hot==axis||_drag==axis?8:6));
            var thumb=axis==Vertical
                ?new Rectangle(area.X+(area.Width-breadth)/2,area.Y+start,breadth,size)
                :new Rectangle(area.X+start,area.Y+(area.Height-breadth)/2,size,breadth);
            bar=new(area,thumb,scroll.Min,range,scroll.Position,travel,inset);
            return true;
        }
        internal void Refresh(IntPtr print=default)
        {
            if (Handle==0 || _painting || _owner.IsDisposed) return;
            int style=GetWindowLongW(Handle,-16);
            if ((style&(VerticalStyle|HorizontalStyle))==0 || SystemInformation.HighContrast) return;
            _painting=true;
            IntPtr dc=print!=0?print:GetWindowDC(Handle);
            try
            {
                if(dc==0) return;
                using var g=Graphics.FromHdc(dc);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Color bg=_owner.BackColor;
                using var brush=new SolidBrush(bg);
                if ((style&(VerticalStyle|HorizontalStyle))==(VerticalStyle|HorizontalStyle) &&
                    Read(Vertical,out var v) && Read(Horizontal,out var h))
                {
                    g.SmoothingMode=SmoothingMode.None;
                    g.FillRectangle(brush,v.Area.X,h.Area.Y,v.Area.Width,h.Area.Height);
                }
                for(int axis=0;axis<2;axis++)
                {
                    if (!Read(axis,out var bar)) continue;
                    g.SmoothingMode=SmoothingMode.None;
                    g.FillRectangle(brush,bar.Area);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    if (bar.Range==0) continue;
                    var tint=_drag==axis?Accent:_hot==axis?ArchiveArtwork.Blend(bg,Accent,.7f):ArchiveArtwork.Blend(bg,Muted,.44f);
                    ArchiveArtwork.Tile(g,bar.Thumb,Math.Min(bar.Thumb.Width,bar.Thumb.Height)*.5f,tint);
                }
            }
            finally
            {
                if(print==0 && dc!=0) ReleaseDC(Handle,dc);
                _painting=false;
            }
        }
        private void Move(int axis,int position,Bar bar)
        {
            int delta=position-bar.Position;
            if (delta==0) return;
            bool v=axis==Vertical;
            switch(_owner)
            {
                case ListView view:
                    if(v && view.View==View.Details && view.Items.Count>0)
                        delta*=Math.Max(1,view.GetItemRect(0).Height);
                    SendMessageW(Handle,0x1014,v?0:delta,v?delta:0);
                    break;
                case ListBox list when v:
                    list.TopIndex=position;
                    break;
                case RichTextBox:
                    var point=Point.Empty;
                    SendPoint(Handle,0x04DD,0,ref point);
                    if(v) point.Y=position; else point.X=position;
                    SendPoint(Handle,0x04DE,0,ref point);
                    break;
                case TextBox:
                    SendMessageW(Handle,0x00B6,v?0:delta,v?delta:0);
                    break;
                case ScrollableControl panel when panel.AutoScroll:
                    var old=panel.AutoScrollPosition;
                    panel.AutoScrollPosition=v?new(-old.X,position):new(position,-old.Y);
                    break;
                default:
                    SendMessageW(Handle,v?VScroll:HScroll,4|(position<<16),0);
                    break;
            }
            Refresh();
        }
        private Point CursorPoint(Message m)
        {
            var point=new Point(unchecked((int)m.LParam.ToInt64()));
            if (m.Msg==0x200) point=_owner.PointToScreen(point);
            GetWindowRect(Handle,out var win);
            return new(point.X-win.L,point.Y-win.T);
        }
        protected override void WndProc(ref Message m)
        {
            if (_painting) { base.WndProc(ref m); return; }
            int msg=m.Msg;
            if (msg is 0xA0 or 0xA1 or 0xA3 && (m.WParam==6 || m.WParam==7))
            {
                int axis=m.WParam==7?Vertical:Horizontal;
                if (!SystemInformation.HighContrast && Read(axis,out var bar) && bar.Range>0)
                {
                    if(msg==0xA0)
                    {
                        if(_hot!=axis)
                        {
                            _hot=axis;
                            var track=new Track{ Size=Marshal.SizeOf<Track>(),Flags=0x12,Window=Handle };
                            TrackMouseEvent(ref track);
                            Refresh();
                        }
                        return;
                    }
                    var p=CursorPoint(m);
                    _offset=bar.Thumb.Contains(p)?bar.Axis(p,axis)-bar.Axis(bar.Thumb.Location,axis)
                        :(axis==Vertical?bar.Thumb.Height:bar.Thumb.Width)/2;
                    _owner.Capture=true;
                    _drag=axis;
                    Move(axis,bar.From(bar.Axis(p,axis)-_offset,axis),bar);
                    Refresh();
                    return;
                }
            }
            if (_drag>=0 && msg==0x200 && Read(_drag,out var current))
            {
                Move(_drag,current.From(current.Axis(CursorPoint(m),_drag)-_offset,_drag),current);
                return;
            }
            if (_drag>=0 && msg is 0x202 or 0x215 or 0x1F)
            {
                _hot=_drag=-1;
                if (_owner.Capture) _owner.Capture=false;
                Refresh();
                if(msg==0x202) return;
            }
            if (msg==0x2A2 || (msg==0x200 && _hot!=-1))
            { _hot=-1; Refresh(); }
            base.WndProc(ref m);
            if (msg==0x317 && m.WParam!=IntPtr.Zero) Refresh(m.WParam);
            else if (msg is 0x85 or 0xF or 0x5 or 0x7 or 0x8 or 0x7D or
                0x20A or 0x20E or 0x100 or 0x102 or HScroll or VScroll or 0x1014 or 0xB6 or 0x04DE) Refresh();
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo { public int Size,Mask,Min,Max,Page,Position,TrackPosition; }
        [StructLayout(LayoutKind.Sequential)]
        private struct WinRect { public int L,T,R,B; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Track { public int Size,Flags; public IntPtr Window; public int Time; }
        [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr hwnd,int bar,ref ScrollInfo info);
        [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd,int index);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out WinRect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref Track tracking);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll",EntryPoint="SendMessageW")] private static extern IntPtr SendPoint(IntPtr hwnd,int msg,IntPtr wp,ref Point point);
    }
}
