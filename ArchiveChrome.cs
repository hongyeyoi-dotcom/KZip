using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class ArchiveChrome(Skin skin) : ToolStripProfessionalRenderer(new MainForm.SkinColorTable(skin))
{
    internal static void StyleToolbar(ToolStrip strip, ToolbarStyle style, Font font, bool horizontal)
    {
        strip.SuspendLayout();
        strip.Font = font;
        strip.OverflowButton.AccessibleName = "更多命令";
        strip.OverflowButton.ToolTipText = "更多命令";
        int dpi = strip.FindForm()?.DeviceDpi ?? strip.DeviceDpi;
        int P(int value) => WindowMetrics.Rescale(value,WindowMetrics.DesignDpi,dpi);
        strip.Padding = new Padding(P(10),P(3),P(8),P(3));
        int size = P(Math.Clamp(style.IconSize, 12, 64));
        int label = style.ShowText ? font.Height : 0;
        int height = Math.Max(P(style.Height), (horizontal ? Math.Max(size,label) : size + label) + P(18));
        strip.ImageScalingSize = new Size(size,size);
        strip.MinimumSize = new Size(0,height);
        foreach (ToolStripItem item in strip.Items)
        {
            if (item is ToolStripSeparator separator) separator.Available = style.ShowSeparator;
            if (item is not ToolStripButton button) continue;
            button.DisplayStyle = style.ShowText ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image;
            button.TextImageRelation = horizontal ? TextImageRelation.ImageBeforeText : TextImageRelation.ImageAboveText;
            int text = style.ShowText ? TextRenderer.MeasureText(button.Text,font).Width : 0;
            int width = horizontal ? size + text + P(21) : Math.Max(size + P(24),text + P(18));
            button.Margin = new Padding(1,1,1,1);
            button.AutoSize = false;
            button.Size = new Size(width, height - P(10));
        }
        strip.ResumeLayout(true);
    }

    internal void StyleCommands(ToolStripDropDown drop)
    {
        drop.SuspendLayout();
        drop.Renderer = this;
        drop.BackColor = skin.Surface;
        drop.ForeColor = skin.Text;
        drop.ShowItemToolTips = true;
        drop.DropShadowEnabled = false;
        if (drop is ToolStripDropDownMenu menu)
        {
            menu.ShowImageMargin = false;
            menu.ShowCheckMargin = false;
            menu.Padding = new Padding(1,8,1,8);
        }
        drop.Opening -= MeasurePopup;
        drop.Opening += MeasurePopup;
        drop.ItemAdded -= StyleAddedItem;
        drop.ItemAdded += StyleAddedItem;
        foreach (ToolStripItem item in drop.Items) StyleCommand(item);
        PopupFrame.Attach(drop);
        drop.ResumeLayout(true);
    }

    private static void MeasurePopup(object? sender,System.ComponentModel.CancelEventArgs args)
    {
        if (sender is not ToolStripDropDownMenu menu) return;
        var options = menu.Items.OfType<ToolStripMenuItem>().Where(i=>i.Available).ToArray();
        if (options.Length==0) return;
        bool select = options[0] is ChoiceOption;
        int width = select ? menu.MinimumSize.Width : 274;
        foreach(var item in options)
        {
            var name = (item.Text ?? "").Split("    —    ")[0];
            var label = TextRenderer.MeasureText(name,item.Font).Width;
            int extra = select ? 65 : item.ShortcutKeys!=Keys.None ? 171 : 106;
            width = Math.Max(width,label+extra);
        }
        width = Math.Min(width,Math.Max(180,Screen.FromPoint(Cursor.Position).WorkingArea.Width-30));
        menu.SuspendLayout();
        menu.MinimumSize = new Size(width,0);
        foreach (var item in options)
        {
            item.AutoSize = false;
            item.Margin = new Padding(0,item==options[0] ? 5 : 0,0,item==options[^1] ? 5 : 0);
            item.Padding = Padding.Empty;
            item.Size = new Size(width-2,Math.Max(38,item.Font.Height+(select ? 14 : 23))+
                (item.Text?.Contains("    —    ") == true ? 12 : 0));
        }
        menu.ResumeLayout(true);
    }

    private static void StyleAddedItem(object? sender,ToolStripItemEventArgs e)
    {
        if (sender is ToolStripDropDown { Renderer: ArchiveChrome renderer } && e.Item != null)
            renderer.StyleCommand(e.Item);
    }

    private void StyleCommand(ToolStripItem item)
    {
        item.ForeColor = skin.Text;
        if (item is not ToolStripMenuItem command) return;
        bool choice = command is ChoiceOption;
        command.Padding = choice ? new Padding(10,7,20,7) : new Padding(34,11,25,11);
        if (command.HasDropDownItems) StyleCommands(command.DropDown);
    }

    private static string GlyphFor(string text)
    {
        if (text.Contains("    —    ")) return "\uE8B7";
        return text switch
        {
            _ when text.StartsWith("打开") => "\uE8E5",
            _ when text.StartsWith("新建") => "\uE710",
            _ when text.StartsWith("最近") => "\uE81C",
            _ when text.StartsWith("关闭") => "\uE711",
            _ when text.StartsWith("退出") => "\uE7E8",
            _ when text.StartsWith("属性") || text.StartsWith("关于") => "\uE946",
            _ when text.StartsWith("智能") => "\uE945",
            _ when text.StartsWith("解压") || text.StartsWith("用 7") => "\uE896",
            _ when text.StartsWith("测试") => "\uE73E",
            _ when text.StartsWith("添加") => "\uE8F4",
            _ when text.StartsWith("删除") || text.StartsWith("清") => "\uE74D",
            _ when text.StartsWith("设置") => "\uE713",
            _ when text.StartsWith("皮肤") => "\uE790",
            _ when text.StartsWith("修复") => "\uE90F",
            _ when text.StartsWith("密码") => "\uE72E",
            _ when text.StartsWith("合并") => "\uE8B1",
            _ when text.StartsWith("刷新") => "\uE72C",
            _ when text.Contains("选") => "\uE762",
            _ when text.Contains("注释") => "\uE90A",
            _ when text.StartsWith("剪切") => "\uE8C6",
            _ when text.StartsWith("撤销") => "\uE7A7",
            _ when text.StartsWith("粘贴") => "\uE77F",
            _ when text.Contains("复制") => "\uE8C8",
            _ => "\uE8A0"
        };
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) e.Graphics.Clear(skin.Surface);
        else
        {
            base.OnRenderToolStripBackground(e);
            if (e.ToolStrip is MotionMenuStrip menu) menu.DrawHighlight(e.Graphics,skin);
        }
    }

    private const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
        | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool popup = e.ToolStrip is ToolStripDropDown;
        var item = e.Item;
        bool hot = (item.Selected || item.Pressed) && item.Enabled;
        int w = popup ? Math.Min(item.Width,e.ToolStrip!.Width-item.Bounds.X-1) : item.Width, h = item.Height;
        var bg = popup ? skin.Surface : skin.EffectiveMenuBar;
        var selected = item is ChoiceOption { Active: true };
        var accent = Skin.Blend(skin.Accent,skin.Text,.12f);
        if ((hot || selected) && e.ToolStrip is not MotionMenuStrip)
        {
            ArchiveArtwork.Tile(g,new(popup ? 6 : 3,1,w-(popup ? 12 : 6),h-2),9,
                Skin.Blend(bg,skin.Accent, hot ? .125f : .075f));
        }
        if (!popup || item is not ToolStripMenuItem command) { g.Restore(state); return; }
        var text = (command.Text ?? "").Replace("&&","&").Replace("...","…");
        var ink = !command.Enabled ? Skin.Blend(skin.Muted,skin.Surface,.33f) :
            selected || hot ? accent : skin.Text;
        if (command is ChoiceOption)
        {
            TextRenderer.DrawText(g,text,command.Font,new Rectangle(19,0,Math.Max(1,w-62),h),ink,Line);
            if (selected) FieldArt.Check(g,w-28,h/2,accent);
            g.Restore(state);
            return;
        }
        bool danger = text.StartsWith("删除") || text.StartsWith("清空");
        var glyphInk = command.Enabled ? (danger ? skin.Danger : accent) : ink;
        if (item.Image == null && !command.Checked)
        {
            int d = Math.Min(29,h-6);
            ArchiveArtwork.Tile(g,new(13,(h-d)/2,d,d),8,
                Skin.Blend(bg,glyphInk,hot ? .14f : .075f));
            using var glyph = new Font("Segoe MDL2 Assets",16,GraphicsUnit.Pixel);
            TextRenderer.DrawText(g,GlyphFor(text),glyph,new Rectangle(13,0,d,h),glyphInk,
                Line|TextFormatFlags.HorizontalCenter);
        }
        else if (command.Checked) FieldArt.Check(g,27,h/2,glyphInk);
        int right = w-18;
        if (command.HasDropDownItems)
        {
            FieldArt.Chevron(g,right-5,h/2,hot ? accent : skin.Muted,true);
            right -= 23;
        }
        else if (command.ShowShortcutKeys && (command.ShortcutKeys != Keys.None || !string.IsNullOrEmpty(command.ShortcutKeyDisplayString)))
        {
            var key = command.ShortcutKeyDisplayString;
            if (string.IsNullOrEmpty(key)) key = new KeysConverter().ConvertToString(command.ShortcutKeys);
            using var font = new Font("Segoe UI",Math.Max(12,command.Font.Height*.64f),GraphicsUnit.Pixel);
            var size = TextRenderer.MeasureText(g,key,font,new Size(1000,100),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
            int width = size.Width + 18;
            int height = Math.Min(h-6, size.Height+5);
            var chip = new Rectangle(right-width,(h-height)/2,width,height);
            ArchiveArtwork.Tile(g,chip,6,Skin.Blend(skin.Surface,skin.Muted,.085f));
            TextRenderer.DrawText(g,key,font,chip,skin.Muted,Line|TextFormatFlags.HorizontalCenter);
            right -= width+15;
        }
        var label = new Rectangle(54,0,Math.Max(1,right-54),h);
        if (text.Split("    —    ") is [string name,string path])
        {
            using var small = new Font(command.Font.FontFamily,Math.Max(12,command.Font.Height*.62f),GraphicsUnit.Pixel);
            TextRenderer.DrawText(g,name,command.Font,new Rectangle(54,1,label.Width,h/2+1),ink,Line);
            TextRenderer.DrawText(g,path,small,new Rectangle(54,h/2,label.Width,h/2-2),skin.Muted,Line);
        }
        else TextRenderer.DrawText(g,text,command.Font,label,danger && command.Enabled ? skin.Danger : ink,Line);
        g.Restore(state);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        if (e.Item is ToolStripMenuItem && e.Item.Owner is ToolStripDropDown) return;
        e.ArrowColor = skin.Muted;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown && e.Item is ToolStripMenuItem) return;
        if (e.ToolStrip is MenuStrip)
        {
            if (e.Item.Selected || e.Item.Pressed) e.TextColor = skin.Accent;
            if (!Control.ModifierKeys.HasFlag(Keys.Alt) && e.Text is { } caption &&
                caption.IndexOf("(&",StringComparison.Ordinal) is int i && i > 0)
            {
                e.Text = caption[..i];
                e.TextFormat |= TextFormatFlags.HorizontalCenter;
            }
        }
        base.OnRenderItemText(e);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown drop)
        {
            using var edge = new Pen(skin.Border);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var outline = ArchiveArtwork.Round(new(0.5f,0.5f,drop.Width-1.5f,drop.Height-1.5f),PopupFrame.Radius);
            e.Graphics.DrawPath(edge,outline);
            return;
        }
        if (e.ToolStrip is not (StatusStrip or MenuStrip)) return;
        int y = e.ToolStrip is StatusStrip ? 0 : e.ToolStrip.Height - 1;
        using var p = new Pen(skin.Border);
        e.Graphics.DrawLine(p,0,y,e.ToolStrip.Width,y);
    }

    protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = e.Item.Width, h = e.Item.Height;
        var fill = Skin.Blend(skin.EffectiveToolBar, skin.Accent,
            e.Item.Pressed ? .24f : e.Item.Selected ? .17f : .09f);
        ArchiveArtwork.Tile(g,new(0,h/2-16,w-1,32),6,fill);
        using var dot = new SolidBrush(skin.Accent);
        for (int offset = -6; offset <= 6; offset += 6)
            g.FillEllipse(dot, (w-4)/2f, h/2f + offset-1.5f, 3, 3);
        g.Restore(state);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
    {
        bool extract = e.Item.Tag is ToolIcons.ToolIcon.Extract;
        if (!extract && !e.Item.Selected && !e.Item.Pressed) return;
        var state = e.Graphics.Save();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var color = Skin.Blend(skin.EffectiveToolBar,skin.Accent,e.Item.Pressed ? .23f : e.Item.Selected ? .16f : .10f);
        ArchiveArtwork.Tile(e.Graphics,new(1,1,e.Item.Width-2,e.Item.Height-2),8,color);
        e.Graphics.Restore(state);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        if (!e.Vertical)
        {
            using var rule = new Pen(skin.Border);
            e.Graphics.DrawLine(rule,18,e.Item.Height/2,e.Item.Width-18,e.Item.Height/2);
            return;
        }
        using var pen = new Pen(skin.Border);
        int x = e.Item.Width/2;
        e.Graphics.DrawLine(pen,x,9,x,e.Item.Height-9);
    }
}
