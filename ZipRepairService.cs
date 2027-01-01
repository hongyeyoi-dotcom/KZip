using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace KZip;

public sealed class RepairReport
{
    public int Found { get; set; }
    public int Written { get; set; }
    public int Skipped { get; set; }
    public List<string> Notes { get; } = [];
}

public static class ZipRepairService
{
    private const uint LocalSig = 0x04034b50;
    private const uint CentralSig = 0x02014b50;
    private const uint EndSig = 0x06054b50;
    private const uint DescriptorSig = 0x08074b50;

    private sealed class LocalEntry
    {
        public long HeaderOffset;
        public ushort Flags;
        public ushort Method;
        public ushort Time;
        public ushort Date;
        public uint Crc;
        public long CompressedSize;
        public long UncompressedSize;
        public byte[] Name = [];
        public long DataOffset;
        public bool Truncated;
    }

    public static RepairReport Repair(string source, string destination, IProgress<string>? log, CancellationToken token)
    {
        var report = new RepairReport();
        var length = new FileInfo(source).Length;
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        var entries = new List<LocalEntry>();
        long position = 0;

        log?.Report($"分析 {Path.GetFileName(source)}（{ArchiveItem.FormatSize(length)}）...");

        while (position + 30 <= length)
        {
            token.ThrowIfCancellationRequested();
            var entry = TryReadLocal(input, position, length);
            if (entry is null)
            {
                position++;
                continue;
            }

            report.Found++;
            long dataEnd;
            if (entry.CompressedSize == 0 && (entry.Flags & 8) != 0)
            {
                var next = FindNextSignature(input, entry.DataOffset, length);
                if (next < 0)
                {
                    next = length;
                }

                var descriptorStart = next - 16;
                if (descriptorStart >= entry.DataOffset && ReadUInt32(input, descriptorStart) == DescriptorSig)
                {
                    entry.Crc = ReadUInt32(input, descriptorStart + 4);
                    entry.CompressedSize = (long)ReadUInt32(input, descriptorStart + 8);
                    entry.UncompressedSize = (long)ReadUInt32(input, descriptorStart + 12);
                    dataEnd = descriptorStart;
                }
                else
                {
                    entry.CompressedSize = next - entry.DataOffset;
                    dataEnd = next;
                }
            }
            else
            {
                dataEnd = entry.DataOffset + entry.CompressedSize;
            }

            if (entry.CompressedSize <= 0)
            {
                position = Math.Max(entry.DataOffset + 1, position + 1);
                continue;
            }

            if (dataEnd > length)
            {
                entry.Truncated = true;
                entry.CompressedSize = Math.Max(0, length - entry.DataOffset);
                dataEnd = length;
            }

            if (entry.CompressedSize == 0)
            {
                position = Math.Max(entry.DataOffset + 1, position + 1);
                continue;
            }

            if (entry.UncompressedSize == 0 || entry.Crc == 0)
            {
                TryRecoverCrc(input, entry, token);
            }

            entries.Add(entry);
            log?.Report($"发现：{DecodeName(entry.Name, entry.Flags)}  压缩 {ArchiveItem.FormatSize(entry.CompressedSize)}" +
                        (entry.Truncated ? "（末尾不完整）" : ""));

            position = Math.Max(dataEnd, entry.DataOffset + 1);
        }

        if (entries.Count == 0)
        {
            throw new InvalidDataException("没有找到可修复的 ZIP 数据。");
        }

        log?.Report($"共发现 {entries.Count} 个条目，开始重建...");

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var central = new List<(LocalEntry Entry, long LocalOffset)>();
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();

                if (entry.CompressedSize > uint.MaxValue || entry.UncompressedSize > uint.MaxValue ||
                    entry.DataOffset > uint.MaxValue || output.Position > uint.MaxValue)
                {
                    report.Skipped++;
                    report.Notes.Add($"跳过（超过 4GB，需要 Zip64）：{DecodeName(entry.Name, entry.Flags)}");
                    continue;
                }

                var localOffset = output.Position;
                WriteLocalHeader(output, entry);
                input.Position = entry.DataOffset;
                CopyBytes(input, output, entry.CompressedSize, token);
                central.Add((entry, localOffset));
                report.Written++;
            }

            var centralStart = output.Position;
            foreach (var (entry, offset) in central)
            {
                WriteCentralHeader(output, entry, offset);
            }

            var centralSize = output.Position - centralStart;
            WriteEndRecord(output, central.Count, centralStart, centralSize);
        }

        log?.Report($"修复完成：写入 {report.Written} 个条目，跳过 {report.Skipped} 个。");
        return report;
    }

    private static LocalEntry? TryReadLocal(FileStream fs, long position, long length)
    {
        if (position + 30 > length)
        {
            return null;
        }

        var header = new byte[30];
        fs.Position = position;
        if (fs.Read(header, 0, 30) != 30 || BitConverter.ToUInt32(header, 0) != LocalSig)
        {
            return null;
        }

        var flags = BitConverter.ToUInt16(header, 6);
        var method = BitConverter.ToUInt16(header, 8);
        var time = BitConverter.ToUInt16(header, 10);
        var date = BitConverter.ToUInt16(header, 12);
        var crc = BitConverter.ToUInt32(header, 14);
        var compressed = BitConverter.ToUInt32(header, 18);
        var uncompressed = BitConverter.ToUInt32(header, 22);
        var nameLength = BitConverter.ToUInt16(header, 26);
        var extraLength = BitConverter.ToUInt16(header, 28);

        if (nameLength == 0 || nameLength > 4096)
        {
            return null;
        }

        var dataOffset = position + 30 + nameLength + extraLength;
        if (dataOffset > length)
        {
            return null;
        }

        var name = new byte[nameLength];
        fs.Position = position + 30;
        if (fs.Read(name, 0, nameLength) != nameLength)
        {
            return null;
        }

        if (method != 0 && method != 8 && method != 12 && method != 14 && method != 99)
        {
            return null;
        }

        return new LocalEntry
        {
            HeaderOffset = position,
            Flags = flags,
            Method = method,
            Time = time,
            Date = date,
            Crc = crc,
            CompressedSize = compressed,
            UncompressedSize = uncompressed,
            Name = name,
            DataOffset = dataOffset,
        };
    }

    private static void TryRecoverCrc(FileStream fs, LocalEntry entry, CancellationToken token)
    {
        try
        {
            if (entry.Method == 0)
            {
                fs.Position = entry.DataOffset;
                var crc = new Crc32();
                var buffer = new byte[1 << 20];
                long remaining = entry.CompressedSize;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var read = fs.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read <= 0)
                    {
                        break;
                    }

                    crc.Append(buffer, read);
                    remaining -= read;
                }

                entry.Crc = crc.Value;
                entry.UncompressedSize = entry.CompressedSize;
                return;
            }

            if (entry.Method == 8)
            {
                fs.Position = entry.DataOffset;
                using var deflate = new DeflateStream(new SubStream(fs, entry.CompressedSize), CompressionMode.Decompress);
                var crc = new Crc32();
                var buffer = new byte[1 << 20];
                long total = 0;
                int read;
                while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    crc.Append(buffer, read);
                    total += read;
                }

                if (total > 0)
                {
                    entry.Crc = crc.Value;
                    entry.UncompressedSize = total;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
        }
    }

    private static long FindNextSignature(FileStream fs, long start, long length)
    {
        var buffer = new byte[1 << 20];
        long position = start;
        while (position < length)
        {
            fs.Position = position;
            var read = fs.Read(buffer, 0, (int)Math.Min(buffer.Length, length - position));
            if (read < 4)
            {
                return -1;
            }

            for (var i = 0; i <= read - 4; i++)
            {
                var sig = BitConverter.ToUInt32(buffer, i);
                if (sig is LocalSig or CentralSig or EndSig)
                {
                    return position + i;
                }
            }

            position += read - 3;
        }

        return -1;
    }

    private static uint ReadUInt32(FileStream fs, long position)
    {
        var buffer = new byte[4];
        fs.Position = position;
        return fs.Read(buffer, 0, 4) == 4 ? BitConverter.ToUInt32(buffer, 0) : 0;
    }

    private static void WriteLocalHeader(Stream output, LocalEntry entry)
    {
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write(LocalSig);
        writer.Write((ushort)20);
        writer.Write((ushort)(entry.Flags & ~8));
        writer.Write(entry.Method);
        writer.Write(entry.Time);
        writer.Write(entry.Date);
        writer.Write(entry.Crc);
        writer.Write((uint)entry.CompressedSize);
        writer.Write((uint)entry.UncompressedSize);
        writer.Write((ushort)entry.Name.Length);
        writer.Write((ushort)0);
        writer.Write(entry.Name);
    }

    private static void WriteCentralHeader(Stream output, LocalEntry entry, long localOffset)
    {
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write(CentralSig);
        writer.Write((ushort)20);
        writer.Write((ushort)20);
        writer.Write((ushort)(entry.Flags & ~8));
        writer.Write(entry.Method);
        writer.Write(entry.Time);
        writer.Write(entry.Date);
        writer.Write(entry.Crc);
        writer.Write((uint)entry.CompressedSize);
        writer.Write((uint)entry.UncompressedSize);
        writer.Write((ushort)entry.Name.Length);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write(0u);
        writer.Write((uint)localOffset);
        writer.Write(entry.Name);
    }

    private static void WriteEndRecord(Stream output, int count, long centralStart, long centralSize)
    {
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        writer.Write(EndSig);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)count);
        writer.Write((ushort)count);
        writer.Write((uint)centralSize);
        writer.Write((uint)centralStart);
        writer.Write((ushort)0);
    }

    private static void CopyBytes(Stream input, Stream output, long count, CancellationToken token)
    {
        var buffer = new byte[1 << 20];
        var remaining = count;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            var read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read <= 0)
            {
                break;
            }

            output.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private static string DecodeName(byte[] name, ushort flags)
    {
        try
        {
            if ((flags & 0x800) != 0)
            {
                return Encoding.UTF8.GetString(name);
            }

            return Encoding.GetEncoding(936).GetString(name);
        }
        catch
        {
            return Encoding.UTF8.GetString(name);
        }
    }

    private sealed class SubStream(Stream inner, long length) : Stream
    {
        private long _remaining = length;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length { get; } = length;

        public override long Position
        {
            get => Length - _remaining;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0)
            {
                return 0;
            }

            var read = inner.Read(buffer, offset, (int)Math.Min(count, _remaining));
            _remaining -= read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Crc32
    {
        private static readonly uint[] Table = BuildTable();
        private uint _crc = 0xFFFFFFFF;

        public uint Value => _crc ^ 0xFFFFFFFF;

        public void Append(byte[] buffer, int count)
        {
            for (var i = 0; i < count; i++)
            {
                _crc = Table[(_crc ^ buffer[i]) & 0xFF] ^ (_crc >> 8);
            }
        }

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var value = i;
                for (var bit = 0; bit < 8; bit++)
                {
                    value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
                }

                table[i] = value;
            }

            return table;
        }
    }
}
