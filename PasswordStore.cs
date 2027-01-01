using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace KZip;

/// <summary>管理用户主动保存的压缩包密码。加密存储使用 Windows DPAPI。</summary>
public static class PasswordStore
{
    private const uint CryptProtectUiForbidden = 0x1;
    private static readonly object Gate = new();

    private static string DirectoryPath => KZip.Paths.ConfigDir;

    private static string FilePath => KZip.Paths.PasswordsFile;

    public static IReadOnlyList<string> Paths
    {
        get
        {
            lock (Gate)
            {
                return Load().Keys.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
    }

    public static string? Get(string archivePath)
    {
        var full = Path.GetFullPath(archivePath);
        lock (Gate)
        {
            var data = Load();
            var key = data.Keys.FirstOrDefault(k => string.Equals(k, full, StringComparison.OrdinalIgnoreCase));
            if (key is null)
            {
                return null;
            }

            try
            {
                return Unprotect(data[key]);
            }
            catch
            {
                data.Remove(key);
                Save(data);
                return null;
            }
        }
    }

    public static void Set(string archivePath, string password)
    {
        var full = Path.GetFullPath(archivePath);
        lock (Gate)
        {
            var data = Load();
            var existing = data.Keys.FirstOrDefault(k => string.Equals(k, full, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                data.Remove(existing);
            }

            data[full] = Protect(password);
            Save(data);
        }
    }

    public static void Remove(string archivePath)
    {
        var full = Path.GetFullPath(archivePath);
        lock (Gate)
        {
            var data = Load();
            var key = data.Keys.FirstOrDefault(k => string.Equals(k, full, StringComparison.OrdinalIgnoreCase));
            if (key is not null)
            {
                data.Remove(key);
                Save(data);
            }
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            Save(new Dictionary<string, string>());
        }
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath))
                       ?? new Dictionary<string, string>();
            }
        }
        catch
        {
        }

        return new Dictionary<string, string>();
    }

    private static void Save(Dictionary<string, string> data)
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Protect(string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        var input = new DataBlob { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
        try
        {
            Marshal.Copy(bytes, 0, input.pbData, bytes.Length);
            if (!CryptProtectData(ref input, "KZip", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CryptProtectUiForbidden, out var output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, result.Length);
                return Convert.ToBase64String(result);
            }
            finally
            {
                LocalFree(output.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.pbData);
        }
    }

    private static string Unprotect(string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        var input = new DataBlob { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
        try
        {
            Marshal.Copy(bytes, 0, input.pbData, bytes.Length);
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    CryptProtectUiForbidden, out var output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                var result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, result.Length);
                return Encoding.UTF8.GetString(result);
            }
            finally
            {
                LocalFree(output.pbData);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(input.pbData);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob pDataIn, string? szDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, uint dwFlags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, uint dwFlags, out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
