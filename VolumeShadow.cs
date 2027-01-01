using System;
using System.Collections.Generic;
using System.IO;
using System.Management;

namespace KZip;

internal sealed class VolumeShadow : IDisposable
{
    private readonly Dictionary<string, string> _roots;

    private readonly List<ManagementObject> _objects;

    private bool _disposed;

    private VolumeShadow(Dictionary<string, string> roots, List<ManagementObject> objects)
    {
        _roots = roots;
        _objects = objects;
    }

    public static VolumeShadow? TryCreate(IEnumerable<string> files, out string? error)
    {
        error = null;

        var volumes = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (string.IsNullOrEmpty(file))
            {
                continue;
            }

            string? root;
            try
            {
                root = Path.GetPathRoot(file);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (string.IsNullOrEmpty(root) || root.Length < 3)
            {
                continue;
            }

            if (root.StartsWith(@"\\", StringComparison.Ordinal))
            {
                error = "远程共享路径没有卷影副本，无法绕过独占锁";
                continue;
            }

            if (seen.Add(root))
            {
                volumes.Add(root);
            }
        }

        if (volumes.Count == 0)
        {
            error ??= "没有可建立卷影副本的本地卷";
            return null;
        }

        var objects = new List<ManagementObject>();
        var roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var volume in volumes)
            {
                if (!TryCreateOne(volume, objects, out var deviceObject, out var reason))
                {
                    error = reason;
                    DisposeAll(objects);
                    return null;
                }

                roots[volume] = deviceObject;
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            DisposeAll(objects);
            return null;
        }

        return new VolumeShadow(roots, objects);
    }

    private static bool TryCreateOne(
        string volume,
        List<ManagementObject> sink,
        out string deviceObject,
        out string? reason)
    {
        deviceObject = string.Empty;
        reason = null;

        string? shadowId;
        try
        {
            using var cls = new ManagementClass(@"\\.\root\cimv2:Win32_ShadowCopy");
            using var inParams = cls.GetMethodParameters("Create");
            inParams["Volume"] = volume;
            inParams["Context"] = "ClientAccessible";
            using var outParams = cls.InvokeMethod("Create", inParams, null);

            var code = Convert.ToUInt32(outParams?["ReturnValue"] ?? uint.MaxValue);
            if (code != 0)
            {
                reason = $"无法为 {volume} 建立卷影副本：{DescribeCreateCode(code)}";
                return false;
            }

            shadowId = outParams?["ShadowID"] as string;
        }
        catch (Exception ex)
        {
            reason = $"无法为 {volume} 建立卷影副本：{ex.Message}";
            return false;
        }

        if (string.IsNullOrEmpty(shadowId))
        {
            reason = $"无法为 {volume} 建立卷影副本：没有返回副本编号";
            return false;
        }

        var path = $@"\\.\root\cimv2:Win32_ShadowCopy.ID='{shadowId}'";
        var shadow = new ManagementObject(path);
        try
        {
            shadow.Get();
        }
        catch (Exception ex)
        {
            reason = $"无法查询 {volume} 的卷影副本：{ex.Message}";
            shadow.Dispose();
            return false;
        }

        var device = shadow["DeviceObject"] as string;
        if (string.IsNullOrEmpty(device))
        {
            reason = $"卷影副本 {shadowId} 没有设备路径";
            shadow.Dispose();
            return false;
        }

        sink.Add(shadow);
        deviceObject = device!;
        return true;
    }

    private static string DescribeCreateCode(uint code) => code switch    {
        1 => "拒绝访问（需要管理员权限）",
        2 => "参数无效",
        3 => "找不到指定的卷",
        4 => "不支持这个卷",
        5 => "不支持这种副本类型",
        6 => "存储空间不足",
        7 => "卷正被其他进程占用",
        8 => "已达到系统允许的卷影副本数量上限",
        9 => "已有另一个卷影副本正在创建",
        10 => "卷影副本正被其他进程使用",
        _ => $"未知错误 {code}",
    };

    public string? MapPath(string original)
    {
        if (_disposed || string.IsNullOrEmpty(original))
        {
            return null;
        }

        string? root;
        try
        {
            root = Path.GetPathRoot(original);
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (string.IsNullOrEmpty(root) || !_roots.TryGetValue(root, out var device))
        {
            return null;
        }

        var relative = original[root.Length..];
        if (relative.Length == 0)
        {
            return null;
        }

        return device + @"\" + relative;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeAll(_objects);
    }

    private static void DisposeAll(List<ManagementObject> objects)
    {
        foreach (var shadow in objects)
        {
            try
            {
                shadow.Delete();
            }
            catch
            {
            }

            try
            {
                shadow.Dispose();
            }
            catch
            {
            }
        }

        objects.Clear();
    }

    public static int Count()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"\\.\root\cimv2", "SELECT ID FROM Win32_ShadowCopy");
            using var results = searcher.Get();
            var count = 0;
            foreach (ManagementObject _ in results)
            {
                count++;
            }

            return count;
        }
        catch
        {
            return -1;
        }
    }

    public sealed class Holder : IDisposable
    {
        public VolumeShadow? Value { get; set; }

        public void Dispose() => Value?.Dispose();
    }
}
