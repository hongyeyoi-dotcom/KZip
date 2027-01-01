namespace KZip;

internal static class WindowMetrics
{
    internal const int DesignDpi = 120;
    internal static int Px(int dip,int dpi)=>Rescale(dip,96,dpi);
    internal static int Rescale(int pixels,int fromDpi,int toDpi)
    {
        if(fromDpi<=0 || toDpi<=0 || fromDpi==toDpi) return pixels;
        return (int)Math.Clamp(Math.Round((double)pixels*toDpi/fromDpi,MidpointRounding.AwayFromZero),0,int.MaxValue);
    }
}
