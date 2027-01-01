using System.Drawing.Drawing2D;

namespace KZip;

internal sealed class SectionHeading(string text) : Label
{
    internal Skin Palette = Skin.BuiltIn[0];

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(Palette.Surface);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        ArchiveArtwork.Tile(g,new(0,Height/2-8,4,16),2,Palette.Accent);
        TextRenderer.DrawText(g,text,Font,new Rectangle(14,0,Width-14,Height),Palette.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class SectionSurface : TableLayoutPanel
{
    internal Skin Palette = Skin.BuiltIn[0];
    internal SectionSurface()
    {
        DoubleBuffered = ResizeRedraw = true;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Padding = new Padding(21,17,21,16);
        Margin = new Padding(0,0,0,14);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Width<2 || Height<2) return;
        var g=e.Graphics;
        g.Clear(Palette.Back);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        ArchiveArtwork.Tile(g,new(1,1,Width-3,Height-3),14,Palette.Surface,Palette.Border);
    }

    internal void Append(Control child)
    {
        int index=RowCount++;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        child.Dock = DockStyle.None;
        child.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        child.Margin = new Padding(0,index==0 ? 0 : 10,0,0);
        if (child is Label {AutoSize:true} note)
        {
            void FitNote() => note.MaximumSize = new Size(Math.Max(220,ClientSize.Width-Padding.Horizontal-5),0);
            ClientSizeChanged += (_,_) => FitNote();
        }
        Controls.Add(child,0,index);
    }

    internal static TableLayoutPanel Build(IEnumerable<Control> content)
    {
        var layout = new SectionStack();
        layout.SuspendLayout();
        SectionSurface? card = null;
        foreach (var child in content)
        {
            if (child is Panel {Tag: "PageSpacer"}) { child.Dispose(); continue; }
            if (child is Label {Tag:"PageHeading"} heading)
            {
                card?.ResumeLayout(false);
                card = null;
                layout.AddHeading(heading);
                continue;
            }
            if (card==null)
            {
                card=new SectionSurface();
                card.SuspendLayout();
                layout.AddCard(card);
            }
            card.Append(child);
        }
        card?.ResumeLayout(false);
        layout.ResumeLayout(false);
        return layout;
    }
}

internal sealed class SectionViewport : Panel
{
    internal SectionViewport()
    {
        DoubleBuffered=true;
        AutoScroll=true;
        Dock=DockStyle.Fill;
        Margin=Padding.Empty;
    }
}

internal sealed class SectionStack : TableLayoutPanel
{
    private Label? _pending;
    internal SectionStack()
    {
        DoubleBuffered = true;
        Dock=DockStyle.Fill;
        AutoScroll=true;
        ColumnCount=1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Margin=Padding.Empty;
        Padding=new Padding(4,2,5,6);
    }
    internal void AddHeading(Label heading) => _pending=heading;
    internal void AddCard(SectionSurface card)
    {
        if (_pending is { } label)
        {
            var title = new SectionHeading(label.Text)
            {
                Height=Math.Max(26,label.Font.Height+3),Font=label.Font,Text=label.Text,
                AccessibleName=label.Text
            };
            label.Dispose();
            card.Append(title);
            _pending=null;
        }
        var row=RowCount++;
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(card,0,row);
    }
}
