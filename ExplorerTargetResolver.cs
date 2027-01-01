using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KZip;

internal static class ExplorerTargetResolver
{
    private const int GaRoot = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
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

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder path);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint psfgaoOut);

    public static string? TryGetFolderUnderCursor()
    {
        if (!GetCursorPos(out var screen))
        {
            return null;
        }

        return TryGetFolderAt(screen.X, screen.Y);
    }

    public static string? TryGetFolderAt(int x, int y)
    {
        var screen = new Point { X = x, Y = y };

        var hwnd = WindowFromPoint(screen);
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var root = GetAncestor(hwnd, GaRoot);
        if (root == IntPtr.Zero)
        {
            root = hwnd;
        }

        var className = ClassName(root);

        if (className is "Progman" or "WorkerW")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        if (className is not ("CabinetWClass" or "ExploreWClass"))
        {
            return null;
        }

        GetWindowThreadProcessId(root, out var pid);
        if (pid == (uint)Environment.ProcessId)
        {
            return null;
        }

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
            {
                return null;
            }

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null) return null;
            dynamic windows = shell.Windows();
            int count = windows.Count;
            for (var i = 0; i < count; i++)
            {
                dynamic window = windows.Item(i);
                if (window is null)
                {
                    continue;
                }

                try
                {
                    int windowHwnd = (int)(long)(window.HWND ?? 0);
                    if (windowHwnd == (int)root)
                    {
                        string url = window.LocationURL ?? "";
                        if (url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
                        {
                            var path = Uri.UnescapeDataString(url.Substring("file:///".Length))
                                             .Replace('/', '\\');
                            return path;
                        }

                        return null;
                    }
                }
                finally
                {
                    if (window is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    public static string? PathFromShellDisplayName(string path)
    {
        var hr = SHParseDisplayName(path, IntPtr.Zero, out var pidl, 0, out _);
        if (hr != 0)
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(260);
            return SHGetPathFromIDListW(pidl, buffer) ? buffer.ToString() : null;
        }
        finally
        {
            CoTaskMemFree(pidl);
        }
    }

    private static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }
}
