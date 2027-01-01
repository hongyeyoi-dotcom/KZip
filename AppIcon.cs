using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KZip;

internal static class AppIcon
{
    public static readonly int[] Sizes = { 16, 24, 32, 48, 64, 128, 256 };

    public static void WriteIco(string path)
    {
        var pngs = new List<(int Size, byte[] Data)>();
        foreach (var size in Sizes)
        {
            using var bmp = Render(size);
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            pngs.Add((size, ms.ToArray()));
        }

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);

        w.Write((short)0);
        w.Write((short)1);
        w.Write((short)pngs.Count);

        var offset = 6 + 16 * pngs.Count;
        foreach (var (size, data) in pngs)
        {
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(data.Length);
            w.Write(offset);
            offset += data.Length;
        }

        foreach (var (_, data) in pngs)
        {
            w.Write(data);
        }
    }

    public static Bitmap Render(int size)
    {
        var bitmap=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g=Graphics.FromImage(bitmap);
        ArchiveArtwork.Mark(g,new Rectangle(0,0,size,size));
        return bitmap;
    }

    private const uint RtGroupIcon = 14;
    private const uint RtIcon = 3;
    private const ushort LangId = 0x0409;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr BeginUpdateResource(string fileName, bool deleteExistingResources);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool UpdateResource(IntPtr hUpdate, IntPtr type, IntPtr name, ushort language, byte[] data, uint dataSize);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool EndUpdateResource(IntPtr hUpdate, bool discardChanges);

    public static void ApplyToExe(string exePath, string icoPath)
    {
        var entries = ReadIco(icoPath);
        if (entries.Count == 0)
        {
            throw new InvalidDataException("ico 里没有任何图片。");
        }

        byte[] headBytes;
        using (var head = new MemoryStream())
        {
            using (var w = new BinaryWriter(head))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)entries.Count);
                for (var i = 0; i < entries.Count; i++)
                {
                    var (size, data) = entries[i];
                    w.Write((byte)(size >= 256 ? 0 : size));
                    w.Write((byte)(size >= 256 ? 0 : size));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(data.Length);
                    w.Write((short)(i + 1));
                }
            }

            headBytes = head.ToArray();
        }

        var hUpdate = BeginUpdateResource(exePath, false);
        if (hUpdate == IntPtr.Zero)
        {
            throw new IOException($"BeginUpdateResource 失败，Win32 错误 {Marshal.GetLastWin32Error()}。exe 可能正在运行。");
        }

        try
        {
            if (!UpdateResource(hUpdate, new IntPtr(RtGroupIcon), new IntPtr(1), LangId,
                    headBytes, (uint)headBytes.Length))
            {
                throw new IOException($"写入 RT_GROUP_ICON 失败，Win32 错误 {Marshal.GetLastWin32Error()}。");
            }

            for (var i = 0; i < entries.Count; i++)
            {
                if (!UpdateResource(hUpdate, new IntPtr(RtIcon), new IntPtr(i + 1), LangId,
                        entries[i].Data, (uint)entries[i].Data.Length))
                {
                    throw new IOException($"写入 RT_ICON #{i + 1} 失败，Win32 错误 {Marshal.GetLastWin32Error()}。");
                }
            }
        }
        finally
        {
            EndUpdateResource(hUpdate, false);
        }
    }

    public static List<(int Size, byte[] Data)> ReadIco(string icoPath)
    {
        var result = new List<(int, byte[])>();
        var bytes = File.ReadAllBytes(icoPath);
        if (bytes.Length < 6)
        {
            throw new InvalidDataException("文件太小，不是 ico。");
        }

        var count = BitConverter.ToInt16(bytes, 4);
        var type = BitConverter.ToInt16(bytes, 2);
        if (type != 1)
        {
            throw new InvalidDataException($"不是图标（type={type}）。");
        }

        for (var i = 0; i < count; i++)
        {
            var e = 6 + 16 * i;
            var w = bytes[e];
            var h = bytes[e + 1];
            var len = BitConverter.ToInt32(bytes, e + 8);
            var off = BitConverter.ToInt32(bytes, e + 12);
            result.Add((w == 0 ? 256 : w, bytes[off..(off + len)]));
        }

        return result;
    }

    public static (List<string> Lines, bool Ok) VerifyExe(string exePath)
    {
        var lines = new List<string>();
        var ok = true;

        byte[] buf;
        try
        {
            buf = File.ReadAllBytes(exePath);
        }
        catch (Exception ex)
        {
            return (new List<string> { "  read failed: " + ex.Message }, false);
        }

        var peOff = BitConverter.ToInt32(buf, 0x3C);
        var coff = peOff + 4;
        var numSec = BitConverter.ToUInt16(buf, coff + 2);
        var optSize = BitConverter.ToUInt16(buf, coff + 16);
        var opt = coff + 20;
        var magic = BitConverter.ToUInt16(buf, opt);
        var ddOff = opt + (magic == 0x20B ? 112 : 96);
        var rsrcRva = BitConverter.ToInt32(buf, ddOff + 2 * 8);
        if (rsrcRva == 0)
        {
            return (new List<string> { "  .rsrc data directory is empty" }, false);
        }

        var secTbl = opt + optSize;
        var rsrcFo = -1;
        for (var i = 0; i < numSec; i++)
        {
            var s = secTbl + i * 40;
            var va = BitConverter.ToInt32(buf, s + 12);
            var vs = BitConverter.ToInt32(buf, s + 8);
            var fa = BitConverter.ToInt32(buf, s + 20);
            var rs = BitConverter.ToInt32(buf, s + 16);
            if (rsrcRva >= va && rsrcRva < va + Math.Max(vs, rs))
            {
                rsrcFo = fa + (rsrcRva - va);
            }
        }

        if (rsrcFo < 0)
        {
            return (new List<string> { "  .rsrc section not found" }, false);
        }

        var rootNamed = BitConverter.ToUInt16(buf, rsrcFo + 12);
        var rootIds = BitConverter.ToUInt16(buf, rsrcFo + 14);
        if (rootNamed + rootIds == 0)
        {
            return (new List<string> { "  resource directory is empty (icon not embedded)" }, false);
        }

        var groupOff = -1;
        var e0 = rsrcFo + 16;
        for (var i = 0; i < rootNamed + rootIds; i++)
        {
            var id = BitConverter.ToInt32(buf, e0 + i * 8);
            var off = BitConverter.ToInt32(buf, e0 + i * 8 + 4);
            if (id == RtGroupIcon)
            {
                groupOff = rsrcFo + (off & 0x7FFFFFFF);
            }
        }

        if (groupOff < 0)
        {
            return (new List<string> { "  RT_GROUP_ICON missing" }, false);
        }

        var l1Named = BitConverter.ToUInt16(buf, groupOff + 12);
        var l1Ids = BitConverter.ToUInt16(buf, groupOff + 14);
        var l1 = groupOff + 16;
        var pick = -1;
        for (var i = 0; i < l1Named + l1Ids; i++)
        {
            var id = BitConverter.ToInt32(buf, l1 + i * 8);
            var off = BitConverter.ToInt32(buf, l1 + i * 8 + 4);
            if (id == 1)
            {
                pick = rsrcFo + (off & 0x7FFFFFFF);
            }
        }

        if (pick < 0)
        {
            return (new List<string> { "  RT_GROUP_ICON id=1 missing" }, false);
        }

        var l2Named = BitConverter.ToUInt16(buf, pick + 12);
        var l2Ids = BitConverter.ToUInt16(buf, pick + 14);
        var l2 = pick + 16;
        var dataEntry = -1;
        for (var i = 0; i < l2Named + l2Ids; i++)
        {
            var off = BitConverter.ToInt32(buf, l2 + i * 8 + 4);
            if ((off & 0x80000000) == 0)
            {
                dataEntry = rsrcFo + off;
            }
        }

        if (dataEntry < 0)
        {
            return (new List<string> { "  GRPICONDIR data entry missing" }, false);
        }

        var groupRva = BitConverter.ToInt32(buf, dataEntry);
        var groupSize = BitConverter.ToInt32(buf, dataEntry + 4);
        var groupAt = rsrcFo + (groupRva - rsrcRva);

        var reserved = BitConverter.ToUInt16(buf, groupAt);
        var type = BitConverter.ToUInt16(buf, groupAt + 2);
        var count = BitConverter.ToUInt16(buf, groupAt + 4);
        lines.Add($"  GRPICONDIR reserved={reserved} type={type} count={count} size={groupSize}");

        if (reserved != 0 || type != 1)
        {
            lines.Add("  ** header invalid: reserved must be 0 and type must be 1 **");
            ok = false;
        }

        var seen = new List<int>();
        for (var i = 0; i < count && i < 32; i++)
        {
            var e = groupAt + 6 + i * 16;
            var w = buf[e];

            var bytesInRes = BitConverter.ToInt32(buf, e + 8);
            var entryId = BitConverter.ToUInt16(buf, e + 12);
            var size = w == 0 ? 256 : w;
            seen.Add(size);

            var iconOk = entryId >= 1 && entryId <= 255;
            var idOk = entryId == i + 1;
            var good = iconOk && idOk && bytesInRes > 0;
            if (!good)
            {
                ok = false;
            }

            lines.Add($"    {size,3}px  nID={entryId,3} bytes={bytesInRes,7}  {(good ? "ok" : "** BAD: nID must be " + (i + 1) + " **")}");
        }

        foreach (var want in Sizes)
        {
            if (!seen.Contains(want))
            {
                lines.Add($"    {want,3}px  MISSING");
                ok = false;
            }
        }

        return (lines, ok);
    }

    private static int CountOpaque(Bitmap bmp)
    {
        var n = 0;
        for (var y = 0; y < bmp.Height; y++)
        {
            for (var x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 128)
                {
                    n++;
                }
            }
        }

        return n;
    }
}
