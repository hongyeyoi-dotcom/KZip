using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using SharpCompress.Archives;
using ComIDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace KZip;

internal static class NativeDrag
{
    public const uint DropEffectCopy = 1;
    public const int SOK = 0;
    public const int DragDropSDrop = 0x00040100;
    public const int DragDropSCancel = 0x00040101;
    public const int DragDropSUseDefaultCursors = 0x00040102;

    [DllImport("ole32.dll", PreserveSig = true)]
    private static extern int DoDragDrop(IntPtr pDataObj, IntPtr pDropSource, uint dwOKEffects, out uint pdwEffect);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern IntPtr GlobalFree(IntPtr hMem);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint RegisterClipboardFormat(string lpszFormat);

    internal const uint GMemMoveable = 0x0002;
    internal const uint GMemZeroInit = 0x0040;
    internal const uint GMemShare = 0x2000;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int nVirtKey);

    [StructLayout(LayoutKind.Sequential)]
    internal struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out ScreenPoint point);

    private const int VkLButton = 0x01;
    private const int VkEscape = 0x1B;

    public static uint DoDragDrop(ComIDataObject dataObject, uint allowedEffects)
    {
        return DoDragDrop(dataObject, allowedEffects, out _);
    }

    public static uint DoDragDrop(ComIDataObject dataObject, uint allowedEffects, out DropSource source)
    {
        Application.OleRequired();
        var dataPtr = IntPtr.Zero;
        var sourcePtr = IntPtr.Zero;
        source = new DropSource();
        try
        {
            dataPtr = Marshal.GetComInterfaceForObject(dataObject, typeof(ComIDataObject));
            sourcePtr = Marshal.GetComInterfaceForObject(source, typeof(IDropSource));
            var hr = DoDragDrop(dataPtr, sourcePtr, allowedEffects, out var effect);
            DndLog.Write($"ole32.DoDragDrop hr=0x{hr:X8} effect={effect}");

            return hr == 0 || hr == DragDropSDrop ? effect : 0;
        }
        finally
        {
            if (sourcePtr != IntPtr.Zero)
            {
                Marshal.Release(sourcePtr);
            }

            if (dataPtr != IntPtr.Zero)
            {
                Marshal.Release(dataPtr);
            }
        }
    }

    [ComImport]
    [Guid("00000121-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDropSource
    {
        [PreserveSig]
        int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool fEscapePressed, uint grfKeyState);

        [PreserveSig]
        int GiveFeedback(uint dwEffect);
    }

    [ComVisible(true)]
    internal sealed class DropSource : IDropSource
    {
        public volatile bool Dropped;

        public int DropX = -1;
        public int DropY = -1;

        public bool HasCoordinates => DropX >= 0 && DropY >= 0;

        public int QueryContinueDrag(bool fEscapePressed, uint grfKeyState)
        {
            if (fEscapePressed || (GetAsyncKeyState(VkEscape) & 0x8000) != 0)
            {
                DndLog.Write("DropSource: cancel (Esc)");
                return DragDropSCancel;
            }

            if ((GetAsyncKeyState(VkLButton) & 0x8000) == 0)
            {
                if (GetCursorPos(out var point))
                {
                    DropX = point.X;
                    DropY = point.Y;
                }

                Dropped = true;
                DndLog.Write($"DropSource: drop at ({DropX},{DropY})");
                return DragDropSDrop;
            }

            return SOK;
        }

        public int GiveFeedback(uint dwEffect) => DragDropSUseDefaultCursors;
    }
}

[ComVisible(true)]
public sealed class DragPayloadItem
{
    public required string Name { get; init; }
    public bool IsDirectory { get; init; }
    public long Size { get; init; }
    public DateTime? Modified { get; init; }
    public ArchiveItem? Entry { get; init; }
}

[ComVisible(true)]
public sealed class FastDragDataObject : ComIDataObject, IDisposable
{
    private const int SOk = 0;
    private const int ENotImpl = unchecked((int)0x80004001);
    private const int EInvalidArg = unchecked((int)0x80070057);
    private const int EFail = unchecked((int)0x80004005);
    private const int DvEFormatEtc = unchecked((int)0x80040064);
    private const int OleEAdviseNotSupported = unchecked((int)0x80040003);

    private const int FdAttributes = 0x00000004;
    private const int FdFileSize = 0x00000040;
    private const int FdWriteTime = 0x00000020;
    private const int FdProgressUi = 0x00004000;
    private const uint FileAttributeNormal = 0x00000080;

    private static readonly short CfFileGroupDescriptorW = (short)DataFormats.GetFormat("FileGroupDescriptorW").Id;
    private static readonly short CfFileContents = (short)DataFormats.GetFormat("FileContents").Id;
    private static readonly short CfPreferredDropEffect = (short)DataFormats.GetFormat("Preferred DropEffect").Id;

    static FastDragDataObject()
    {
        DndLog.Write($"format ids: FGDW={CfFileGroupDescriptorW} FC={CfFileContents} PDE={CfPreferredDropEffect}");
        DndLog.Write($"register ids: FGDW={(short)NativeDrag.RegisterClipboardFormat("FileGroupDescriptorW")} " +
                     $"FC={(short)NativeDrag.RegisterClipboardFormat("FileContents")} " +
                     $"PDE={(short)NativeDrag.RegisterClipboardFormat("Preferred DropEffect")}");
    }

    private readonly ArchiveSession _session;
    private readonly IReadOnlyList<DragPayloadItem> _items;
    private readonly List<ComEntryStream> _streams = [];
    private bool _disposed;

    public static int DescriptorSize => Marshal.SizeOf<FileDescriptorW>();

    public FastDragDataObject(ArchiveSession session, IReadOnlyList<ArchiveItem> items)
        : this(session, items.Select(i => new DragPayloadItem
        {
            Name = i.Name,
            IsDirectory = i.IsDirectory,
            Size = i.Size,
            Modified = i.Modified,
            Entry = i,
        }).ToList())
    {
    }

    public FastDragDataObject(ArchiveSession session, IReadOnlyList<DragPayloadItem> items)
    {
        _session = session;
        _items = items;
        DndLog.Write($"FastDragDataObject created: {items.Count} item(s): " +
                     string.Join(", ", items.Select(i =>
                         $"{(i.IsDirectory ? "[D]" : "[F]")}{i.Name} ({i.Size} bytes)")));
    }

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        medium = default;
        try
        {
            if (format.cfFormat == CfFileGroupDescriptorW)
            {
                medium = BuildGroupDescriptor();
                return;
            }

            if (format.cfFormat == CfFileContents)
            {
                if (format.lindex < 0 || format.lindex >= _items.Count)
                {
                    DndLog.Write($"FileContents: bad lindex {format.lindex}");
                    throw new COMException("bad index", DvEFormatEtc);
                }

                var item = _items[format.lindex];
                var stream = item.IsDirectory || item.Entry is null
                    ? new ComEntryStream(new MemoryStream(), item.Name, 0)
                    : new ComEntryStream(item.Entry);
                _streams.Add(stream);
                medium.tymed = TYMED.TYMED_ISTREAM;
                medium.unionmember = Marshal.GetComInterfaceForObject(stream, typeof(IStream));
                DndLog.Write($"GetData(FileContents[{format.lindex}]) -> {item.Name}; stream=0x{medium.unionmember:X}");
                return;
            }

            if (format.cfFormat == CfPreferredDropEffect)
            {
                var handle = NativeDrag.GlobalAlloc(NativeDrag.GMemMoveable | NativeDrag.GMemZeroInit, (UIntPtr)4);
                if (handle == IntPtr.Zero)
                {
                    throw new COMException("GlobalAlloc failed", EFail);
                }

                var ptr = NativeDrag.GlobalLock(handle);
                if (ptr == IntPtr.Zero)
                {
                    NativeDrag.GlobalFree(handle);
                    throw new COMException("GlobalLock failed", EFail);
                }

                try
                {
                    Marshal.WriteInt32(ptr, 1);
                }
                finally
                {
                    NativeDrag.GlobalUnlock(handle);
                }

                medium.tymed = TYMED.TYMED_HGLOBAL;
                medium.unionmember = handle;
                DndLog.Write($"GetData(PreferredDropEffect)=copy handle=0x{handle:X}");
                return;
            }

            throw new COMException("format not supported", DvEFormatEtc);
        }
        catch (COMException)
        {
            throw;
        }
        catch (Exception ex)
        {
            DndLog.Write($"GetData failed: {ex}");
            throw new COMException(ex.Message, EFail);
        }
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) =>
        throw new COMException("not implemented", ENotImpl);

    public int QueryGetData(ref FORMATETC format)
    {
        var ok = format.cfFormat == CfFileGroupDescriptorW ||
                 (format.cfFormat == CfFileContents && format.lindex >= 0 && format.lindex < _items.Count) ||
                 format.cfFormat == CfPreferredDropEffect;
        DndLog.Write($"QueryGetData cf={format.cfFormat} lindex={format.lindex} tymed={format.tymed} -> {(ok ? "S_OK" : "DV_E_FORMATETC")}");
        return ok ? SOk : DvEFormatEtc;
    }

    public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
    {
        formatOut = formatIn;
        formatOut.ptd = IntPtr.Zero;
        return SOk;
    }

    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, [MarshalAs(UnmanagedType.Bool)] bool release) =>
        throw new COMException("not implemented", ENotImpl);

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
    {
        DndLog.Write($"EnumFormatEtc {direction}");
        if (direction != DATADIR.DATADIR_GET)
        {
            throw new COMException("only DATADIR_GET", ENotImpl);
        }

        return new FormatEnumerator(BuildFormats());
    }

    private FORMATETC[] BuildFormats()
    {
        var formats = new List<FORMATETC>
        {
            new()
            {
                cfFormat = CfFileGroupDescriptorW,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            },
        };

        for (var i = 0; i < _items.Count; i++)
        {
            formats.Add(new FORMATETC
            {
                cfFormat = CfFileContents,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = i,
                tymed = TYMED.TYMED_ISTREAM,
            });
        }

        formats.Add(new FORMATETC
        {
            cfFormat = CfPreferredDropEffect,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL,
        });

        return formats.ToArray();
    }

    public int DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection)
    {
        connection = 0;
        return OleEAdviseNotSupported;
    }

    public void DUnadvise(int connection) => throw new COMException("not supported", OleEAdviseNotSupported);

    public int EnumDAdvise(out IEnumSTATDATA? enumAdvise)
    {
        enumAdvise = null;
        return OleEAdviseNotSupported;
    }

    private STGMEDIUM BuildGroupDescriptor()
    {
        var fdSize = Marshal.SizeOf<FileDescriptorW>();
        var total = 4 + (_items.Count * fdSize);

        var handle = NativeDrag.GlobalAlloc(
            NativeDrag.GMemMoveable | NativeDrag.GMemZeroInit | NativeDrag.GMemShare, (UIntPtr)(uint)total);
        if (handle == IntPtr.Zero)
        {
            throw new COMException("GlobalAlloc failed", EFail);
        }

        var block = NativeDrag.GlobalLock(handle);
        if (block == IntPtr.Zero)
        {
            NativeDrag.GlobalFree(handle);
            throw new COMException("GlobalLock failed", EFail);
        }

        try
        {
            Marshal.WriteInt32(block, 0, _items.Count);
            for (var i = 0; i < _items.Count; i++)
            {
                var descriptor = BuildDescriptor(_items[i]);
                Marshal.StructureToPtr(descriptor, block + 4 + (i * fdSize), false);
            }
        }
        catch
        {
            NativeDrag.GlobalUnlock(handle);
            NativeDrag.GlobalFree(handle);
            throw;
        }

        NativeDrag.GlobalUnlock(handle);
        DndLog.Write($"GetData(FileGroupDescriptorW) items={_items.Count} bytes={total} handle=0x{handle:X}");
        return new STGMEDIUM
        {
            tymed = TYMED.TYMED_HGLOBAL,
            unionmember = handle,
        };
    }

    private static FileDescriptorW BuildDescriptor(DragPayloadItem item)
    {
        var modified = item.Modified ?? DateTime.Now;
        var fileTime = modified.ToFileTimeUtc();
        var size = item.IsDirectory ? 0 : Math.Max(0, item.Size);
        var flags = FdAttributes | FdWriteTime | FdProgressUi;
        if (!item.IsDirectory)
        {
            flags |= FdFileSize;
        }

        return new FileDescriptorW
        {
            dwFlags = flags,
            clsid = Guid.Empty,
            sizelX = 0,
            sizelY = 0,
            pointlX = 0,
            pointlY = 0,
            dwFileAttributes = item.IsDirectory ? 0x00000010u : FileAttributeNormal,
            ftCreationTime = ToFileTime(fileTime),
            ftLastAccessTime = ToFileTime(fileTime),
            ftLastWriteTime = ToFileTime(fileTime),
            nFileSizeHigh = (uint)(size >> 32),
            nFileSizeLow = (uint)(size & 0xFFFFFFFF),
            cFileName = item.Name,
        };
    }

    private static FILETIME ToFileTime(long value) => new()
    {
        dwLowDateTime = (int)(value & 0xFFFFFFFF),
        dwHighDateTime = (int)(value >> 32),
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var stream in _streams)
        {
            stream.Dispose();
        }

        _streams.Clear();
        DndLog.Write("FastDragDataObject disposed");
    }

    [ComVisible(true)]
    private sealed class FormatEnumerator(FORMATETC[] formats) : IEnumFORMATETC
    {
        private int _index;

        public int Next(int celt, FORMATETC[] rgelt, int[] pceltFetched)
        {
            var copied = 0;
            while (copied < celt && _index < formats.Length)
            {
                rgelt[copied] = formats[_index];
                copied++;
                _index++;
            }

            if (pceltFetched is { Length: > 0 })
            {
                pceltFetched[0] = copied;
            }

            return copied == celt ? 0 : 1;
        }

        public int Skip(int celt)
        {
            _index = Math.Min(formats.Length, _index + celt);
            return 0;
        }

        public int Reset()
        {
            _index = 0;
            return 0;
        }

        public void Clone(out IEnumFORMATETC newEnum)
        {
            var clone = new FormatEnumerator(formats) { _index = _index };
            newEnum = clone;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileDescriptorW
    {
        public int dwFlags;
        public Guid clsid;
        public int sizelX;
        public int sizelY;
        public int pointlX;
        public int pointlY;
        public uint dwFileAttributes;
        public FILETIME ftCreationTime;
        public FILETIME ftLastAccessTime;
        public FILETIME ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;
    }
}

[ComVisible(true)]
public sealed class ComEntryStream : IStream, IDisposable
{
    private readonly string _name;
    private readonly Stream _inner;
    private readonly long _length;
    private long _position;
    private long _bytesRead;
    private bool _loggedFirstRead;

    public ComEntryStream(ArchiveItem item)
        : this((item.Entry ?? throw new InvalidOperationException("此项没有文件内容。")).OpenEntryStream(), item.Name, item.Size)
    {
        DndLog.Write($"ComEntryStream open: {item.Key} size={item.Size}");
    }

    public ComEntryStream(Stream inner, string name, long length)
    {
        _inner = inner;
        _name = name;
        _length = Math.Max(0, length);
    }

    public void Read(byte[] pv, int cb, IntPtr pcbRead)
    {
        try
        {
            var total = 0;
            while (total < cb)
            {
                var read = _inner.Read(pv, total, cb - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            _position += total;
            _bytesRead += total;
            if (pcbRead != IntPtr.Zero)
            {
                Marshal.WriteInt32(pcbRead, total);
            }

            if (!_loggedFirstRead && total > 0)
            {
                _loggedFirstRead = true;
                DndLog.Write($"ComEntryStream first read: {_name} {total} bytes");
            }

            if (total == 0)
            {
                DndLog.Write($"ComEntryStream EOF: {_name} total={_bytesRead}");
            }
        }
        catch (Exception ex)
        {
            DndLog.Write($"ComEntryStream read error: {_name}: {ex.Message}");
            throw new COMException(ex.Message, unchecked((int)0x8003001D));
        }
    }

    public void Write(byte[] pv, int cb, IntPtr pcbWritten)
    {
        if (pcbWritten != IntPtr.Zero)
        {
            Marshal.WriteInt32(pcbWritten, 0);
        }

        throw new COMException("read-only stream", unchecked((int)0x80030005));
    }

    public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
    {
        var target = dwOrigin switch
        {
            0 => dlibMove,
            1 => _position + dlibMove,
            2 => _length + dlibMove,
            _ => throw new COMException("bad origin", unchecked((int)0x80030001)),
        };

        if (target < 0 || target < _position)
        {
            DndLog.Write($"ComEntryStream backward seek rejected: {_name} from {_position} to {target}");
            throw new COMException("backward seek not supported", unchecked((int)0x80030001));
        }

        var skip = target - _position;
        var buffer = new byte[64 * 1024];
        while (skip > 0)
        {
            var read = _inner.Read(buffer, 0, (int)Math.Min(buffer.Length, skip));
            if (read <= 0)
            {
                break;
            }

            skip -= read;
            _position += read;
        }

        if (plibNewPosition != IntPtr.Zero)
        {
            Marshal.WriteInt64(plibNewPosition, _position);
        }
    }

    public void SetSize(long libNewSize) => throw new COMException("read-only", unchecked((int)0x80030005));

    public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten)
    {
        var buffer = new byte[64 * 1024];
        var readPtr = Marshal.AllocHGlobal(4);
        long remaining = cb;
        long done = 0;
        try
        {
            while (remaining > 0)
            {
                var want = (int)Math.Min(buffer.Length, remaining);
                Read(buffer, want, readPtr);
                var read = Marshal.ReadInt32(readPtr);
                if (read <= 0)
                {
                    break;
                }

                pstm.Write(buffer, read, IntPtr.Zero);
                done += read;
                remaining -= read;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(readPtr);
        }

        if (pcbRead != IntPtr.Zero)
        {
            Marshal.WriteInt64(pcbRead, done);
        }

        if (pcbWritten != IntPtr.Zero)
        {
            Marshal.WriteInt64(pcbWritten, done);
        }
    }

    public void Commit(int grfCommitFlags)
    {
    }

    public void Revert()
    {
    }

    public void LockRegion(long libOffset, long cb, int dwLockType)
    {
    }

    public void UnlockRegion(long libOffset, long cb, int dwLockType)
    {
    }

    public void Stat(out STATSTG pstatstg, int grfStatFlag)
    {
        pstatstg = new STATSTG
        {
            type = 1,
            cbSize = _length,
            grfMode = 0,
            grfLocksSupported = 0,
            clsid = Guid.Empty,
            grfStateBits = 0,
            reserved = 0,
            pwcsName = (grfStatFlag & 1) != 0 ? null! : _name,
        };

        DndLog.Write($"ComEntryStream Stat: {_name} size={_length}");
    }

    public void Clone(out IStream ppstm) => throw new COMException("not supported", unchecked((int)0x80004001));

    public void Dispose()
    {
        _inner.Dispose();
        DndLog.Write($"ComEntryStream closed: {_name} read={_bytesRead}");
    }
}
