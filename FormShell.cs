using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

internal abstract class FormShell
{
    protected abstract string Title { get; }

    protected virtual bool AllowMinimize => true;

    protected virtual Size? MinSize => null;

    protected virtual bool Resizable => true;

    protected abstract Control[] BuildContent();

    protected virtual void WireEvents(Form form)
    {
    }

    public void Assemble(Form form)
    {
        form.Text = Title;
        form.Font = AppFont.Base;
        form.StartPosition = FormStartPosition.CenterParent;

        if (Resizable)
        {
            form.FormBorderStyle = FormBorderStyle.Sizable;
            form.MaximizeBox = true;
        }
        else
        {
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
        }

        form.MinimizeBox = AllowMinimize;
        form.AutoScaleMode = AutoScaleMode.Dpi;

        var rows = BuildContent();

        if (rows.Length == 1 && rows[0].Dock == DockStyle.Fill)
        {
            form.Controls.Add(rows[0]);
        }
        else
        {
            form.Controls.Add(PageLayout.Body(rows));
        }

        WireEvents(form);

        var sizingRoot = form.Controls.Count > 0 ? form.Controls[0] : form;
        sizingRoot.PerformLayout();
        var pad = form.Padding.Horizontal + 32;
        var wantW = Math.Max(420, sizingRoot.GetPreferredSize(new Size(760, 0)).Width + pad);
        var wantH = sizingRoot.GetPreferredSize(new Size(wantW, 0)).Height + pad;

        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var min = MinSize ?? new Size(Math.Min(wantW, screen.Width - 80), Math.Min(wantH, screen.Height - 80));
        form.MinimumSize = min;

        if (form.Width < min.Width) form.Width = min.Width;
        if (form.Height < min.Height) form.Height = min.Height;
    }
}
