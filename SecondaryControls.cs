using System.Drawing.Drawing2D;

namespace KZip;

internal static class SecondaryControls
{
    internal static void Extension(CheckBox box,Func<Skin> palette)
    {
        box.FlatStyle=FlatStyle.Flat;
        box.Cursor=Cursors.Hand;
        bool hot=false;
        box.MouseEnter+=(_,_)=>{hot=true;box.Invalidate();};
        box.MouseLeave+=(_,_)=>{hot=false;box.Invalidate();};
        box.Paint+=(_,e)=>
        {
            var skin=palette();
            var g=e.Graphics;
            g.Clear(skin.Surface);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var bg=Skin.Blend(skin.Surface,skin.Accent,box.Checked?.085f:.025f);
            var border=hot||box.Focused?skin.Accent:box.Checked?bg:skin.Border;
            ArchiveArtwork.Tile(g,new(1,1,box.Width-3,box.Height-3),7,bg,border);
            var color=box.Checked?Skin.Blend(skin.Accent,skin.Text,.16f):skin.Muted;
            if (box.Checked) FieldArt.Check(g,18,box.Height/2,color);
            TextRenderer.DrawText(g,box.Text,box.Font,new Rectangle(32,0,box.Width-32,box.Height),color,
                TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
    }

    internal static void TextCommands(TextBoxBase input,Func<Skin> palette)
    {
        if (input.ContextMenuStrip!=null) return;
        var menu=new ContextMenuStrip();
        ToolStripMenuItem Add(string label,string key,Action action)
        {
            var item=new ToolStripMenuItem(label) { ShortcutKeyDisplayString=key };
            item.Click+=(_,_)=>action();
            menu.Items.Add(item);
            return item;
        }
        var undo=Add("撤销","Ctrl+Z",input.Undo);
        var separator=new ToolStripSeparator();
        menu.Items.Add(separator);
        var cut=Add("剪切","Ctrl+X",input.Cut);
        var copy=Add("复制","Ctrl+C",input.Copy);
        var paste=Add("粘贴","Ctrl+V",input.Paste);
        menu.Items.Add(new ToolStripSeparator());
        var select=Add("全选","Ctrl+A",input.SelectAll);
        menu.Opening+=(_,_) =>
        {
            bool editable=!input.ReadOnly;
            bool masked=input is TextBox t && (t.UseSystemPasswordChar || t.PasswordChar!='\0');
            copy.Available=!masked;
            cut.Available=editable && !masked;
            undo.Available=separator.Available=paste.Available=editable;
            undo.Enabled=input.CanUndo;
            copy.Enabled=cut.Enabled=input.SelectionLength>0;
            select.Enabled=input.TextLength>0;
            paste.Enabled=editable;
        };
        new ArchiveChrome(palette()).StyleCommands(menu);
        input.ContextMenuStrip=menu;
        input.Disposed+=(_,_)=>menu.Dispose();
    }

    internal static void Details(ListView view,Func<Skin> palette)
    {
        view.OwnerDraw=true;
        view.BorderStyle=BorderStyle.None;
        view.HideSelection=false;
        const TextFormatFlags flags=TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        view.DrawColumnHeader+=(_,e)=>
        {
            var skin=palette();
            var g=e.Graphics;
            using var bg=new SolidBrush(Skin.Blend(skin.Surface,skin.Accent,.065f));
            g.FillRectangle(bg,e.Bounds);
            var align=e.Header?.TextAlign==HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(g,e.Header?.Text,view.Font,Rectangle.Inflate(e.Bounds,-9,0),
                skin.Muted,flags|align);
        };
        view.DrawItem+=(_,e)=>e.DrawDefault=false;
        view.DrawSubItem+=(_,e)=>
        {
            if (e.Item is not { } item || e.SubItem is not { } cell) return;
            var g=e.Graphics;
            var skin=palette();
            bool selected=item.Selected;
            using var fill=new SolidBrush(selected ? Skin.Blend(skin.Surface,skin.Accent,.14f) : skin.Surface);
            g.FillRectangle(fill,e.Bounds);
            var r=Rectangle.Inflate(e.Bounds,-9,0);
            if (e.ColumnIndex==0 && view.SmallImageList is { } icons && item.ImageIndex>=0 && item.ImageIndex<icons.Images.Count)
            {
                icons.Draw(g,r.Left,r.Top+(r.Height-icons.ImageSize.Height)/2,item.ImageIndex);
                r.X+=icons.ImageSize.Width+7;
                r.Width-=icons.ImageSize.Width+7;
            }
            if(r.Width<5) return;
            var align=e.Header?.TextAlign==HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            TextRenderer.DrawText(g,cell.Text,view.Font,r,
                selected ? Skin.Blend(skin.Accent,skin.Text,.35f) : e.ColumnIndex==0 ? skin.Text : skin.Muted,flags|align);
        };
    }

    internal static void SchemeList(ListBox list,Func<Skin> palette)
    {
        list.BorderStyle=BorderStyle.None;
        list.DrawMode=DrawMode.OwnerDrawFixed;
        list.ItemHeight=Math.Max(42,AppFont.LineHeight+14);
        list.DrawItem+=(_,e)=>
        {
            if (e.Index<0 || e.Index>=list.Items.Count) return;
            var g=e.Graphics;
            var s=palette();
            bool active=(e.State & DrawItemState.Selected)!=0;
            using var back=new SolidBrush(s.Surface);
            g.FillRectangle(back,e.Bounds);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=Rectangle.Inflate(e.Bounds,-3,-2);
            if(active) ArchiveArtwork.Tile(g,rect,8,Skin.Blend(s.Surface,s.Accent,.13f));
            var name=list.GetItemText(list.Items[e.Index]) ?? "";
            int y=rect.Top+rect.Height/2;
            var scheme=(list.FindForm() as SkinManagerForm)?.Scheme(name) ?? Theme.Parse(name);
            ArchiveArtwork.Tile(g,new(14,y-7,14,14),7,scheme.Accent);
            string label=scheme.Id switch { "Default"=>"系统默认","Dark"=>"深色","LightGray"=>"浅灰","Paper"=>"纸白",_=>scheme.Name };
            TextRenderer.DrawText(g,label,list.Font,new Rectangle(37,rect.Top,Math.Max(1,rect.Width-62),rect.Height),
                active?s.Accent:s.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            if (active) FieldArt.Check(g,rect.Right-15,y,s.Accent);
        };
    }
}
