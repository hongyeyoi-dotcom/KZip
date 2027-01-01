using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace KZip;

public static class ShellIntegration
{
    private const string Classes = @"Software\Classes";

    public const string Verb = "KZip";

    internal static string[] ArchiveExtensions => ArchiveSupport.AllExtensions;

    internal readonly record struct Item(string Name, string Text, string Command, string? Model = null);

    private static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "KZip.exe");

    public static bool IsRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Classes}\Directory\shell\{Verb}");
        return key is not null;
    }

    public static void Register() => Register(true, true, true, true);

    public static void Register(bool fileCompress, bool folderCompress, bool extractHere, bool extractTo)
    {
        var exe = ExePath;
        Unregister();

        if (fileCompress)
        {
            WriteCascade($@"{Classes}\*\shell\{Verb}", "KZip",
            [
                new Item("open", "用 KZip 打开", $@"""{exe}"" ""%1"""),
                new Item("compress", "用 KZip 压缩…", $@"""{exe}"" --compress ""%1"""),
                new Item("compressZip", "压缩为 zip", $@"""{exe}"" --compress-one Zip ""%1"""),
                new Item("compressZipDelete", "压缩为 zip 并删除", $@"""{exe}"" --compress-one Zip --delete-source ""%1"""),
                new Item("compressEach", "压缩为独立的 zip", $@"""{exe}"" --compress-each ""%1""", "Document"),
            ]);
        }

        if (folderCompress)
        {
            WriteCascade($@"{Classes}\Directory\shell\{Verb}", "KZip",
            [
                new Item("compress", "用 KZip 压缩…", $@"""{exe}"" --compress ""%1"""),
                new Item("compressZip", "压缩为 zip", $@"""{exe}"" --compress-one Zip ""%1"""),
                new Item("compressZipDelete", "压缩为 zip 并删除", $@"""{exe}"" --compress-one Zip --delete-source ""%1"""),
                new Item("compressEach", "压缩为独立的 zip", $@"""{exe}"" --compress-each ""%1""", "Document"),
            ]);
        }

        var archive = BuildArchiveMenu(exe, extractHere, extractTo, fileCompress);

        foreach (var extension in ArchiveExtensions)
        {
            WriteCascade($@"{Classes}\SystemFileAssociations\{extension}\shell\{Verb}", "KZip", archive);
        }

        WriteCascade($@"{Classes}\CompressedFolder\shell\{Verb}", "KZip", archive);
    }

    internal static List<Item> BuildArchiveMenu(
        string exe, bool extractHere, bool extractTo, bool fileCompress)
    {
        var items = new List<Item>
        {
            new("open", "用 KZip 打开", $@"""{exe}"" ""%1"""),
        };

        if (extractHere)
        {
            items.Add(new Item("extractSmart", "智能解压", $@"""{exe}"" --extract-smart ""%1"""));
            items.Add(new Item("extractSmartDelete", "智能解压并删除", $@"""{exe}"" --extract-smart --delete-source ""%1"""));
            items.Add(new Item("extractHere", "解压到当前文件夹", $@"""{exe}"" --extract-here ""%1"""));
            items.Add(new Item("extractHereDelete", "解压到此处并删除", $@"""{exe}"" --extract-here --delete-source ""%1"""));
        }

        if (extractTo)
        {
            items.Add(new Item("extractTo", "解压到子文件夹", $@"""{exe}"" --extract-to ""%1"""));
        }

        if (fileCompress)
        {
            items.Add(new Item("compressZip", "重新压缩为 zip", $@"""{exe}"" --compress-one Zip ""%1"""));
        }

        return items;
    }

    private static void WriteCascade(string rootPath, string text, IReadOnlyList<Item> items)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(rootPath))
        {
            key.DeleteValue(null!, throwOnMissingValue: false);

            key.SetValue("MUIVerb", text);

            key.SetValue("SubCommands", "");

            key.SetValue("Icon", $@"""{ExePath}"",0");

            key.DeleteValue("ExtendedSubCommandsKey", throwOnMissingValue: false);
        }

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var order = (index + 1).ToString("00");
            var keyPath = $@"{rootPath}\shell\{order}{item.Name}";

            using (var key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                key.DeleteValue(null!, throwOnMissingValue: false);
                key.SetValue("MUIVerb", item.Text);

                if (item.Model is not null)
                {
                    key.SetValue("MultiSelectModel", item.Model);
                }
            }

            using var commandKey = Registry.CurrentUser.CreateSubKey(keyPath + @"\command");
            commandKey.SetValue(null, item.Command);
        }
    }

    public static void Unregister()
    {
        foreach (var legacy in new[]
                 {
                     @"*\shell\KZipCompress", @"Directory\shell\KZipCompress",
                     @"*\shell\KZipCompressEach", @"Directory\shell\KZipCompressEach",
                     @"CompressedFolder\shell\KZipExtractHere", @"CompressedFolder\shell\KZipExtractTo",
                 })
        {
            DeleteTree($@"{Classes}\{legacy}");
        }

        DeleteTree($@"{Classes}\*\shell\{Verb}");
        DeleteTree($@"{Classes}\Directory\shell\{Verb}");
        DeleteTree($@"{Classes}\CompressedFolder\shell\{Verb}");

        foreach (var extension in ArchiveExtensions)
        {
            DeleteTree($@"{Classes}\SystemFileAssociations\{extension}\shell\{Verb}");
        }

        foreach (var stale in new[] { "KZip.Menu.File", "KZip.Menu.Folder", "KZip.Menu.Archive" })
        {
            DeleteTree($@"{Classes}\{stale}");
        }
    }

    public static List<string> RegisteredRoots()
    {
        var roots = new List<string>();
        foreach (var root in AllRoots())
        {
            using var key = Registry.CurrentUser.OpenSubKey(root);
            if (key is not null)
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    public static List<(string Name, string Text, string Command)> ReadSubItems(string rootPath)
    {
        var items = new List<(string, string, string)>();
        using var shell = Registry.CurrentUser.OpenSubKey($@"{rootPath}\shell");
        if (shell is null)
        {
            return items;
        }

        foreach (var raw in shell.GetSubKeyNames())
        {
            using var item = shell.OpenSubKey(raw);
            if (item is null)
            {
                continue;
            }

            var text = item.GetValue("MUIVerb") as string ?? item.GetValue(null) as string ?? "";
            using var commandKey = item.OpenSubKey("command");
            var command = commandKey?.GetValue(null) as string ?? "";
            items.Add((StripOrder(raw), text, command));
        }

        return items;
    }

    public static (string? Text, string? MuiVerb, string? SubCommands, string? Extended)? ReadRoot(string rootPath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(rootPath);
        if (key is null)
        {
            return null;
        }

        return (key.GetValue(null) as string,
                key.GetValue("MUIVerb") as string,
                key.GetValue("SubCommands") as string,
                key.GetValue("ExtendedSubCommandsKey") as string);
    }

    private static IEnumerable<string> AllRoots()
    {
        yield return $@"{Classes}\*\shell\{Verb}";
        yield return $@"{Classes}\Directory\shell\{Verb}";
        yield return $@"{Classes}\CompressedFolder\shell\{Verb}";

        foreach (var extension in ArchiveExtensions)
        {
            yield return $@"{Classes}\SystemFileAssociations\{extension}\shell\{Verb}";
        }
    }

    private static string StripOrder(string name)
    {
        if (name.Length > 2 && char.IsDigit(name[0]) && char.IsDigit(name[1]))
        {
            return name[2..];
        }

        return name;
    }

    private static void DeleteTree(string keyPath)
    {
        try
        {
            var separator = keyPath.LastIndexOf('\\');
            if (separator <= 0)
            {
                return;
            }

            var parent = keyPath[..separator];
            var leaf = keyPath[(separator + 1)..];

            using var parentKey = Registry.CurrentUser.OpenSubKey(parent, writable: true);
            parentKey?.DeleteSubKeyTree(leaf, throwOnMissingSubKey: false);
        }
        catch
        {
        }
    }
}
