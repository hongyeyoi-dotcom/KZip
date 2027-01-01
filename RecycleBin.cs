using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace KZip;

internal static class RecycleBin
{
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;
    private const ushort FOF_NOCONFIRMMKDIR = 0x0200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCTW
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCTW lpFileOp);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    internal static bool SupportsRecycle(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root))
            {
                return false;
            }

            if (root.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return false;
            }

            var type = new DriveInfo(root).DriveType;
            return type is DriveType.Fixed or DriveType.Removable;
        }
        catch
        {
            return false;
        }
    }

    internal static string? Delete(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return "路径不存在：" + path;
        }

        if (!SupportsRecycle(path))
        {
            return $"「{Path.GetFileName(path)}」所在的磁盘不支持回收站（网络共享或特殊介质），已跳过，未删除。";
        }

        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            string? outcome = null;
            var worker = new Thread(() => outcome = DeleteOnSta(path));
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            worker.Join();
            return outcome;
        }

        return DeleteOnSta(path);
    }

    private static string? DeleteOnSta(string path)
    {
        var from = path + "\0\0";

        var op = new SHFILEOPSTRUCTW
        {
            hwnd = IntPtr.Zero,
            wFunc = FO_DELETE,
            pFrom = from,
            pTo = null,
            fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI | FOF_NOCONFIRMMKDIR),
            fAnyOperationsAborted = 0,
            hNameMappings = IntPtr.Zero,
            lpszProgressTitle = null,
        };

        int code;
        try
        {
            code = SHFileOperationW(ref op);
        }
        catch (Exception ex)
        {
            return "移到回收站失败：" + ex.Message;
        }

        if (op.fAnyOperationsAborted != 0)
        {
            return $"「{Path.GetFileName(path)}」移到回收站时被中止。";
        }

        if (code != 0)
        {
            return $"「{Path.GetFileName(path)}」移到回收站失败：{DescribeError(code)}";
        }

        if (File.Exists(path) || Directory.Exists(path))
        {
            return $"「{Path.GetFileName(path)}」仍被其他程序占用，未能移入回收站。";
        }

        return null;
    }

    internal static (long Bytes, long Items)? Query()
    {
        var initialised = CoInitializeEx(IntPtr.Zero, 0  ) >= 0;
        try
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            var hr = SHQueryRecycleBinW(null, ref info);
            return hr == 0 ? (info.i64Size, info.i64NumItems) : null;
        }
        finally
        {
            if (initialised)
            {
                CoUninitialize();
            }
        }
    }

    private static string DescribeError(int code) => code switch
    {
        0x71 => "回收站已满或无法写入",
        0x74 => "找不到文件",
        0x75 => "路径太长",
        0x76 => "文件名无效",
        0x7C => "路径无效或磁盘不可用",
        0x78 => "拒绝访问（可能被其他程序占用或没有权限）",
        0x79 => "文件正在被使用",
        0x7A => "磁盘写保护",
        0x81 => "文件已存在",
        0xB7 => "文件太大，回收站放不下",
        _ => "错误码 0x" + code.ToString("X"),
    };

    internal static (List<string> Moved, List<string> Errors) DeleteMany(IReadOnlyList<string> paths)
    {
        var moved = new List<string>();
        var errors = new List<string>();
        foreach (var path in paths)
        {
            var error = Delete(path);
            if (error is null)
            {
                moved.Add(path);
            }
            else
            {
                errors.Add(error);
            }
        }

        return (moved, errors);
    }
}
