using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KZip;

internal static class WindowChrome
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    private const int DWMWCP_ROUNDSMALL = 3;
    private const int DWMWCP_ROUND = 2;

    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2;
    private const int DWMSBT_TRANSIENTWINDOW = 3;
    private const int DWMSBT_TABBEDWINDOW = 4;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

    public static bool Enabled { get; set; } = true;

    public static string LastError { get; private set; } = "";

    public static bool Supported
    {
        get
        {
            if (!Enabled)
            {
                return false;
            }

            try
            {
                var v = Environment.OSVersion.Version;
                return v.Major >= 10 && v.Build >= 22000;
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Apply(Form form, Skin skin, bool dark, WindowStyle? style = null)
    {
        if (!Supported || form.Disposing || form.IsDisposed || !form.IsHandleCreated)
        {
            return;
        }

        try
        {
            var hwnd = form.Handle;

            var darkMode = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

            var caption = ToColorRef(skin.Back);
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));

            var text = ToColorRef(skin.Text);
            DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref text, sizeof(int));

            var border = ToColorRef(skin.Border);
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));

            var radius = style?.CornerRadius ?? 0;
            var corner = radius > 0 ? DWMWCP_ROUND : DWMWCP_ROUNDSMALL;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

            LastError = "ok";
        }
        catch
        {
            LastError = "exception";
        }
    }

    public static void ApplyBackdrop(Form form, BackdropKind kind)
    {
        if (!Supported || form.Disposing || form.IsDisposed || !form.IsHandleCreated)
        {
            return;
        }

        try
        {
            var value = kind switch
            {
                BackdropKind.Mica => DWMSBT_MAINWINDOW,
                BackdropKind.Acrylic => DWMSBT_TRANSIENTWINDOW,
                BackdropKind.MicaAlt => DWMSBT_TABBEDWINDOW,
                _ => DWMSBT_NONE,
            };

            DwmSetWindowAttribute(form.Handle, DWMWA_SYSTEMBACKDROP_TYPE, ref value, sizeof(int));
        }
        catch
        {
        }
    }

    public static int? Query(Form form, int attr)
    {
        if (!form.IsHandleCreated || form.Disposing || form.IsDisposed)
        {
            return null;
        }

        return DwmGetWindowAttribute(form.Handle, attr, out var v, sizeof(int)) == 0 ? v : null;
    }

    public const int AttrCaptionColor = DWMWA_CAPTION_COLOR;
    public const int AttrTextColor = DWMWA_TEXT_COLOR;
    public const int AttrBorderColor = DWMWA_BORDER_COLOR;
    public const int AttrCornerPreference = DWMWA_WINDOW_CORNER_PREFERENCE;
    public const int AttrSystemBackdrop = DWMWA_SYSTEMBACKDROP_TYPE;

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}

public enum BackdropKind
{
    None = 0,

    Mica = 1,

    Acrylic = 2,

    MicaAlt = 3,
}
