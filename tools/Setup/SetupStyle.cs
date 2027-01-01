using KZip;
using System.Drawing.Drawing2D;

namespace KZipSetup;

internal static class SetupStyle
{
    internal static readonly Color Accent = Color.FromArgb(67,81,211);
    internal static readonly Color Text = Color.FromArgb(24,35,68);
    internal static readonly Color Muted = Color.FromArgb(82,99,134);
    internal static readonly Color Back = Color.FromArgb(246,248,254);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessageW(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int length);

    internal static Button Caption(Form form)
    {
        form.FormBorderStyle=FormBorderStyle.None;
        form.Icon=ArchiveArtwork.WindowIcon;
        var inset=form.Padding;
        int height=Math.Max(44,form.Font.Height+20);
        form.Padding=new Padding(inset.Left+1,inset.Top+height,inset.Right+1,inset.Bottom+1);
        var close=new Button { Text="×", AccessibleName="关闭", FlatStyle=FlatStyle.Flat,
            BackColor=Color.White, ForeColor=Text, Size=new Size(46,height-2), TabStop=false,
            Location=new Point(form.ClientSize.Width-47,1),Anchor=AnchorStyles.Top|AnchorStyles.Right };
        close.FlatAppearance.BorderSize=0;
        close.FlatAppearance.MouseOverBackColor=Color.MistyRose;
        form.Controls.Add(close);
        close.Click+=(_,_)=>form.Close();
        form.HandleCreated+=(_,_)=>{
            if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return;
            int round=2;
            DwmSetWindowAttribute(form.Handle,33,ref round,4);
        };
        form.Paint+=(_,e)=>{
            var g=e.Graphics;
            using var line=new Pen(Color.FromArgb(212,220,241));
            g.FillRectangle(Brushes.White,0,0,form.Width,height);
            g.DrawLine(line,0,height-1,form.Width,height-1);
            g.DrawRectangle(line,0,0,form.Width-1,form.Height-1);
            using var font=new Font(form.Font,FontStyle.Bold);
            TextRenderer.DrawText(g,form.Text,font,new Rectangle(16,0,form.Width-72,height),Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        };
        form.MouseDown+=(_,e)=>{
            if (e.Button!=MouseButtons.Left || e.Y>=height) return;
            ReleaseCapture();
            SendMessageW(form.Handle,0xA1,2,IntPtr.Zero);
        };
        return close;
    }

    internal static Control Header()
    {
        var panel = new Panel { Dock = DockStyle.Top,Height = 124,Margin = new Padding(0,0,0,22),AccessibleName = "安装 KZip" };
        panel.Paint += (_,e) =>
        {
            var g = e.Graphics;
            if (panel.Width < 80 || panel.Height < 40) return;
            using var banner = ArchiveArtwork.Banner(panel.Size,Accent);
            g.DrawImageUnscaled(banner,0,0);
            var version = typeof(SetupForm).Assembly.GetName().Version?.ToString(3);
            using var title = new Font("Segoe UI",panel.Height*.29f,FontStyle.Bold,GraphicsUnit.Pixel);
            TextRenderer.DrawText(g,"KZip",title,new Point(24,panel.Height/7),Color.White);
            TextRenderer.DrawText(g,$"安装向导    /    {version}    ·    Windows x64",panel.Font,
                new Point(27,panel.Height*3/5),Color.FromArgb(225,232,255));
        };
        panel.Resize += (_,_) => panel.Invalidate();
        return panel;
    }

    internal static void Style(Button button,bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        button.Height = 38;
        bool hot = false;
        button.MouseEnter += (_,_) => { hot=true; button.Invalidate(); };
        button.MouseLeave += (_,_) => { hot=false; button.Invalidate(); };
        button.Paint += (_,e) =>
        {
            var g = e.Graphics;
            g.Clear(Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var fill = primary ? (hot ? Color.FromArgb(54,65,181) : Accent) : hot ? Color.AliceBlue : Color.White;
            ArchiveArtwork.Tile(g,new(1,1,button.Width-3,button.Height-3),9,button.Enabled ? fill : Color.Gainsboro,
                primary ? null : Color.FromArgb(216,224,244));
            TextRenderer.DrawText(g,button.Text,button.Font,button.ClientRectangle,primary ? Color.White : Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (button.Focused && button.Enabled)
                ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(button.ClientRectangle,-5,-5));
        };
    }

    internal static void Show(Form owner,string text,string title,MessageBoxButtons buttons,MessageBoxIcon icon)
    {
        using var form = new Form { Text = title, BackColor=Back, ForeColor=Text, Font=owner.Font,
            ClientSize=new Size(550,273), MinimumSize = new Size(410,252), Padding = new Padding(20),
            StartPosition=FormStartPosition.CenterParent, MinimizeBox=false, MaximizeBox=false };
        Caption(form);
        var ok = new Button { Text="确定", DialogResult=DialogResult.OK,Width=95 };
        Style(ok,true);
        form.AcceptButton = form.CancelButton = ok;
        var footer = new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=48,Padding=new Padding(0,5,0,0),
            FlowDirection=FlowDirection.RightToLeft };
        footer.Controls.Add(ok);
        var heading = new Label { Text=icon switch { MessageBoxIcon.Error=>"操作未完成", MessageBoxIcon.Warning=>"请检查安装位置", _=>"安装成功" },ForeColor=icon == MessageBoxIcon.Error ? Color.Firebrick : Accent,
            Dock=DockStyle.Top,Height=44,Font=new Font(owner.Font.FontFamily,13,FontStyle.Bold) };
        form.Controls.Add(new TextBox { Multiline=true,ReadOnly=true,Text=text.ReplaceLineEndings(),
            ScrollBars=ScrollBars.Vertical, Dock=DockStyle.Fill,BorderStyle=BorderStyle.None, BackColor=Back,ForeColor=Text });
        form.Controls.Add(heading);
        form.Controls.Add(footer);
        ScrollBarTheme.Apply(form,Accent,Muted);
        form.Shown += (_,_) => ok.Focus();
        form.ShowDialog(owner);
    }
}
