using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace KZipSetup;

internal static class Program
{
    private const string AppName = "KZip";
    private const string PayloadResource = "payload.zip";

    [STAThread]
    private static int Main(string[] argv)
    {
        ApplicationConfiguration.Initialize();

        if (argv.Length >= 1)
        {
            var verb = argv[0].ToLowerInvariant();

            if (verb == "--install" && argv.Length >= 2)
            {
                var code = SilentInstall(argv[1], argv.Contains("--with-associations"));
                return code;
            }

            if (verb == "--uninstall")
            {
                return SilentUninstall();
            }

            if (verb == "--verify-payload" && argv.Length == 2)
            {
                using var data = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource);
                if (data is null) return 2;
                var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                return digest.Equals(argv[1], StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            }
        }

        Application.Run(new SetupForm());
        return 0;
    }

    internal static int SilentInstall(string installDir, bool withAssociations)
    {
        SetupLog($"=== 静默安装开始 dir={installDir} assoc={withAssociations}");

        try
        {
            ExtractPayload(installDir, null);
            SetupLog("① 解压完成");

            var args = new List<string> { "--install", installDir };

            if (withAssociations)
            {
                args.Add("--with-associations");
            }

            RunKZip(installDir, args);
            SetupLog("② KZip --install 完成");

            CreateShortcuts(installDir);
            SetupLog("③ 快捷方式创建完成");

            return 0;
        }
        catch (Exception ex)
        {
            SetupLog("静默安装失败：" + ex);
            return 1;
        }
    }

    internal static int SilentUninstall()
    {
        try
        {
            var dir = InstalledDirectory;

            if (dir is not null)
            {
                RunKZip(dir, new List<string> { "--uninstall" });
                RemoveShortcuts();
            }

            return 0;
        }
        catch (Exception ex)
        {
            SetupLog("静默卸载失败：" + ex);
            return 1;
        }
    }

    internal static string? InstalledDirectory
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KZip");

                return key?.GetValue("InstallLocation") as string;
            }
            catch
            {
                return null;
            }
        }
    }

    internal static void ExtractPayload(string targetDir, IProgress<string>? progress)
    {
        targetDir = Path.GetFullPath(targetDir);
        if (Path.GetPathRoot(targetDir) == targetDir)
            throw new IOException("请选择 KZip 专用文件夹。");
        Directory.CreateDirectory(targetDir);
        if (Directory.EnumerateFileSystemEntries(targetDir).Any() &&
            !(File.Exists(Path.Combine(targetDir, "KZip.exe")) && File.Exists(Path.Combine(targetDir, "KZip.dll"))))
            throw new IOException("此目录已有其他文件，请选择空文件夹或现有 KZip 安装目录。");

        var asm = Assembly.GetExecutingAssembly();

        using var stream = asm.GetManifestResourceStream(PayloadResource)
                           ?? throw new InvalidOperationException(
                               "安装包损坏：找不到内嵌的程序文件。请重新下载安装包。");

        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var root = Path.TrimEndingDirectorySeparator(targetDir) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            var fullPath = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("安装包中包含无效路径。");
            for (var p = fullPath; p != null && p.Length >= root.Length - 1; p = Path.GetDirectoryName(p))
            {
                if (Path.Exists(p) && File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("安装位置包含链接，请选择其他目录。");
            }
        }

        var total = zip.Entries.Count;
        var done = 0;

        foreach (var entry in zip.Entries)
        {
            done++;

            var destPath = Path.Combine(targetDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar));

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);

            try
            {
                entry.ExtractToFile(destPath, overwrite: true);
            }
            catch (IOException ex)
            {
                throw new IOException(
                    $"无法写入 {entry.FullName}，可能 KZip 正在运行。请先关闭它再安装。{Environment.NewLine}{ex.Message}",
                    ex);
            }

            if (done % 20 == 0 || done == total)
            {
                progress?.Report($"正在解压… {done}/{total}");
            }
        }
    }

    internal static void RunKZip(string installDir, List<string> args)
    {
        var exe = Path.Combine(installDir, "KZip.exe");

        if (!File.Exists(exe))
        {
            throw new FileNotFoundException($"安装目录里找不到 KZip.exe：{exe}");
        }

        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = installDir,
        };

        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var proc = Process.Start(psi)
                         ?? throw new InvalidOperationException("无法启动 KZip.exe");

        var output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
        proc.WaitForExit(60000);

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"KZip 返回错误（退出码 {proc.ExitCode}）：{Environment.NewLine}{output}");
        }
    }

    internal static string? ExistingInstallDir
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\KZip");

                var dir = key?.GetValue("InstallLocation") as string;

                if (string.IsNullOrWhiteSpace(dir))
                {
                    return null;
                }

                return File.Exists(Path.Combine(dir, "KZip.exe")) ? dir : null;
            }
            catch
            {
                return null;
            }
        }
    }

    internal static void NotifyShell()
    {
        try
        {
            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
        }
    }

    private const int ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    internal static void CreateShortcuts(string installDir, bool desktop = true)
    {
        var exe = Path.Combine(installDir, "KZip.exe");

        var startMenu = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);

        Directory.CreateDirectory(startMenu);

        CreateLink(
            Path.Combine(startMenu, "KZip.lnk"),
            exe, installDir, "");

        if (desktop)
        {
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            CreateLink(
                Path.Combine(desktopDir, "KZip.lnk"),
                exe, installDir, "");
        }

        NotifyShell();
    }

    private static void CreateLink(string linkPath, string target, string workDir, string args)
    {
        try
        {
            var script =
                "$ws = New-Object -ComObject WScript.Shell; " +
                $"$s = $ws.CreateShortcut('{linkPath.Replace("'", "''")}'); " +
                $"$s.TargetPath = '{target.Replace("'", "''")}'; " +
                $"$s.WorkingDirectory = '{workDir.Replace("'", "''")}'; " +
                $"$s.IconLocation = '{target.Replace("'", "''")},0'; " +
                (string.IsNullOrEmpty(args) ? "" : $"$s.Arguments = '{args.Replace("'", "''")}'; ") +
                "$s.Save()";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);

            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
        }
        catch
        {
        }
    }

    internal static void RemoveShortcuts()
    {
        try
        {
            var startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);

            if (Directory.Exists(startMenu))
            {
                Directory.Delete(startMenu, recursive: true);
            }

            var desktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "KZip.lnk");

            if (File.Exists(desktop))
            {
                File.Delete(desktop);
            }
        }
        catch
        {
        }
    }

    internal static void SetupLog(string message)
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "KZipSetup.log");
            File.AppendAllText(path,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    internal static string DefaultInstallDir =>
        ExistingInstallDir ??
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", AppName);
}
