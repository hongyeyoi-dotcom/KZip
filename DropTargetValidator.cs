using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace KZip;

internal static class DropTargetValidator
{
    private const int GaRoot = 2;
    private const int LvmFirst = 0x1000;
    private const int LvmHitTest = LvmFirst + 18;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LvHitTestInfo
    {
        public Point Pt;
        public uint Flags;
        public int Item;
        public int SubItem;
        public int Group;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr hwnd, ref Point point);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, ref LvHitTestInfo lParam);

    public static bool CanAccept(out string reason)
    {
        if (!GetCursorPos(out var screen))
        {
            reason = "GetCursorPos failed";
            return false;
        }

        return CanAcceptAt(screen.X, screen.Y, out reason);
    }

    public static bool CanAcceptAt(int x, int y, out string reason)
    {
        var screen = new Point { X = x, Y = y };

        var hwnd = WindowFromPoint(screen);
        if (hwnd == IntPtr.Zero)
        {
            reason = "no window under cursor";
            return false;
        }

        var root = GetAncestor(hwnd, GaRoot);
        if (root == IntPtr.Zero)
        {
            root = hwnd;
        }

        GetWindowThreadProcessId(root, out var pid);
        if (pid == (uint)Environment.ProcessId)
        {
            reason = "target is KZip itself";
            return false;
        }

        var className = ClassName(root);
        if (className is not ("CabinetWClass" or "ExploreWClass" or "Progman" or "WorkerW"))
        {
            reason = $"target window class is {className}";
            return false;
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (!string.Equals(process.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"target process is {process.ProcessName}";
                return false;
            }
        }
        catch
        {
            reason = "target process unavailable";
            return false;
        }

        if (ClassName(hwnd) == "SysListView32")
        {
            var client = screen;
            if (ScreenToClient(hwnd, ref client))
            {
                var info = new LvHitTestInfo { Pt = client };
                SendMessage(hwnd, LvmHitTest, IntPtr.Zero, ref info);
                if (info.Item >= 0)
                {
                    reason = $"cursor over shell item {info.Item}";
                    return false;
                }
            }
        }

        reason = "ok";
        return true;
    }

    private static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }
}
