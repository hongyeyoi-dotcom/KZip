namespace KZip;

internal static class ThemeCatalog
{
    private static Color Rgb(int rgb) => Color.FromArgb(255,Color.FromArgb(rgb));

    internal static IEnumerable<Theme> Palettes(Theme basis)
    {
        yield return Palette("KZip.Amber","琥珀",0xF9F6EF,0xFFFEFB,0x392B1B,0x75634D,0x97510B,0xE9E1CF);
        yield return Palette("KZip.Polar","极夜",0x101C23,0x192A35,0xE7F5FA,0xA3BFCD,0x66DAD3,0x304B59);
        yield return Theme.ClassicNavy;
        yield return Palette("KZip.Dusk","暮紫",0x1A1826,0x252235,0xF3EFFD,0xBDB5D6,0xC1A7FF,0x413A58);
        yield return Palette("KZip.Camellia","山茶",0xFBF5F5,0xFFFEFD,0x412631,0x795F69,0xAE365D,0xECDDE0);
        yield return Palette("KZip.Jade","松石",0xF2F8F7,0xFFFFFF,0x143C39,0x526F6C,0x06786C,0xD5E7E4);

        Theme Palette(string id,string name,int bg,int card,int text,int muted,int accent,int border)
        {
            var surface=Rgb(card);
            var dark=surface.GetBrightness()<.5;
            return basis with
            {
                Id=id, Name=name, Back=Rgb(bg), Surface=surface, Input=dark?Rgb(bg):surface,
                Text=Rgb(text), Muted=Rgb(muted), Accent=Rgb(accent), OnAccent=dark?Rgb(bg):Color.White,
                Border=Rgb(border), WindowBorder=Rgb(border), MenuBar=surface, ToolBar=surface,
                Window=basis.Window! with {TitleBarBack=surface,TitleBarText=Rgb(text)},
                Danger=dark?Rgb(0xFF92A4):basis.Danger, Success=dark?Rgb(0x61D9AF):basis.Success
            };
        }
    }
}
