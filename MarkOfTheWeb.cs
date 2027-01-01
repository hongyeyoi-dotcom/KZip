using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace KZip;

internal static class MarkOfTheWeb
{
    internal const int ZoneInternet = 3;

    internal static bool Apply(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var root = Path.GetPathRoot(Path.GetFullPath(path));

            if (root is not null)
            {
                var drive = new DriveInfo(root);

                if (drive.DriveFormat is not ("NTFS" or "ReFS"))
                {
                    return false;
                }
            }

            if (WriteStream(path))
            {
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool WriteStream(string path)
    {
        try
        {
            const string content =
                "[ZoneTransfer]\r\n" +
                "ZoneId=3\r\n" +
                "ReferrerUrl=KZip\r\n" +
                "HostUrl=about:internet\r\n";

            using var stream = new FileStream(
                path + ":Zone.Identifier",
                FileMode.Create,
                FileAccess.Write,
                FileShare.None);

            var bytes = Encoding.ASCII.GetBytes(content);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();

            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static int ReadZoneId(string path)
    {
        try
        {
            using var stream = new FileStream(
                path + ":Zone.Identifier", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

            using var reader = new StreamReader(stream, Encoding.ASCII);
            var text = reader.ReadToEnd();

            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();

                if (trimmed.StartsWith("ZoneId=", StringComparison.OrdinalIgnoreCase))
                {
                    return int.TryParse(trimmed[7..].Trim(), out var id) ? id : 0;
                }
            }

            return 0;
        }
        catch
        {
            return 0;
        }
    }
}
