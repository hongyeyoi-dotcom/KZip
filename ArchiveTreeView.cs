using System.Runtime.InteropServices;

namespace KZip;

internal sealed class ArchiveTreeView : TreeView
{
    private const int WmPaint = 0x000F;
    private int _paintedX, _paintedWidth;

    [DllImport("user32.dll")]
    private static extern int GetScrollPos(IntPtr hwnd, int bar);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmPaint)
        {
            int x = GetScrollPos(m.HWnd, 0);
            int width = ClientSize.Width;
            if (_paintedX != x || _paintedWidth != width)
            {
                _paintedX = x;
                _paintedWidth = width;
                Invalidate();
            }
        }
        base.WndProc(ref m);
    }

    private void RepaintSelection()
    {
        if (!IsHandleCreated || IsDisposed || Disposing || SelectedNode is not { IsVisible: true } node) return;
        var row = node.Bounds;
        Invalidate(new Rectangle(0,row.Top,ClientSize.Width,row.Height));
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        RepaintSelection();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        RepaintSelection();
    }
}
