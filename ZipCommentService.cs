using System;
using System.IO;
using System.Text;

namespace KZip;

public static class ZipCommentService
{
    private const uint EocdSignature = 0x06054b50;

    public static string? Get(string zipPath)
    {
        using var stream = File.OpenRead(zipPath);
        var eocd = FindEocd(stream, out var commentLength);
        if (eocd < 0 || commentLength == 0)
        {
            return "";
        }

        stream.Seek(eocd + 22, SeekOrigin.Begin);
        var bytes = new byte[commentLength];
        var read = stream.Read(bytes, 0, bytes.Length);
        if (read <= 0)
        {
            return "";
        }

        return Decode(bytes.AsSpan(0, read));
    }

    public static void Set(string zipPath, string comment)
    {
        var bytes = Encoding.UTF8.GetBytes(comment ?? "");
        if (bytes.Length > 65535)
        {
            throw new InvalidOperationException("注释太长（最多 65535 字节）。");
        }

        using var stream = new FileStream(zipPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var eocd = FindEocd(stream, out _);
        if (eocd < 0)
        {
            throw new InvalidDataException("没有找到 ZIP 的 EOCD，无法写注释。");
        }

        stream.Seek(eocd + 20, SeekOrigin.Begin);
        stream.WriteByte((byte)(bytes.Length & 0xFF));
        stream.WriteByte((byte)((bytes.Length >> 8) & 0xFF));
        stream.Write(bytes, 0, bytes.Length);
        stream.SetLength(eocd + 22 + bytes.Length);
        stream.Flush();
    }

    private static long FindEocd(Stream stream, out int commentLength)
    {
        commentLength = 0;
        if (stream.Length < 22)
        {
            return -1;
        }

        var tailLength = (int)Math.Min(65557, stream.Length);
        var tail = new byte[tailLength];
        stream.Seek(stream.Length - tailLength, SeekOrigin.Begin);
        var read = stream.Read(tail, 0, tailLength);
        if (read < 22)
        {
            return -1;
        }

        for (var i = read - 22; i >= 0; i--)
        {
            if (BitConverter.ToUInt32(tail, i) != EocdSignature)
            {
                continue;
            }

            var length = BitConverter.ToUInt16(tail, i + 20);
            if (i + 22 + length > read)
            {
                continue;
            }

            commentLength = length;
            return stream.Length - tailLength + i;
        }

        return -1;
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var strictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
            return strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
        }

        try
        {
            return Encoding.GetEncoding(54936).GetString(bytes);
        }
        catch
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
