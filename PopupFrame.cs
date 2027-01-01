using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace KZip;

internal static class PopupFrame
{
    internal const int Radius = 13;

    internal static void Attach(ToolStripDropDown menu)
    {
        menu.SizeChanged -= Shape;
        menu.SizeChanged += Shape;
        menu.Opened -= OnOpen;
        menu.Opened += OnOpen;
        if (menu.Visible) Shape(menu,EventArgs.Empty);
    }

    private static void Shape(object? sender,EventArgs args)
    {
        if (sender is not ToolStripDropDown menu || menu.Width < Radius*2 || menu.Height < Radius*2) return;
        using var path = ArchiveArtwork.Round(new(0,0,menu.Width,menu.Height),Radius);
        menu.Region = new Region(path);
    }

    private static void OnOpen(object? sender,EventArgs args)
    {
        if (sender is not ToolStripDropDown menu || menu.IsDisposed) return;
        Shape(menu,args);
        if (menu.OwnerItem is { Owner: MenuStrip } anchor)
        {
            var screen = Screen.FromControl(menu).WorkingArea;
            var pos = anchor.Owner.PointToScreen(new Point(anchor.Bounds.X+2,anchor.Bounds.Bottom+6));
            if (screen.Contains(new Rectangle(pos,menu.Size)))
                menu.BeginInvoke(() => { if (menu.Visible && !menu.IsDisposed) menu.Location=pos; });
        }
        if (!SystemInformation.HighContrast && menu.Visible) new Shadow(menu).Display();
    }

    private sealed class Shadow(ToolStripDropDown menu) : NativeWindow, IDisposable
    {
        private const int Pad = 17;
        private bool _closed;
        public void Display()
        {
            if (menu.Width < 28 || menu.Height < 28 || menu.Width > 4096 || menu.Height > 4096) return;
            try
            {
                CreateHandle(new CreateParams
                {
                    Style = unchecked((int)0x80000000),
                    ExStyle = 0x080800A0,
                });
                var extent = new Size(menu.Width+2*Pad,menu.Height+2*Pad);
                using var bitmap = new Bitmap(extent.Width,extent.Height,PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    for (int i=Pad; i>0; --i)
                    {
                        using var brush = new SolidBrush(Color.FromArgb(i>11 ? 1 : i>5 ? 3 : 7,13,22,51));
                        using var shape = ArchiveArtwork.Round(new Rectangle(Pad-i,Pad-i,
                            menu.Width+2*i-1,menu.Height+2*i-1),Radius+i);
                        g.FillPath(brush,shape);
                    }
                }
                var dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) { Dispose(); return; }
                IntPtr image = IntPtr.Zero,old = IntPtr.Zero;
                try
                {
                    image = bitmap.GetHbitmap(Color.FromArgb(0));
                    old = SelectObject(dc,image);
                    var target = Origin;
                    var source = Point.Empty;
                    uint blend = 0x01FF0000;
                    if (!UpdateLayeredWindow(Handle,IntPtr.Zero,ref target,ref extent,dc,ref source,0,ref blend,2))
                    { Dispose(); return; }
                }
                finally
                {
                    if (old != IntPtr.Zero) SelectObject(dc,old);
                    if (image != IntPtr.Zero) DeleteObject(image);
                    DeleteDC(dc);
                }
                Place(menu,EventArgs.Empty);
                menu.LocationChanged += Place;
                menu.VisibleChanged += Hide;
                menu.HandleDestroyed += Hide;
                menu.Disposed += Hide;
            }
            catch (System.ComponentModel.Win32Exception) { Dispose(); }
        }
        private Point Origin => new(menu.Left-Pad,menu.Top-Pad+5);
        private void Place(object? sender,EventArgs args)
        {
            if (!_closed && menu.IsHandleCreated)
                SetWindowPos(Handle,menu.Handle,Origin.X,Origin.Y,0,0,0x0051);
        }
        private void Hide(object? sender,EventArgs args) => Dispose();
        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            menu.LocationChanged -= Place;
            menu.VisibleChanged -= Hide;
            menu.HandleDestroyed -= Hide;
            menu.Disposed -= Hide;
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Point location,ref Size size,IntPtr dc,ref Point offset,uint key,ref uint blend,uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    }
}
