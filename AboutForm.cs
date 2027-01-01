using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class AboutForm : Form
{
    internal AboutForm()
    {
        Text="关于 KZip";
        Font=AppFont.Base;
        StartPosition=FormStartPosition.CenterParent;
        MinimizeBox=false;
        ShowInTaskbar=false;
        var theme=Theme.Parse(SettingsStore.Load().Theme);
        var hero=new Panel {Height=124,AccessibleName="KZip "+AppVersion.Display};
        hero.Paint+=(_,e)=>
        {
            if (hero.Width<70 || hero.Height<40) return;
            using var banner=ArchiveArtwork.Banner(hero.Size,theme.Accent);
            e.Graphics.DrawImageUnscaled(banner,0,0);
            using var title=new Font("Segoe UI",35,FontStyle.Bold,GraphicsUnit.Pixel);
            TextRenderer.DrawText(e.Graphics,"KZip",title,new Point(20,15),Color.White);
            TextRenderer.DrawText(e.Graphics,$"版本 {AppVersion.Display}    ·    Windows x64",Font,new Point(24,74),
                Color.FromArgb(228,234,255));
        };
        hero.Resize+=(_,_)=>hero.Invalidate();
        var card=new SectionSurface();
        card.Append(new SectionHeading("常用快捷键") {Text="常用快捷键",Height=27,Font=AppFont.Title});
        var grid=new TableLayoutPanel { ColumnCount=4,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink };
        for (int i=0;i<4;i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,i%2==0 ? 29 : 21));
        var actions=new (string Label,string Key)[] { ("打开压缩包","Ctrl + O"),("新建压缩包","Ctrl + N"),
            ("解压到","Ctrl + E"),("测试压缩包","Ctrl + T"),("搜索当前目录","Ctrl + F"),("返回首页","Ctrl + W") };
        for(int i=0;i<actions.Length;i++)
        {
            var (label,key)=actions[i];
            int col=2*(i%2);
            grid.Controls.Add(new Label {Text=label,AutoSize=true,Anchor=AnchorStyles.Left},col,i/2);
            var shortcut=new Panel {Height=31,Width=91,AccessibleName=key};
            shortcut.Paint+=(_,e)=>
            {
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                ArchiveArtwork.Tile(e.Graphics,new(0,0,shortcut.Width-1,shortcut.Height-1),7,
                    Skin.Blend(theme.Surface,theme.Accent,.08f));
                TextRenderer.DrawText(e.Graphics,key,Font,shortcut.ClientRectangle,theme.Accent,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            };
            grid.Controls.Add(shortcut,col+1,i/2);
        }
        card.Append(grid);
        var close=new Button {Text="关闭",DialogResult=DialogResult.OK};
        AcceptButton=CancelButton=close;
        Controls.Add(DialogKit.Stack(1,hero,card,PageLayout.Note("压缩引擎    SharpCompress  ·  7-Zip  ·  KZip"),
            UiLayout.ButtonRow(FlowDirection.RightToLeft,close)));
        MinimumSize=new(570,416);
        SkinHooks.Attach(this,theme);
        DialogKit.Fit(this,640,497);
    }
}
