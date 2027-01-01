using System;
using System.IO;

namespace KZip;

internal static class Paths
{
    private static readonly string DefaultConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KZip");

    private static readonly string BootstrapFile = Path.Combine(DefaultConfigDir, "config-location.txt");

    private static string? _configDir;

    internal static string ConfigDir
    {
        get
        {
            if (_configDir is not null)
            {
                return _configDir;
            }

            _configDir = ReadBootstrap() ?? DefaultConfigDir;
            return _configDir;
        }
    }

    internal static string SettingsFile => Path.Combine(ConfigDir, "settings.json");

    internal static string PasswordsFile => Path.Combine(ConfigDir, "passwords.json");

    internal static string DefaultConfig => DefaultConfigDir;

    internal static string ExtractTempDir => ResolveTemp(
        LoadSettingsQuietly()?.ExtractTempDir,
        Path.Combine(Path.GetTempPath(), "KZip"));

    internal static string CompressTempDir => ResolveTemp(
        LoadSettingsQuietly()?.CompressTempDir,
        Path.Combine(Path.GetTempPath(), "KZip"));

    internal static string LogDir => ConfigDir;

    private static string ResolveTemp(string? configured, string fallback)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return EnsureOrFallback(fallback);
        }

        try
        {
            if (Ensure(Path.GetFullPath(configured)) is { } usable)
            {
                return usable;
            }
        }
        catch
        {
        }

        return EnsureOrFallback(fallback);
    }

    private static string? Ensure(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static string EnsureOrFallback(string fallback)
    {
        return Ensure(fallback) ?? fallback;
    }

    internal static string? MoveConfigDir(string target)
    {
        try
        {
            var destination = Path.GetFullPath(target);
            if (string.Equals(destination.TrimEnd('\\'), ConfigDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            Directory.CreateDirectory(destination);

            var moved = new[]
            {
                (From: SettingsFile, To: Path.Combine(destination, "settings.json")),
                (From: PasswordsFile, To: Path.Combine(destination, "passwords.json")),
            };

            var failures = new List<string>();
            foreach (var (from, to) in moved)
            {
                if (!File.Exists(from))
                {
                    continue;
                }

                try
                {
                    File.Copy(from, to, overwrite: true);
                }
                catch (Exception ex)
                {
                    failures.Add($"{Path.GetFileName(from)}（{ex.Message}）");
                }
            }

            if (failures.Count > 0)
            {
                return "以下文件没能复制到新目录，已保持原位置不变：" + Environment.NewLine +
                       string.Join(Environment.NewLine, failures);
            }

            Directory.CreateDirectory(DefaultConfigDir);
            File.WriteAllText(BootstrapFile, destination);
            _configDir = destination;

            foreach (var (from, to) in moved)
            {
                if (!File.Exists(from) || !File.Exists(to))
                {
                    continue;
                }

                try
                {
                    File.Delete(from);
                }
                catch
                {
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            return "无法修改配置目录：" + ex.Message;
        }
    }

    private static string? ReadBootstrap()
    {
        try
        {
            if (!File.Exists(BootstrapFile))
            {
                return null;
            }

            var text = File.ReadAllText(BootstrapFile).Trim();
            if (text.Length == 0)
            {
                return null;
            }

            var full = Path.GetFullPath(text);
            return Directory.Exists(full) ? full : null;
        }
        catch
        {
            return null;
        }
    }

    private static AppSettings? LoadSettingsQuietly()
    {
        try
        {
            return SettingsStore.Load();
        }
        catch
        {
            return null;
        }
    }
}
