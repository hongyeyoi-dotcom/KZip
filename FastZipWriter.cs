using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KZip;

internal static class FastZipWriter
{
    private static int ChunkSizeFor(int level) => 1 << 20;

    private static int ChunkSizeForLargeFile(int level, long size)
    {
        var baseline = ChunkSizeFor(level);
        var wanted = (long)baseline;
        while (size / wanted > MaxChunksPerFile)
        {
            wanted <<= 1;
            if (wanted >= MaxChunkSize)
            {
                return MaxChunkSize;
            }
        }

        return (int)wanted;
    }

    private const int MaxChunksPerFile = 128;

    private const int MaxChunkSize = 16 << 20;

    private const long Zip64EntryThreshold = 0xF0000000L;

    public readonly record struct Entry(
        string Key,
        string FullPath,
        bool IsDirectory,
        long Size,
        DateTime Modified);

    private sealed record CentralEntry(
        byte[] Name,
        ushort VersionNeeded,
        ushort Flags,
        ushort Method,
        uint Crc,
        long CompressedSize,
        long UncompressedSize,
        long Offset,
        bool Zip64Sizes,
        ushort Time,
        ushort Date);

    private const long SmallFileMaxBytes = 8L << 20;

    private static long SingleChunkLimit(int level) => SmallFileMaxBytes;

    private const ushort EntryFlags = 0x800 | 0x8;

    private const FileShare SourceShare = FileShare.ReadWrite | FileShare.Delete;

    private static bool CanRead(string path)
    {
        try
        {
            using var probe = new FileStream(
                path, FileMode.Open, FileAccess.Read, SourceShare, 1, FileOptions.None);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static IReadOnlyList<Entry> FilterUnreadable(
        IReadOnlyList<Entry> entries,
        List<string> skipped,
        VolumeShadow.Holder? shadow,
        bool useVolumeShadow)
    {
        var hasFiles = false;
        for (var i = 0; i < entries.Count; i++)
        {
            if (!entries[i].IsDirectory)
            {
                hasFiles = true;
                break;
            }
        }

        if (!hasFiles)
        {
            return entries;
        }

        var live = new List<Entry>(entries.Count);
        var locked = new List<Entry>();
        foreach (var candidate in entries)
        {
            if (candidate.IsDirectory || CanRead(candidate.FullPath))
            {
                live.Add(candidate);
                continue;
            }

            locked.Add(candidate);
        }

        if (locked.Count == 0)
        {
            return live;
        }

        if (!useVolumeShadow)
        {
            skipped.AddRange(locked.Select(e => e.FullPath));
        }
        else
        {
            if (shadow is not null && shadow.Value is null)
            {
                shadow.Value = VolumeShadow.TryCreate(locked.Select(e => e.FullPath), out var reason);
                if (shadow.Value is null && reason is not null)
                {
                    DndLog.Write($"卷影副本不可用，退回到跳过独占文件：{reason}");
                }
            }

            foreach (var candidate in locked)
            {
                var mapped = shadow?.Value?.MapPath(candidate.FullPath);
                if (mapped is not null && CanRead(mapped))
                {
                    live.Add(candidate with { FullPath = mapped });
                    continue;
                }

                skipped.Add(candidate.FullPath);
            }
        }

        if (skipped.Count > 0 && !live.Any(e => !e.IsDirectory))
        {
            throw new IOException(
                $"所有文件都无法读取（共 {skipped.Count} 个被其他程序独占）：{string.Join("；", skipped.Take(3))}");
        }

        return live;
    }

    public static void Create(
        string outputPath,
        IReadOnlyList<Entry> entries,
        int level,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        PauseToken? pause = null,
        Action<IReadOnlyList<string>>? onSkipped = null,
        bool useVolumeShadow = false)
    {
        var skipped = new List<string>();
        using var shadowHolder = new VolumeShadow.Holder();
        entries = FilterUnreadable(entries, skipped, shadowHolder, useVolumeShadow);

        var compression = MapLevel(level);
        var totalBytes = entries.Where(e => !e.IsDirectory).Sum(e => Math.Max(0, e.Size));
        var doneBytes = 0L;
        var doneFiles = 0;
        var central = new List<CentralEntry>(entries.Count);

        byte[]? scratch = null;

        using var output = new FileStream(
            outputPath, FileMode.Create, FileAccess.Write, FileShare.None,
            1 << 20, FileOptions.SequentialScan);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        long? lastReport = null;
        void Report(CreateProgress p, bool force = false)
        {
            if (progress is null)
            {
                return;
            }

            var now = clock.ElapsedMilliseconds;
            if (!force && lastReport is { } previous && now - previous < 25)
            {
                return;
            }

            lastReport = now;
            progress.Report(p);
        }

        var inflight = new Queue<PendingSmall>();
        var singleChunkLimit = SingleChunkLimit(level);
        var budget = Math.Max(2, Math.Min(Environment.ProcessorCount, 16));

        var availableRam = AvailablePhysicalBytes();
        if (availableRam > 0)
        {
            var byMemory = (int)Math.Max(1, availableRam / 2 / Math.Max(1, singleChunkLimit * 3));
            budget = Math.Max(1, Math.Min(budget, byMemory));
        }

        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();

            var nameBytes = Encoding.UTF8.GetBytes(entry.Key.Replace('\\', '/').TrimStart('/'));
            var (time, date) = DosTime(entry.Modified);

            if (entry.IsDirectory)
            {
                var offset = output.Position;
                var name = nameBytes.Length > 0 && nameBytes[^1] == (byte)'/'
                    ? nameBytes
                    : [.. nameBytes, (byte)'/'];

                WriteLocalHeader(output, name, versionNeeded: 10, flags: 0x800, method: 0,
                    crc: 0, compressed: 0, uncompressed: 0, time, date, zip64Extra: false);

                central.Add(new CentralEntry(name, 10, 0x800, 0, 0, 0, 0, offset, false, time, date));
                Report(Snapshot(doneFiles, entries.Count, entry.Key, doneBytes, totalBytes, 0, 0));
                doneFiles++;
                continue;
            }

            var size = Math.Max(0, entry.Size);
            var zip64 = size >= Zip64EntryThreshold;
            var versionNeeded = (ushort)(zip64 ? 45 : 20);

            if (!zip64 && size <= singleChunkLimit)
            {
                var item = new PendingSmall(entry, nameBytes, time, date, Task.Run(
                    () => CompressSmallFile(entry.FullPath, size, compression, token, pause), token));

                inflight.Enqueue(item);
                Report(Snapshot(doneFiles, entries.Count, entry.Key, doneBytes, totalBytes, 0, size));
                while (inflight.Count >= budget)
                {
                    FlushOne();
                }

                continue;
            }

            var offset0 = output.Position;
            WriteLocalHeader(output, nameBytes, versionNeeded, EntryFlags, method: 8,
                crc: 0, compressed: 0, uncompressed: 0, time, date, zip64Extra: zip64);

            var (crc, compressedSize, uncompressedSize) = CompressFile(
                output, entry.FullPath, size, compression, level, zip64, token, pause, scratch ??= new byte[MaxChunkSize],
                (read, fileSize) => Report(Snapshot(
                    doneFiles, entries.Count, entry.Key, doneBytes + read, totalBytes, read, fileSize)));

            WriteDataDescriptor(output, zip64, crc, compressedSize, uncompressedSize);

            doneBytes += size;
            doneFiles++;
            central.Add(new CentralEntry(
                nameBytes, versionNeeded, EntryFlags, 8, crc, compressedSize, uncompressedSize,
                offset0, zip64, time, date));

            Report(Snapshot(doneFiles, entries.Count, entry.Key, doneBytes, totalBytes, size, size), force: true);
        }

        while (inflight.Count > 0)
        {
            FlushOne();
        }

        var centralStart = output.Position;
        foreach (var item in central)
        {
            WriteCentralHeader(output, item, output.Position);
        }

        var centralSize = output.Position - centralStart;
        WriteEndOfCentralDirectory(output, central.Count, centralStart, centralSize);
        output.Flush();

        if (skipped.Count > 0)
        {
            onSkipped?.Invoke(skipped);
        }

        progress?.Report(new CreateProgress
        {
            Done = entries.Count,
            Total = entries.Count,
            Current = "",
            DoneBytes = totalBytes,
            TotalBytes = totalBytes,
            CurrentBytes = 0,
            CurrentTotalBytes = 0,
        });

        return;

        void FlushOne()
        {
            var item = inflight.Dequeue();
            var chunk = item.Task.GetAwaiter().GetResult();
            var size = Math.Max(0, item.Entry.Size);
            var offset = output.Position;

            WriteLocalHeader(output, item.Name, 20, EntryFlags, method: 8,
                crc: 0, compressed: 0, uncompressed: 0, item.Time, item.Date, zip64Extra: false);

            output.Write(chunk.Data, 0, chunk.Data.Length);
            WriteDataDescriptor(
                output, zip64: false, chunk.Crc, chunk.Data.Length, chunk.UncompressedLength);

            doneBytes += size;
            doneFiles++;
            central.Add(new CentralEntry(
                item.Name, 20, EntryFlags, 8, chunk.Crc, chunk.Data.Length, chunk.UncompressedLength,
                offset, false, item.Time, item.Date));

            Report(Snapshot(
                doneFiles, entries.Count, item.Entry.Key, doneBytes, totalBytes, size, size));
        }
    }

    private sealed record PendingSmall(
        Entry Entry, byte[] Name, ushort Time, ushort Date, Task<Chunk> Task);

    private static Chunk CompressSmallFile(
        string path,
        long size,
        CompressionLevel level,
        CancellationToken token,
        PauseToken? pause)
    {
        pause?.Wait(token);

        var rented = System.Buffers.ArrayPool<byte>.Shared.Rent(Math.Max(1, (int)size));
        try
        {
            using var input = new FileStream(
                path, FileMode.Open, FileAccess.Read, SourceShare, 1 << 16, FileOptions.SequentialScan);
            var read = ReadFully(input, rented, (int)size);

            return DeflateChunk(rented, 0, read, level, isLast: true);
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static CreateProgress Snapshot(
        int done, int total, string current, long doneBytes, long totalBytes,
        long currentBytes = 0, long currentTotalBytes = 0) => new()
    {
        Done = Math.Min(done, total),
        Total = total,
        Current = current,
        DoneBytes = doneBytes,
        TotalBytes = totalBytes,
        CurrentBytes = currentBytes,
        CurrentTotalBytes = currentTotalBytes,
    };

    private static CompressionLevel MapLevel(int level) => level switch
    {
        <= 0 => CompressionLevel.NoCompression,
        <= 2 => CompressionLevel.Fastest,
        <= 7 => CompressionLevel.Optimal,
        _ => CompressionLevel.SmallestSize,
    };

    private static (uint Crc, long Compressed, long Uncompressed) CompressFile(
        Stream output,
        string path,
        long size,
        CompressionLevel level,
        int rawLevel,
        bool zip64,
        CancellationToken token,
        PauseToken? pause,
        byte[] buffer,
        Action<long, long>? onRead)
    {
        var chunkSize = ChunkSizeForLargeFile(rawLevel, size);
        var chunkCount = size == 0 ? 1 : (int)((size + chunkSize - 1) / chunkSize);

        var parallelism = Math.Max(1, Math.Min(Environment.ProcessorCount, 16));
        var availableRam = AvailablePhysicalBytes();
        if (availableRam > 0)
        {
            var perThread = (long)chunkSize * 3;
            var byMemory = (int)Math.Max(1, availableRam / 2 / perThread);
            parallelism = Math.Max(1, Math.Min(parallelism, byMemory));
        }

        var pending = new Queue<(Task<Chunk> Task, byte[] Buffer)>();

        var pool = new Stack<byte[]>(parallelism + 1);
        for (var i = 0; i <= parallelism; i++)
        {
            pool.Push(System.Buffers.ArrayPool<byte>.Shared.Rent(chunkSize));
        }

        uint totalCrc = 0;
        long totalCompressed = 0;
        long totalUncompressed = 0;
        long readSoFar = 0;

        using var input = new FileStream(
            path, FileMode.Open, FileAccess.Read, SourceShare,
            1 << 18, FileOptions.SequentialScan);

        for (var i = 0; i < chunkCount; i++)
        {
            token.ThrowIfCancellationRequested();

            pause?.Wait(token);

            var want = (int)Math.Min(chunkSize, Math.Max(0, size - (long)i * chunkSize));
            var payload = pool.Count > 0 ? pool.Pop() : System.Buffers.ArrayPool<byte>.Shared.Rent(chunkSize);
            var read = ReadFully(input, payload, want);
            var isLast = i == chunkCount - 1;

            if (chunkCount == 1)
            {
                Drain(DeflateChunk(payload, 0, read, level, isLast: true));
                pool.Push(payload);
            }
            else
            {
                pending.Enqueue((Task.Run(() => DeflateChunk(payload, 0, read, level, isLast), token), payload));
            }

            readSoFar += read;
            onRead?.Invoke(readSoFar, size);

            while (pending.Count >= parallelism)
            {
                var (finished, recycled) = pending.Dequeue();
                Drain(finished.GetAwaiter().GetResult());
                pool.Push(recycled);
            }
        }

        while (pending.Count > 0)
        {
            var (finished, recycled) = pending.Dequeue();
            Drain(finished.GetAwaiter().GetResult());
            pool.Push(recycled);
        }

        while (pool.Count > 0)
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(pool.Pop());
        }

        return (totalCrc, totalCompressed, totalUncompressed);

        void Drain(Chunk chunk)
        {
            output.Write(chunk.Data, 0, chunk.Data.Length);
            totalCompressed += chunk.Data.Length;
            totalUncompressed += chunk.UncompressedLength;

            totalCrc = Crc32Table.Combine(totalCrc, chunk.Crc, chunk.UncompressedLength);
        }
    }

    private readonly record struct Chunk(byte[] Data, uint Crc, int UncompressedLength);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    private static long AvailablePhysicalBytes()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatusEx>() };
            return GlobalMemoryStatusEx(ref status) ? (long)status.AvailPhys : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static Chunk DeflateChunk(byte[] payload, CompressionLevel level, bool isLast)
        => DeflateChunk(payload, 0, payload.Length, level, isLast);

    private static Chunk DeflateChunk(byte[] payload, int offset, int count, CompressionLevel level, bool isLast)
    {
        var crc = Crc32Table.Compute(payload.AsSpan(offset, count));

        if (count == 0)
        {
            return new Chunk([0x03, 0x00], crc, 0);
        }

        var stream = new MemoryStream(count / 2 + 64);
        int keep;
        using (var deflate = new DeflateStream(stream, level, leaveOpen: true))
        {
            deflate.Write(payload, offset, count);
            deflate.Flush();
            keep = (int)stream.Length;
        }

        if (isLast)
        {
            keep = (int)stream.Length;
        }

        var data = new byte[keep];
        Buffer.BlockCopy(stream.GetBuffer(), 0, data, 0, keep);
        return new Chunk(data, crc, count);
    }

    private static int ReadFully(Stream stream, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = stream.Read(buffer, total, count - total);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static (ushort Time, ushort Date) DosTime(DateTime value)
    {
        if (value.Year < 1980)
        {
            value = new DateTime(1980, 1, 1);
        }

        var date = (ushort)(((value.Year - 1980) << 9) | (value.Month << 5) | value.Day);
        var time = (ushort)((value.Hour << 11) | (value.Minute << 5) | (value.Second / 2));
        return (time, date);
    }

    private static void WriteLocalHeader(
        Stream output, byte[] name, ushort versionNeeded, ushort flags, ushort method,
        uint crc, long compressed, long uncompressed, ushort time, ushort date, bool zip64Extra)
    {
        Span<byte> head = stackalloc byte[30];
        BinaryPrimitives.WriteUInt32LittleEndian(head[0..], 0x04034b50);
        BinaryPrimitives.WriteUInt16LittleEndian(head[4..], versionNeeded);
        BinaryPrimitives.WriteUInt16LittleEndian(head[6..], flags);
        BinaryPrimitives.WriteUInt16LittleEndian(head[8..], method);
        BinaryPrimitives.WriteUInt16LittleEndian(head[10..], time);
        BinaryPrimitives.WriteUInt16LittleEndian(head[12..], date);
        BinaryPrimitives.WriteUInt32LittleEndian(head[14..], crc);
        BinaryPrimitives.WriteUInt32LittleEndian(head[18..], zip64Extra ? 0xFFFFFFFFu : (uint)compressed);
        BinaryPrimitives.WriteUInt32LittleEndian(head[22..], zip64Extra ? 0xFFFFFFFFu : (uint)uncompressed);
        BinaryPrimitives.WriteUInt16LittleEndian(head[26..], (ushort)name.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(head[28..], (ushort)(zip64Extra ? 20 : 0));
        output.Write(head);
        output.Write(name);

        if (zip64Extra)
        {
            Span<byte> extra = stackalloc byte[20];
            BinaryPrimitives.WriteUInt16LittleEndian(extra[0..], 0x0001);
            BinaryPrimitives.WriteUInt16LittleEndian(extra[2..], 16);
            BinaryPrimitives.WriteUInt64LittleEndian(extra[4..], 0);
            BinaryPrimitives.WriteUInt64LittleEndian(extra[12..], 0);
            output.Write(extra);
        }
    }

    private static void WriteDataDescriptor(
        Stream output, bool zip64, uint crc, long compressed, long uncompressed)
    {
        if (zip64)
        {
            Span<byte> buffer = stackalloc byte[24];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[0..], 0x08074b50);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[4..], crc);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[8..], (ulong)compressed);
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[16..], (ulong)uncompressed);
            output.Write(buffer);
            return;
        }

        Span<byte> small = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(small[0..], 0x08074b50);
        BinaryPrimitives.WriteUInt32LittleEndian(small[4..], crc);
        BinaryPrimitives.WriteUInt32LittleEndian(small[8..], (uint)compressed);
        BinaryPrimitives.WriteUInt32LittleEndian(small[12..], (uint)uncompressed);
        output.Write(small);
    }

    private static void WriteCentralHeader(Stream output, CentralEntry item, long currentPosition)
    {
        var sizeNeeds64 = item.UncompressedSize >= 0xFFFFFFFFL || item.CompressedSize >= 0xFFFFFFFFL;
        var offsetNeeds64 = item.Offset >= 0xFFFFFFFFL;
        var needs64 = sizeNeeds64 || offsetNeeds64;

        var extra = new byte[needs64 ? 4 + (sizeNeeds64 ? 16 : 0) + (offsetNeeds64 ? 8 : 0) : 0];
        if (needs64)
        {
            var at = 0;
            BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(at), 0x0001);
            at += 2;
            BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(at), (ushort)(extra.Length - 4));
            at += 2;

            if (sizeNeeds64)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(at), (ulong)item.UncompressedSize);
                at += 8;
                BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(at), (ulong)item.CompressedSize);
                at += 8;
            }

            if (offsetNeeds64)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(at), (ulong)item.Offset);
            }
        }

        var versionNeeded = (ushort)(item.Zip64Sizes || needs64
            ? Math.Max((int)item.VersionNeeded, 45)
            : item.VersionNeeded);

        Span<byte> head = stackalloc byte[46];
        BinaryPrimitives.WriteUInt32LittleEndian(head[0..], 0x02014b50);
        BinaryPrimitives.WriteUInt16LittleEndian(head[4..], 45);
        BinaryPrimitives.WriteUInt16LittleEndian(head[6..], versionNeeded);
        BinaryPrimitives.WriteUInt16LittleEndian(head[8..], item.Flags);
        BinaryPrimitives.WriteUInt16LittleEndian(head[10..], item.Method);
        BinaryPrimitives.WriteUInt16LittleEndian(head[12..], item.Time);
        BinaryPrimitives.WriteUInt16LittleEndian(head[14..], item.Date);
        BinaryPrimitives.WriteUInt32LittleEndian(head[16..], item.Crc);
        BinaryPrimitives.WriteUInt32LittleEndian(head[20..], sizeNeeds64 ? 0xFFFFFFFFu : (uint)item.CompressedSize);
        BinaryPrimitives.WriteUInt32LittleEndian(head[24..], sizeNeeds64 ? 0xFFFFFFFFu : (uint)item.UncompressedSize);
        BinaryPrimitives.WriteUInt16LittleEndian(head[28..], (ushort)item.Name.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(head[30..], (ushort)extra.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(head[32..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(head[34..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(head[36..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head[38..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head[42..], offsetNeeds64 ? 0xFFFFFFFFu : (uint)item.Offset);
        output.Write(head);
        output.Write(item.Name);
        output.Write(extra);
    }

    private static void WriteEndOfCentralDirectory(
        Stream output, int count, long centralStart, long centralSize)
    {
        var needs64 = count >= 0xFFFF || centralStart >= 0xFFFFFFFFL || centralSize >= 0xFFFFFFFFL;

        if (needs64)
        {
            var eocd64Position = output.Position;

            Span<byte> record = stackalloc byte[56];
            BinaryPrimitives.WriteUInt32LittleEndian(record[0..], 0x06064b50);
            BinaryPrimitives.WriteUInt64LittleEndian(record[4..], 44);
            BinaryPrimitives.WriteUInt16LittleEndian(record[12..], 45);
            BinaryPrimitives.WriteUInt16LittleEndian(record[14..], 45);
            BinaryPrimitives.WriteUInt32LittleEndian(record[16..], 0);
            BinaryPrimitives.WriteUInt32LittleEndian(record[20..], 0);
            BinaryPrimitives.WriteUInt64LittleEndian(record[24..], (ulong)count);
            BinaryPrimitives.WriteUInt64LittleEndian(record[32..], (ulong)count);
            BinaryPrimitives.WriteUInt64LittleEndian(record[40..], (ulong)centralSize);
            BinaryPrimitives.WriteUInt64LittleEndian(record[48..], (ulong)centralStart);
            output.Write(record);

            Span<byte> locator = stackalloc byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(locator[0..], 0x07064b50);
            BinaryPrimitives.WriteUInt32LittleEndian(locator[4..], 0);
            BinaryPrimitives.WriteUInt64LittleEndian(locator[8..], (ulong)eocd64Position);
            BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1);
            output.Write(locator);
        }

        Span<byte> end = stackalloc byte[22];
        BinaryPrimitives.WriteUInt32LittleEndian(end[0..], 0x06054b50);
        BinaryPrimitives.WriteUInt16LittleEndian(end[4..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end[6..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(end[8..], (ushort)Math.Min(count, 0xFFFF));
        BinaryPrimitives.WriteUInt16LittleEndian(end[10..], (ushort)Math.Min(count, 0xFFFF));
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], centralSize >= 0xFFFFFFFFL ? 0xFFFFFFFFu : (uint)centralSize);
        BinaryPrimitives.WriteUInt32LittleEndian(end[16..], centralStart >= 0xFFFFFFFFL ? 0xFFFFFFFFu : (uint)centralStart);
        BinaryPrimitives.WriteUInt16LittleEndian(end[20..], 0);
        output.Write(end);
    }
}
