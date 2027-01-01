using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

namespace KZip;

public sealed class SkinManagerForm : Form
{
    private readonly AppSettings _settings;
    private readonly Dictionary<string,Theme> _themes=new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _imports=new(StringComparer.OrdinalIgnoreCase);

    internal Theme Scheme(string id)=>_themes.TryGetValue(id,out var value) ? value : Theme.Parse(id);
    private readonly ListBox _list = new();
    private readonly SkinPreviewPanel _preview = new();
    private readonly Label _detail = new();
    private readonly Button _apply = new();
    private readonly Button _import = new();
    private readonly Button _close = new();

    private readonly Shell _shell;
    private readonly Label _status = new();

    public string? Chosen { get; private set; }

    internal List<string> ListedSkinsForTest => _list.Items.Cast<string>().ToList();

    internal Color PreviewBackColorForTest => _preview.BackColor;

    internal void SelectSkinForTest(string name) => _list.SelectedItem = name;

    internal void ApplySkinForTest(string name)
    {
        _list.SelectedItem = name;
        _apply.PerformClick();
    }

    public SkinManagerForm(AppSettings settings)
    {
        _settings = settings;

        _shell = new Shell(this);
        _shell.Assemble(this);
        SkinHooks.Attach(this,Theme.Parse(settings.Theme));
        DialogKit.Fit(this,900,627);

        var current = Theme.Parse(_settings.Theme).Id;
        var index = _list.Items.IndexOf(current);
        _list.SelectedIndex = index >= 0 ? index : 0;
    }

    private sealed class Shell : FormShell
    {
        private readonly SkinManagerForm _owner;

        public Shell(SkinManagerForm owner) => _owner = owner;

        protected override string Title => "皮肤管理器";

        protected override Size? MinSize => new Size(720, 520);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            o._list.Dock = DockStyle.Fill;
            o._list.IntegralHeight = false;
            o._list.SelectedIndexChanged += (_, _) => o.ShowPreview(o._list.SelectedItem as string);
            foreach(var theme in ThemeStore.All)
                if(o._themes.TryAdd(theme.Id,theme)) o._list.Items.Add(theme.Id);

            o._preview.Dock = DockStyle.Fill;
            o._detail.AutoSize = true;
            o._detail.MaximumSize = new Size(int.MaxValue, 0);
            o._detail.ForeColor = SystemColors.GrayText;

            o._apply.Text = "应用";
            o._apply.Click+=(_,_)=>o.ApplySelected();
            o._import.Text = "导入...";
            o._import.Click += (_, _) => o.OnImportClick(o._import, EventArgs.Empty);

            o._close.Text = "关闭";
            o._close.DialogResult = DialogResult.Cancel;
            o.AcceptButton = o._apply;

            o._status.AutoSize = true;
            o._status.MaximumSize = new Size(int.MaxValue, 0);

            return [DialogKit.Stack(0,TwoColumns(
                    LeftColumn(PageLayout.Heading("配色方案"), o._list),
                    RightColumn(o._preview, o._detail)),
                UiLayout.ButtonRow(FlowDirection.RightToLeft, o._close, o._import, o._apply),
                o._status)];
        }

        private static Control LeftColumn(Control heading, Control list)
        {
            var tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
            };
            tlp.ColumnStyles.Clear();
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            tlp.RowStyles.Clear();
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tlp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            heading.Dock = DockStyle.Top;
            heading.Margin = new Padding(0, 0, 0, UiMetrics.Gap / 2);
            tlp.Controls.Add(heading, 0, 0);
            tlp.Controls.Add(list, 0, 1);
            return tlp;
        }

        private static Control RightColumn(Control preview, Control detail)
        {
            var tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
            };
            tlp.ColumnStyles.Clear();
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            tlp.RowStyles.Clear();
            tlp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            detail.Margin = new Padding(0, UiMetrics.Gap, 0, 0);
            tlp.Controls.Add(preview, 0, 0);
            tlp.Controls.Add(detail, 0, 1);
            return tlp;
        }

        private static Control TwoColumns(Control left, Control right)
        {
            var tlp = new TableLayoutPanel
            {
                Dock = DockStyle.None,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                ColumnCount = 2,
                RowCount = 1,
                MinimumSize = new Size(0, 320),
                Margin = new Padding(0, 0, 0, UiMetrics.Gap),
            };
            tlp.ColumnStyles.Clear();
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(236,AppFont.LineHeight*9)));
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            tlp.RowStyles.Clear();
            tlp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            left.Dock = DockStyle.Fill;
            left.Margin = new Padding(0, 0, UiMetrics.Gap * 2, 0);
            right.Dock = DockStyle.Fill;
            right.Margin = new Padding(0);

            tlp.Controls.Add(left, 0, 0);
            tlp.Controls.Add(right, 1, 0);
            return tlp;
        }
    }

    private void ShowPreview(string? name)
    {
        if (name is null)
        {
            return;
        }

        var theme=Scheme(name);
        _preview.ApplyTheme(theme);
        _detail.Text=$"{theme.Name}    ·    强调色 #{theme.Accent.ToArgb() & 0xffffff:X6}    ·    {(theme.BuiltIn?"内置主题":"自定义主题")}";
    }

    private void ApplySelected()
    {
        if(_list.SelectedItem is not string id) return;
        var theme=Scheme(id);
        if(_imports.Contains(id))
        {
            try { ThemeStore.Save(theme); }
            catch(Exception ex)
            {
                AppNotice.Show(this,ex.Message,"主题保存失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            _imports.Remove(id);
        }
        Chosen=id;
        _settings.SelectTheme(id);
        SkinHooks.Attach(this,theme);
        _status.Text=$"已切换到「{theme.Name}」。";
        DialogResult=DialogResult.OK;
    }

    private string PreviewXml(string path)
    {
        var skin=LoadSkinFile(path);
        var id="Imported-"+Guid.NewGuid().ToString("N");
        var theme=Theme.FromSkin(skin) with {Id=id,BuiltIn=false};
        _themes.Add(id,theme);
        _imports.Add(id);
        _list.Items.Add(id);
        _list.SelectedItem=id;
        _status.Text=$"正在预览「{skin.Name}」，应用后保存为新主题。";
        return id;
    }

    private void OnImportClick(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择皮肤文件（XML）",
            Filter = "皮肤文件|*.skin.xml;*.xml|所有文件|*.*",
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            PreviewXml(dialog.FileName);
        }
        catch (Exception ex)
        {
            AppNotice.Show(this, $"导入失败：{ex.Message}", "KZip",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    public static Skin LoadSkinFile(string path)
    {
        var doc = XDocument.Load(path);
        var palette = doc.Descendants("Palette").FirstOrDefault()
                      ?? throw new InvalidDataException("文件里没有 <Palette> 节点。");

        var fallback = Skin.BuiltIn[0];
        var get = (string key, Color defaultValue) =>
        {
            var raw = palette.Element(key)?.Value;
            return TryParseColor(raw, out var color) ? color : defaultValue;
        };

        return new Skin
        {
            Name = palette.Attribute("name")?.Value ?? Path.GetFileNameWithoutExtension(path),
            Back = get("BackColor", fallback.Back),
            Text = get("ForeColor", fallback.Text),
            Surface = get("Surface", fallback.Surface),
            Input = get("Input", fallback.Input),
            Accent = get("Accent", fallback.Accent),
            OnAccent = get("AccentFore", fallback.OnAccent),
            Muted = get("Muted", fallback.Muted),
            Danger = get("Danger", fallback.Danger),
            Success = get("Success", fallback.Success),
            Border = get("Border", fallback.Border),
        };
    }

    private static bool TryParseColor(string? raw, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            color = raw.Trim().StartsWith('#')
                ? ColorTranslator.FromHtml(raw.Trim())
                : Color.FromName(raw.Trim());
            return color.ToArgb() != 0 || raw.Trim().Equals("Black", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}

internal sealed class SkinPreviewPanel : Panel
{
    private Theme _draft = Theme.InkNavy;
    public SkinPreviewPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = "主题效果预览";
    }

    public void ApplyTheme(Theme theme)
    {
        _draft = theme;
        BackColor = Color.FromArgb(255,theme.Back);
        ForeColor = theme.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 80 || Height < 40) return;
        var t = _draft;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? t.Back);
        var rect = Rectangle.Inflate(ClientRectangle,-2,-2);
        using var path = ArchiveArtwork.Round(rect,12);
        g.SetClip(path);
        BackdropPainter.Paint(g,rect,t);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        if (Height > 220)
        {
            DrawSample(g,t,flags);
            g.ResetClip();
            using var frame = new Pen(t.Border);
            g.DrawPath(frame,path);
            return;
        }
        int y = Height/2;
        int w = Width > 650 ? Width / 3 : Width-24;
        ArchiveArtwork.Tile(g,new(13,y-42,w,84),10,t.Surface,t.Border);
        using var bold = AppFont.Title;
        TextRenderer.DrawText(g,"效果预览",bold,new Rectangle(27,y-37,w-25,34),t.Text,flags);
        TextRenderer.DrawText(g,t.Name,Font,new Rectangle(27,y,w-24,32),t.Muted,flags);
        if (Width > 650)
        {
            var style = t.Toolbar ?? ToolbarStyle.Default;
            var buttons = t.Button ?? ButtonStyle.Default;
            int side = Math.Clamp(style.IconSize,14,42);
            for (int i=0;i<3;i++)
            {
                var tool = new[]{ToolIcons.ToolIcon.Open,ToolIcons.ToolIcon.New,ToolIcons.ToolIcon.Extract}[i];
                int x= w+72+i*67;
                g.DrawImageUnscaled(ToolIcons.Get(tool,t.Text,side,style.IconSet),x-side/2,y-side/2-(style.ShowText ? 12:0));
                if (style.ShowText) TextRenderer.DrawText(g,new[]{"打开","新建","解压"}[i],Font,
                    new Rectangle(x-32,y+10,64,28),t.Text,flags|TextFormatFlags.HorizontalCenter);
            }
            for(int i=0;i<2;i++)
            {
                bool primary = i==1;
                var b = new Rectangle(Width-241+i*110,y-21,100,42);
                Color ink = primary ? t.OnAccent : t.Text;
                MaterialRenderer.PaintBackground(g,b,buttons.ResolveRadius(b.Height),buttons.ResolveMaterial(),
                    primary ? t.Accent : t.Surface,ink,t.Border,t.Back,primary,false,false,this);
                TextRenderer.DrawText(g,primary ? "确定" : "取消",Font,b,ink,flags|TextFormatFlags.HorizontalCenter);
            }
        }
        g.ResetClip();
        using var edge = new Pen(t.Border);
        g.DrawPath(edge,path);
    }

    private void DrawSample(Graphics g,Theme t,TextFormatFlags flags)
    {
        int x=24, w=Width-2*x, y=Math.Max(16,(Height-300)/2);
        ArchiveArtwork.Tile(g,new(x,y,w,300),14,t.Surface,t.Border);
        ArchiveArtwork.Mark(g,new Rectangle(x+22,y+23,36,36));
        using var heading=AppFont.Title;
        TextRenderer.DrawText(g,t.Name,heading,new Rectangle(x+70,y+18,w-100,44),t.Text,flags);
        TextRenderer.DrawText(g,"设计资料.zip",Font,new Rectangle(x+23,y+83,w-45,32),t.Text,flags);
        TextRenderer.DrawText(g,"8 个文件    ·    68.7 MB / 119.2 MB",Font,new Rectangle(x+23,y+117,w-43,32),t.Muted,flags);
        ArchiveArtwork.Tile(g,new(x+24,y+165,w-48,9),5,t.Border);
        ArchiveArtwork.Tile(g,new(x+24,y+165,(w-48)*.58f,9),5,t.Accent);
        var center=flags|TextFormatFlags.HorizontalCenter;
        for(int i=0;i<2;i++)
        {
            var r=new Rectangle(x+w-244+112*i,y+226,101,40);
            ArchiveArtwork.Tile(g,r,9,i==0?t.Input:t.Accent,t.Border);
            TextRenderer.DrawText(g,i==0?"取消":"暂停",Font,r,i==0?t.Text:t.OnAccent,center);
        }
    }
}
