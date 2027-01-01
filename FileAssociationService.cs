using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace KZip;

public static class FileAssociationService
{
    private const string ProgId = "KZip.Archive";

    public static string[] CommonExtensions => ArchiveSupport.AllExtensions;

    private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "KZip.exe");

    public static void Apply(IEnumerable<string> extensions)
    {
        var exe = ExePath;
        var wanted = new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase);

        var stale = CommonExtensions.Where(e => !wanted.Contains(e)).ToList();
        if (stale.Count > 0)
        {
            RemoveExtensions(stale);
        }

        using (var prog = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            prog.SetValue(null, "KZip 压缩包");
            using var icon = prog.CreateSubKey("DefaultIcon");
            icon.SetValue(null, $@"""{exe}"",0");
            using var command = prog.CreateSubKey(@"shell\open\command");
            command.SetValue(null, $@"""{exe}"" ""%1""");
        }

        using (var app = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\KZip.exe"))
        {
            app.SetValue(null, "KZip");
            using var command = app.CreateSubKey(@"shell\open\command");
            command.SetValue(null, $@"""{exe}"" ""%1""");
            using var supported = app.CreateSubKey("SupportedTypes");
            foreach (var extension in extensions)
            {
                supported.SetValue(extension, "");
            }
        }

        foreach (var extension in extensions)
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{extension}");

            AssociationBackup.RememberIfAbsent(extension, key.GetValue(null) as string);

            key.SetValue(null, ProgId);
            using var openWith = key.CreateSubKey("OpenWithProgids");
            openWith.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.Binary);
        }
    }

    public static bool IsAssociated(string extension)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}");

            return key?.GetValue(null) as string is { } current &&
                   current.Equals(ProgId, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static void Remove(IEnumerable<string> extensions)
    {
        RemoveExtensions(extensions);
        DeleteTree($@"Software\Classes\{ProgId}");
        DeleteTree(@"Software\Classes\Applications\KZip.exe");
    }

    private static void RemoveExtensions(IEnumerable<string> extensions)
    {
        foreach (var extension in extensions)
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}", writable: true);
            if (key is null)
            {
                continue;
            }

            if (string.Equals(key.GetValue(null) as string, ProgId, StringComparison.OrdinalIgnoreCase))
            {
                var original = AssociationBackup.TryGet(extension);

                if (original is null)
                {
                    key.DeleteValue(string.Empty, throwOnMissingValue: false);
                }
                else if (original.Length == 0)
                {
                    key.DeleteValue(string.Empty, throwOnMissingValue: false);
                    AssociationBackup.Forget(extension);
                }
                else
                {
                    key.SetValue(null, original);
                    AssociationBackup.Forget(extension);
                }
            }

            using var openWith = key.OpenSubKey("OpenWithProgids", writable: true);
            openWith?.DeleteValue(ProgId, throwOnMissingValue: false);
        }
    }

    private static void DeleteTree(string path)
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
        catch
        {
        }
    }
}
