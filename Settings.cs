using System;
using System.IO;
using System.Text.Json;

namespace KZip;

public sealed class AppSettings
{
    public bool FastDragDrop { get; set; } = true;
    public bool ConfirmOverwrite { get; set; } = true;
    public bool ScanBeforeExtract { get; set; }
    public bool OpenFolderAfterExtract { get; set; }
    public bool GridLines { get; set; }
    public bool FullRowSelect { get; set; } = true;
    public bool ShowCompressedSize { get; set; } = true;
    public bool ShowModified { get; set; } = true;
    public bool ShowMethod { get; set; } = true;
    public bool ShowCrc { get; set; } = true;
    public string Theme { get; set; } = "InkNavy";
    public List<string> RecentThemes { get; set; } = [];

    internal void SelectTheme(string id)
    {
        RecentThemes = new[] {id,Theme}.Concat(RecentThemes ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        Theme = id;
    }

    public int WindowDpi { get; set; }
    public int WindowWidth { get; set; } = 1200;
    public int WindowHeight { get; set; } = 720;
    public bool WindowMaximized { get; set; }
    public int SplitterDistance { get; set; } = 260;
    public List<int> ColumnWidths { get; set; } = [];
    public string DefaultFormat { get; set; } = "Zip";
    public string? LastFolder { get; set; }
    public int CompressionLevel { get; set; } = 5;

    public bool UseVolumeShadow { get; set; }

    public bool ShowCompletionDialogs { get; set; } = true;

    public bool DoubleClickSmartExtract { get; set; }

    public bool DoubleClickSmartExtractDelete { get; set; }

    public void Normalize()
    {
        if (DoubleClickSmartExtract && DoubleClickSmartExtractDelete)
        {
            DoubleClickSmartExtract = false;
        }

        if (string.IsNullOrWhiteSpace(Theme) ||
            Theme.Equals("Default", StringComparison.OrdinalIgnoreCase))
        {
            Theme = "InkNavy";
        }
        SelectTheme(Theme);
    }

    public string? ExtractTempDir { get; set; }

    public string? CompressTempDir { get; set; }

    public bool ShellFileCompress { get; set; } = true;
    public bool ShellFolderCompress { get; set; } = true;
    public bool ShellExtractHere { get; set; } = true;
    public bool ShellExtractTo { get; set; } = true;
    public List<string> Associations { get; set; } = [];
    public List<string> RecentFiles { get; set; } = [];
}

public static class SettingsStore
{
    private static string FilePath => Paths.SettingsFile;

    public static AppSettings Load()
    {
        AppSettings settings;
        try
        {
            var path = FilePath;
            if (File.Exists(path))
            {
                settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings { WindowDpi = WindowMetrics.DesignDpi };
            }
            else
            {
                return new AppSettings { WindowDpi = WindowMetrics.DesignDpi };
            }
        }
        catch
        {
            return new AppSettings { WindowDpi = WindowMetrics.DesignDpi };
        }

        settings.Normalize();
        return settings;
    }

    public static string? Save(AppSettings settings)
    {
        try
        {
            var path = FilePath;
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            AtomicOutput.WriteJson(path,json);
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            return $"没有权限写入设置文件：{FilePath}{Environment.NewLine}{ex.Message}";
        }
        catch (Exception ex)
        {
            return $"保存设置失败：{FilePath}{Environment.NewLine}{ex.Message}";
        }
    }
}
