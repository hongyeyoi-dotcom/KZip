using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace KZip;

internal static class Installer
{
    private const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KZip";

    internal static int Install(string installDir, bool withAssociations)
    {
        var lines = new List<string>();
        Trace("A 进入 Install");

        try
        {
            var dir = Path.GetFullPath(installDir);
            var exe = Path.Combine(dir, "KZip.exe");

            if (!File.Exists(exe))
            {
                lines.Add($"错误：安装目录里找不到 KZip.exe —— {exe}");
                WriteLog(lines);
                return 2;
            }

            Trace("B exe 存在");

            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "KZip");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "KZip");
                key.SetValue("InstallLocation", dir);
                key.SetValue("DisplayIcon", $@"""{exe}"",0");
                key.SetValue("UninstallString", $@"""{exe}"" --uninstall");
                key.SetValue("QuietUninstallString", $@"""{exe}"" --uninstall /quiet");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);

                try
                {
                    var size = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                        .Sum(f => new FileInfo(f).Length);
                    key.SetValue("EstimatedSize", (int)Math.Max(1, size / 1024), RegistryValueKind.DWord);
                }
                catch
                {
                }
            }

            Trace("C 卸载信息写完");
            lines.Add("✓ 已写入卸载信息（控制面板 → 程序和功能）");

            try
            {
                Trace("D 开始 ShellIntegration.Register");
                ShellIntegration.Register();
                Trace("E ShellIntegration.Register 返回");
                lines.Add("✓ 已注册右键菜单");
            }
            catch (Exception ex)
            {
                lines.Add($"! 右键菜单注册失败：{ex.Message}");
            }

            if (withAssociations)
            {
                try
                {
                    FileAssociationService.Apply(FileAssociationService.CommonExtensions);
                    lines.Add("✓ 已注册文件关联（原默认程序已备份）");
                }
                catch (Exception ex)
                {
                    lines.Add($"! 文件关联注册失败：{ex.Message}");
                }
            }
            else
            {
                lines.Add("· 跳过了文件关联（保持系统原有默认程序）");
            }

            lines.Add("");
            lines.Add($"安装完成：{dir}");
            lines.Add("可以直接删除安装包了。");

            WriteLog(lines);
            return 0;
        }
        catch (Exception ex)
        {
            lines.Add($"安装失败：{ex.GetType().Name}: {ex.Message}");
            WriteLog(lines);
            return 1;
        }
    }

    internal static int Uninstall()
    {
        var lines = new List<string>();

        try
        {
            try
            {
                ShellIntegration.Unregister();
                lines.Add("✓ 已清除右键菜单");
            }
            catch (Exception ex)
            {
                lines.Add($"! 清除右键菜单失败：{ex.Message}");
            }

            try
            {
                FileAssociationService.Remove(FileAssociationService.CommonExtensions);
                lines.Add("✓ 已还原文件关联到安装前的程序");
            }
            catch (Exception ex)
            {
                lines.Add($"! 还原文件关联失败：{ex.Message}");
            }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
                lines.Add("✓ 已删除卸载信息");
            }
            catch (Exception ex)
            {
                lines.Add($"! 删除卸载信息失败：{ex.Message}");
            }

            lines.Add("");
            lines.Add("卸载完成。程序目录和数据目录（%APPDATA%\\KZip）需要手动删除，");
            lines.Add("或者由安装器自动处理。");

            WriteLog(lines);
            return 0;
        }
        catch (Exception ex)
        {
            lines.Add($"卸载失败：{ex.GetType().Name}: {ex.Message}");
            WriteLog(lines);
            return 1;
        }
    }

    private static void Trace(string m)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(Path.GetTempPath(), "kzip-install-trace.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {m}{Environment.NewLine}");
        }
        catch { }
    }

    private static string Version =>
        typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private static void WriteLog(List<string> lines)
    {
        try
        {
            var path = Path.Combine(Paths.LogDir, "install.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ====={Environment.NewLine}" +
                string.Join(Environment.NewLine, lines) + Environment.NewLine);
        }
        catch
        {
        }
    }
}
