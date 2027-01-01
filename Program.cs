using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

internal static class Program
{
    private static string LogDir => Paths.LogDir;

    [STAThread]
    private static void Main(string[] args)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

        ApplicationConfiguration.Initialize();

        TempCopyCleaner.SweepOnStartup();

        if (args.Length >= 2 && args[0].Equals("--install", StringComparison.OrdinalIgnoreCase))
        {
            Environment.Exit(Installer.Install(
                args[1],
                args.Contains("--with-associations")));
            return;
        }

        if (args.Length >= 1 && args[0].Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
        {
            Environment.Exit(Installer.Uninstall());
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--compress-each", StringComparison.OrdinalIgnoreCase))
        {
            var settings = SettingsStore.Load();
            var format = Enum.TryParse<OutFormat>(settings.DefaultFormat, ignoreCase: true, out var eachFormat)
                ? eachFormat
                : OutFormat.Zip;
            var level = settings.CompressionLevel;

            Environment.Exit(EachCompressRunner.RunCore(
                args.Skip(1).Where(a => !a.Equals("--delete-source")).ToArray(),
                format,
                level,
                deleteSource: args.Contains("--delete-source")));
            return;
        }

        if (args.Length >= 3 && args[0].Equals("--compress-one", StringComparison.OrdinalIgnoreCase))
        {
            var format = Enum.TryParse<OutFormat>(args[1], ignoreCase: true, out var oneFormat)
                ? oneFormat
                : OutFormat.Zip;
            var level = SettingsStore.Load().CompressionLevel;
            Environment.Exit(EachCompressRunner.RunSingle(
                args.Skip(2).Where(a => !a.Equals("--delete-source")).ToArray(),
                format,
                level,
                deleteSource: args.Contains("--delete-source")));
            return;
        }

        if (args.Length >= 1 && args[0].Equals("--compress", StringComparison.OrdinalIgnoreCase))
        {
            Environment.Exit(RunNewArchive(args.Skip(1).Where(a => !a.Equals("--quiet", StringComparison.OrdinalIgnoreCase)).ToArray()));
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--extract-here", StringComparison.OrdinalIgnoreCase))
        {
            var target = FirstPositional(args);
            if (target is null)
            {
                Environment.Exit(2);
                return;
            }

            Environment.Exit(CliRunner.Extract(
                target,
                toSubfolder: false,
                quiet: args.Contains("--quiet"),
                deleteSource: args.Contains("--delete-source")));
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--extract-to", StringComparison.OrdinalIgnoreCase))
        {
            var target = FirstPositional(args);
            if (target is null)
            {
                Environment.Exit(2);
                return;
            }

            Environment.Exit(CliRunner.Extract(
                target,
                toSubfolder: true,
                quiet: args.Contains("--quiet"),
                deleteSource: args.Contains("--delete-source")));
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--extract-smart", StringComparison.OrdinalIgnoreCase))
        {
            var target = FirstPositional(args);
            if (target is null)
            {
                Environment.Exit(2);
                return;
            }

            Environment.Exit(CliRunner.Extract(
                target,
                CliRunner.ExtractMode.Smart,
                quiet: args.Contains("--quiet"),
                deleteSource: args.Contains("--delete-source")));
            return;
        }

        if (args.Length >= 1 && args[0].Equals("--register-shell", StringComparison.OrdinalIgnoreCase))
        {
            ShellIntegration.Register();
            Environment.Exit(0);
            return;
        }

        if (args.Length >= 1 && args[0].Equals("--unregister-shell", StringComparison.OrdinalIgnoreCase))
        {
            ShellIntegration.Unregister();
            Environment.Exit(0);
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteFatal(e.ExceptionObject as Exception, "AppDomain");
        Application.ThreadException += (_, e) => WriteFatal(e.Exception, "ThreadException");
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        if (args.Length >= 1 &&
            File.Exists(args[0]) &&
            ArchiveSupport.IsKnown(args[0]))
        {
            var settings = SettingsStore.Load();
            if (settings.DoubleClickSmartExtractDelete)
            {
                Environment.Exit(CliRunner.Extract(
                    args[0], CliRunner.ExtractMode.Smart, quiet: false, deleteSource: true));
                return;
            }

            if (settings.DoubleClickSmartExtract)
            {
                Environment.Exit(CliRunner.Extract(args[0], CliRunner.ExtractMode.Smart, quiet: false));
                return;
            }
        }

        try
        {
            Application.Run(new MainForm(args.Length > 0 ? args[0] : null));
        }
        catch (Exception ex)
        {
            WriteFatal(ex, "Main");
            MessageBox.Show(ex.ToString(), "KZip 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string? FirstPositional(string[] args)
    {
        for (var i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                return args[i];
            }
        }

        return null;
    }

    private static int RunNewArchive(string[] rest)
    {
        var candidates = new List<string>();
        if (rest.Length > 0)
        {
            var start = rest[0].Equals("--", StringComparison.Ordinal) ? 1 : 0;
            for (var i = start; i < rest.Length; i++)
            {
                var path = rest[i];
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                if (!Path.IsPathRooted(path))
                {
                    path = Path.GetFullPath(path);
                }

                candidates.Add(path);
            }
        }

        var sources = candidates.Count == 0
            ? []
            : SelectionBatch.Join([.. candidates], "new");

        if (sources is null)
        {
            return 0;
        }

        sources = SelectionBatch.CleanPaths(sources);

        if (sources.Count == 0)
        {
            Application.Run(new MainForm(null));
            return 0;
        }

        using var form = new MainForm(null) { ShowInTaskbar = true };
        form.Show();
        form.BeginNewArchive(sources);
        Application.Run();
        form.Close();
        return 0;
    }

    private static void WriteFatal(Exception? ex, string source)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            File.AppendAllText(
                Path.Combine(LogDir, "fatal.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] {ex}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
