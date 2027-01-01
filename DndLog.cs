using System;
using System.IO;
using System.Text;

namespace KZip;

public static class DndLog
{
    private static readonly object Gate = new();

    private static string Dir => Paths.LogDir;

    private static string FilePath => Path.Combine(Dir, "dnd.log");

    public static string LogPath => FilePath;

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 2 * 1024 * 1024)
                {
                    File.Move(FilePath, FilePath + ".old", true);
                }

                using var stream = new FileStream(
                    FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                var bytes = Encoding.UTF8.GetBytes(
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }
        catch
        {
        }
    }
}
