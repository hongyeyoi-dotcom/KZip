using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace KZip;

[ComVisible(true)]
public sealed class DeferredFileDropDataObject : System.Runtime.InteropServices.ComTypes.IDataObject
{
    private const short CfHDrop = 15;
    private static readonly short CfPreferredDropEffect =
        (short)System.Windows.Forms.DataFormats.GetFormat("Preferred DropEffect").Id;

    private readonly Func<string[]> _prepare;
    private readonly Func<bool>? _isDropped;
    private readonly Func<(bool Accepted, string Reason)>? _canAccept;
    private string[]? _paths;
    private bool _hoverLogged;
    private bool _rejectLogged;

    public DeferredFileDropDataObject(
        Func<string[]> prepare,
        Func<bool>? isDropped = null,
        Func<(bool Accepted, string Reason)>? canAccept = null)
    {
        _prepare = prepare;
        _isDropped = isDropped;
        _canAccept = canAccept;
    }

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        if (format.cfFormat == CfHDrop)
        {
            if (_isDropped is not null && !_isDropped())
            {
                if (!_hoverLogged)
                {
                    _hoverLogged = true;
                    DndLog.Write("HDROP deferred: not dropped yet");
                }

                medium = BuildHDrop([]);
                return;
            }

            if (!CanAccept(out var reason))
            {
                if (!_rejectLogged)
                {
                    _rejectLogged = true;
                    DndLog.Write($"HDROP rejected: {reason}");
                }

                medium = BuildHDrop([]);
                return;
            }

            _paths ??= _prepare();
            medium = BuildHDrop(_paths);
            return;
        }

        if (format.cfFormat == CfPreferredDropEffect)
        {
            var handle = NativeDrag.GlobalAlloc(
                NativeDrag.GMemMoveable | NativeDrag.GMemZeroInit, (UIntPtr)4);
            var ptr = NativeDrag.GlobalLock(handle);
            Marshal.WriteInt32(ptr, 1);
            NativeDrag.GlobalUnlock(handle);
            medium = new STGMEDIUM
            {
                tymed = TYMED.TYMED_HGLOBAL,
                unionmember = handle,
            };
            return;
        }

        throw new COMException("unsupported format", unchecked((int)0x80040064));
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
        => throw new COMException("not implemented", unchecked((int)0x80004001));

    public int QueryGetData(ref FORMATETC format)
    {
        if (format.cfFormat == CfHDrop || format.cfFormat == CfPreferredDropEffect)
        {
            return 0;
        }

        return unchecked((int)0x80040064);
    }

    public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
    {
        formatOut = formatIn;
        formatOut.ptd = IntPtr.Zero;
        return 0;
    }

    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release)
        => throw new COMException("not implemented", unchecked((int)0x80004001));

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
    {
        if (direction != DATADIR.DATADIR_GET)
        {
            throw new COMException("only DATADIR_GET", unchecked((int)0x80004001));
        }

        return new FormatEnumerator(
        [
            new FORMATETC
            {
                cfFormat = CfHDrop,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            },
            new FORMATETC
            {
                cfFormat = CfPreferredDropEffect,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL,
            },
        ]);
    }

    public int DAdvise(ref FORMATETC pFormatetc, ADVF advf, IAdviseSink adviseSink, out int connection)
    {
        connection = 0;
        return unchecked((int)0x80040003);
    }

    public void DUnadvise(int connection)
        => throw new COMException("not supported", unchecked((int)0x80040003));

    public int EnumDAdvise(out IEnumSTATDATA? enumAdvise)
    {
        enumAdvise = null;
        return unchecked((int)0x80040003);
    }

    private bool CanAccept(out string reason)
    {
        if (_canAccept is null)
        {
            return DropTargetValidator.CanAccept(out reason);
        }

        var verdict = _canAccept();
        reason = verdict.Reason;
        return verdict.Accepted;
    }

    private static STGMEDIUM BuildHDrop(string[] paths)
    {
        var chars = 0;
        foreach (var path in paths)
        {
            chars += path.Length + 1;
        }

        chars += 1;
        var bytes = 20 + (chars * 2);
        var handle = NativeDrag.GlobalAlloc(
            NativeDrag.GMemMoveable | NativeDrag.GMemZeroInit, (UIntPtr)(uint)bytes);
        var ptr = NativeDrag.GlobalLock(handle);
        try
        {
            Marshal.WriteInt32(ptr, 0, 20);
            Marshal.WriteInt32(ptr, 16, 1);
            var offset = 20;
            foreach (var path in paths)
            {
                var buffer = path.ToCharArray();
                Marshal.Copy(buffer, 0, ptr + offset, buffer.Length);
                offset += buffer.Length * 2;
                Marshal.WriteInt16(ptr, offset, 0);
                offset += 2;
            }

            Marshal.WriteInt16(ptr, offset, 0);
        }
        finally
        {
            NativeDrag.GlobalUnlock(handle);
        }

        return new STGMEDIUM
        {
            tymed = TYMED.TYMED_HGLOBAL,
            unionmember = handle,
        };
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
            newEnum = new FormatEnumerator(formats) { _index = _index };
        }
    }
}
