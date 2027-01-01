using System;
using System.Drawing;
using Microsoft.Win32;

namespace KZip;

internal static class SystemTheme
{
    public static Color? AccentColor()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is not int raw)
            {
                return null;
            }

            var a = (byte)(raw & 0xFF);
            var b = (byte)((raw >> 8) & 0xFF);
            var g = (byte)((raw >> 16) & 0xFF);
            var r = (byte)((raw >> 24) & 0xFF);

            if (a == 0)
            {
                a = 255;
            }

            return Color.FromArgb(a, r, g, b);
        }
        catch
        {
            return null;
        }
    }

    public static Color ReadableOn(Color background)
    {
        static double Linear(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var luminance = 0.2126 * Linear(background.R)
                        + 0.7152 * Linear(background.G)
                        + 0.0722 * Linear(background.B);

        return luminance > 0.45 ? Color.Black : Color.White;
    }

    public static bool IsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }
}
