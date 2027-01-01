using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KZip;

internal static class WindowChromeLayout
{
    private sealed class Metrics { public int Height; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form,Metrics> Titles=new();
    public static void SetTitleHeight(Form form,int height) =>
        Titles.GetOrCreateValue(form).Height=Math.Max(0,height);

    public static int GetTitleHeight(Form form) =>
        Titles.TryGetValue(form,out var metrics) ? metrics.Height : 0;

    public static Rectangle BackdropArea(Form form)
    {
        var all = form.ClientRectangle;
        var titleH = GetTitleHeight(form);

        if (titleH <= 0 || titleH >= all.Height)
        {
            return all;
        }

        return new Rectangle(all.X, all.Y + titleH, all.Width, all.Height - titleH);
    }
}
