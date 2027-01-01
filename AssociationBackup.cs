using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KZip;

internal static class AssociationBackup
{
    private static string BackupPath => Path.Combine(Paths.ConfigDir, "assoc-backup.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    internal static Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(BackupPath))
            {
                return JsonSerializer.Deserialize<Dictionary<string, string>>(
                           File.ReadAllText(BackupPath))
                       ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }
        catch
        {
        }

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    internal static void RememberIfAbsent(string extension, string? originalProgId)
    {
        try
        {
            var data = Load();

            if (data.ContainsKey(extension))
            {
                return;
            }

            data[extension] = originalProgId ?? string.Empty;
            Save(data);
        }
        catch
        {
        }
    }

    internal static string? TryGet(string extension)
    {
        var data = Load();
        return data.TryGetValue(extension, out var value) ? value : null;
    }

    internal static void Forget(string extension)
    {
        try
        {
            var data = Load();

            if (data.Remove(extension))
            {
                Save(data);
            }
        }
        catch
        {
        }
    }

    private static void Save(Dictionary<string, string> data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
            File.WriteAllText(BackupPath, JsonSerializer.Serialize(data, JsonOptions));
        }
        catch
        {
        }
    }
}
