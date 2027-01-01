using System.Drawing.Drawing2D;

namespace KZip;

internal static class ArchiveArtwork
{
    private static readonly Lazy<Icon> IconResource = new(() =>
    {
        using var stream=typeof(ArchiveArtwork).Assembly.GetManifestResourceStream("KZip.Brand.ico")
            ?? throw new InvalidOperationException("缺少应用图标");
        return new Icon(stream,32,32);
    });
    internal static Icon WindowIcon => IconResource.Value;

    internal static Color Blend(Color a, Color b, float t) =>
        Color.FromArgb(
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));

    internal static Color Rgb(int value) => Color.FromArgb(unchecked((int)0xff000000) | value);

    internal static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    internal static void Tile(Graphics g, RectangleF bounds, float radius, Color fill, Color? border = null)
    {
        using var shape = Round(bounds, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, shape);
        if (border is Color c)
        {
            using var pen = new Pen(c);
            g.DrawPath(pen, shape);
        }
    }

    internal static void Mark(Graphics g, Rectangle r)
    {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TranslateTransform(r.Left,r.Top);
        g.ScaleTransform(r.Width/128f,r.Height/128f);
        using var tile=Round(new RectangleF(2,2,124,124),31);
        using var backdrop=new LinearGradientBrush(new Rectangle(0,0,128,128),Rgb(0x8696ff),Rgb(0x2633bd),56f);
        backdrop.InterpolationColors=new ColorBlend {
            Colors=[Rgb(0x9da7ff),Rgb(0x5965f4),Rgb(0x3b46d3),Rgb(0x252a9a)],
            Positions=[0,.38f,.75f,1] };
        g.FillPath(backdrop,tile);
        using var rim=new Pen(Color.FromArgb(80,232,241,255),1.8f);
        g.DrawPath(rim,tile);
        GraphicsPath Plate(float y)
        {
            var path=new GraphicsPath();
            path.AddLine(23,y-4,57,y-21);
            path.AddBezier(57,y-21,61,y-23,67,y-23,71,y-21);
            path.AddLine(71,y-21,105,y-4);
            path.AddBezier(105,y-4,109,y-2,109,y+2,105,y+4);
            path.AddLine(105,y+4,71,y+21);
            path.AddBezier(71,y+21,67,y+23,61,y+23,57,y+21);
            path.AddLine(57,y+21,23,y+4);
            path.AddBezier(23,y+4,19,y+2,19,y-2,23,y-4);
            path.CloseFigure();
            return path;
        }
        void Layer(int y,int height,int top,int left,int right)
        {
            using var shadow=Plate(y+height+4);
            using var shade=new SolidBrush(Color.FromArgb(65,12,15,102));
            g.FillPath(shade,shadow);
            using var side=new LinearGradientBrush(new Rectangle(20,0,88,1),Rgb(left),Rgb(right),0f);
            side.InterpolationColors=new ColorBlend{Colors=[Rgb(left),Rgb(left),Rgb(right),Rgb(right)],Positions=[0,.43f,.57f,1]};
            for(int i=height;i>0;i-=2)
            {
                using var edge=Plate(y+i);
                g.FillPath(side,edge);
            }
            using var cover=Plate(y);
            using var face=new LinearGradientBrush(new Rectangle(20,y-23,88,46),Rgb(top),Blend(Rgb(top),Rgb(right),.25f),65f);
            g.FillPath(face,cover);
        }
        bool micro=r.Width<26;
        Layer(72,10,0x83fff1,0x44e2d1,0x16bfb9);
        Layer(45,10,0xffffff,0xe2ecff,0xa1bdff);
        var transform=g.Save();
        g.TranslateTransform(64,45);
        g.RotateTransform(-26.565f);
        using var blue=new SolidBrush(Rgb(0x3c47d5));
        if(!micro)
        {
            using var spine=Round(new(-28,-2,56,4),2);
            g.FillPath(blue,spine);
            for(int i=0;i<10;i++)
            {
                float x=-27+i*5.6f;
                g.FillRectangle(blue,x,i%2==0?-5:0,3.4f,5);
            }
        }
        else
        {
            using var line=Round(new(-27,-4,54,8),4);
            g.FillPath(blue,line);
        }
        using var pull=Round(new(-12,-7,22,14),6);
        g.FillPath(blue,pull);
        if(!micro) g.FillEllipse(Brushes.White,-7,-3.5f,7,7);
        g.Restore(transform);
        g.Restore(state);
    }

    internal static Bitmap Banner(Size size, Color accent)
    {
        var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(Point.Empty, size);
        using var clip = Round(new Rectangle(0, 0, size.Width - 1, size.Height - 1), 18);
        using var bg = new LinearGradientBrush(bounds, Blend(Rgb(0x17214e), accent, .24f),
            Blend(Rgb(0x5968ed), accent, .42f), 12f);
        g.FillPath(bg, clip);
        g.SetClip(clip);
        float scale = Math.Min(size.Height / 236f, size.Width / 830f);
        g.TranslateTransform(size.Width * .76f, size.Height * .5f);
        g.ScaleTransform(scale, scale);

        using var glow = new GraphicsPath();
        glow.AddEllipse(-280, -240, 600, 480);
        using var light = new PathGradientBrush(glow) {
            CenterColor = Color.FromArgb(149, 134, 161, 255), SurroundColors = [Color.Transparent]
        };
        g.FillPath(light, glow);
        var state = g.Save();
        g.RotateTransform(-18);
        using var orbit = new Pen(Color.FromArgb(49, Color.White), 1);
        for (int i = 0; i < 4; i++)
            g.DrawEllipse(orbit, -242 - 56*i, -77 - 27*i, 484 + 112*i, 154 + 54*i);
        g.Restore(state);

        void Spark(float x, float y, int radius, int color)
        {
            using var brush = new SolidBrush(Rgb(color));
            float d = radius * .24f;
            g.FillPolygon(brush, new PointF[] { new(x-radius,y), new(x-d,y-d), new(x,y-radius), new(x+d,y-d),
                new(x+radius,y), new(x+d,y+d), new(x,y+radius), new(x-d,y+d) });
        }
        Spark(-145,-50,9,0x8ffff0);
        Spark(140,48,8,0xffde93);
        Spark(93,-79,5,0xffffff);
        Spark(-199,43,4,0xbfdfff);
        using var dot = new SolidBrush(Color.FromArgb(185, Color.White));
        foreach (var p in new Point[] {new(-122,72), new(176,-34), new(117,-18), new(-66,-89), new(-219,-14)})
            g.FillEllipse(dot, p.X, p.Y, 4, 4);

        for (int i = 0; i < 26; i++)
        {
            using var shade = new SolidBrush(Color.FromArgb(7, 10, 15, 92));
            g.FillEllipse(shade, -87-i, 69-i*.45f, 174+i*2, 29+i*.9f);
        }
        void Layer(int y, int top, int left, int right)
        {
            using var edge = new GraphicsPath();
            edge.AddLine(-98,y,-98,y+17);
            edge.AddBezier(-98,y+17,-98,y+23,-95,y+26,-88,y+29);
            edge.AddLine(-88,y+29,-13,y+62);
            edge.AddBezier(-13,y+62,-5,y+66,5,y+66,13,y+62);
            edge.AddLine(13,y+62,88,y+29);
            edge.AddBezier(88,y+29,95,y+26,98,y+23,98,y+17);
            edge.AddLine(98,y+17,98,y);
            edge.CloseFigure();
            using var sides = new LinearGradientBrush(new Rectangle(-99,y,198,68), Color.White, Color.Black, 0f);
            sides.InterpolationColors = new ColorBlend {
                Colors = [Blend(Rgb(left), Color.White, .32f), Rgb(left), Rgb(left), Rgb(right), Rgb(right), Blend(Rgb(right), Color.White, .29f)],
                Positions = [0,.08f,.475f,.54f,.94f,1]
            };
            g.FillPath(sides, edge);
            using var face = new GraphicsPath();
            face.AddBezier(-98,y,-98,y-4,-94,y-7,-88,y-10);
            face.AddLine(-88,y-10,-13,y-43);
            face.AddBezier(-13,y-43,-5,y-47,5,y-47,13,y-43);
            face.AddLine(13,y-43,88,y-10);
            face.AddBezier(88,y-10,101,y-4,101,y+4,88,y+10);
            face.AddLine(88,y+10,13,y+43);
            face.AddBezier(13,y+43,5,y+47,-5,y+47,-13,y+43);
            face.AddLine(-13,y+43,-88,y+10);
            face.AddBezier(-88,y+10,-94,y+7,-98,y+4,-98,y);
            using var cover = new LinearGradientBrush(new Rectangle(-100,y-47,200,94), Rgb(top), Rgb(left), 65f);
            g.FillPath(cover, face);
            using var rim = new Pen(Color.FromArgb(141,Color.White), 1.35f);
            g.DrawPath(rim, face);
            using var led = new Pen(Color.FromArgb(220, Color.White), 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(led, 67,y+28,81,y+22);
        }
        Layer(26,0xb9bbff,0x8880fa,0x5149cf);
        Layer(-12,0xd1fff9,0x53dccf,0x179fae);
        Layer(-50,0xffffff,0xd3e2ff,0x91aff9);

        g.TranslateTransform(0,-50);
        g.ScaleTransform(1,.445f);
        g.RotateTransform(-45);
        Tile(g, new(-70,-13,140,26), 5, Rgb(0x4156d4));
        for (var x = -67; x < 68; x += 8)
        {
            g.FillRectangle(Brushes.White, x,-10,4,11);
            g.FillRectangle(Brushes.White, x+4,0,4,10);
        }
        Tile(g,new(-8,-17,27,34),8,Rgb(0x16246c));
        Tile(g,new(-34,-9,43,21),8,Rgb(0x798de6));
        Tile(g,new(-34,-12,43,21),8,Color.White);
        Tile(g,new(-28,-7,13,11),4,Rgb(0x4156d4));
        return bitmap;
    }
}
