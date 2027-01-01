using System;
using System.Reflection;
using System.Windows.Forms;

namespace KZip;

internal static class DoubleBufferHelper
{
    private static readonly PropertyInfo? DoubleBufferedProperty =
        typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);

    public static void Enable(Control control)
    {
        try
        {
            DoubleBufferedProperty?.SetValue(control, true);
        }
        catch
        {
        }
    }
}
