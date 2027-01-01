using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Archives.Tar;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Writers;
using SharpCompress.Writers.Tar;
using SharpCompress.Writers.Zip;

namespace KZip;

public enum OutFormat
{
    Zip,
    Tar,
    GZip,
    SevenZip,

    Rar,

    ZipX,

    Zpaq,

    Brotli,
}

internal enum ExternalPhase { Extracting, Checking, Unwrapping, Publishing }

public sealed class CreateProgress
{
    internal ExternalPhase Phase { get; init; }
    public int Done { get; init; }
    public int Total { get; init; }
    public string Current { get; init; } = "";

    public long DoneBytes { get; init; }

    public long TotalBytes { get; init; }

    public long CurrentBytes { get; init; }

    public long CurrentTotalBytes { get; init; }
}

public static class ArchiveService
{
    private sealed record SourceEntry(string Key, string FullPath, bool IsDirectory, long Size, DateTime Modified);

    internal static bool UsesNumberedVolumes(OutFormat format,long volumeSizeBytes) =>
        volumeSizeBytes>0 && format is OutFormat.SevenZip or OutFormat.Zip or OutFormat.ZipX;

    /// <summary>批量任务开始前检查输入输出冲突。启用源文件清理时，输出必须位于源目录之外。</summary>
    public static void ValidateTargets(IEnumerable<string> outputs,IEnumerable<string> sources,bool deleteSources)
    {
        var inputs=sources.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders=deleteSources ? inputs.Where(Directory.Exists)
            .Select(d=>Path.EndsInDirectorySeparator(d)?d:d+Path.DirectorySeparatorChar).ToArray() : [];
        var planned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var output in outputs.Select(Path.GetFullPath))
        {
            if (!planned.Add(output)) throw new IOException($"多个任务的输出文件重名：{output}");
            if (inputs.Contains(output)) throw new IOException("输出压缩包不能与源文件同名，请更换保存名称或位置。");
            if (folders.Any(root=>output.StartsWith(root,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("压缩包将保存在待删除的源目录内，请更换目标目录或关闭“压缩后删除原始文件”。");
        }
    }

    /// <summary>根据目标格式和选项选择写入器。加密 ZIP、7Z 和部分扩展格式依赖外部引擎。</summary>
    public static void Create(
        string outputPath,
        OutFormat format,
        IReadOnlyList<string> sources,
        int level,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        string? password = null,
        bool encryptNames = false,
        bool zipAes = true,
        long volumeSizeBytes = 0,
        bool sfx = false,
        PauseToken? pause = null,
        Action<IReadOnlyList<string>>? onSkipped = null,
        bool useVolumeShadow = false,
        bool verifyBeforeCommit = false,
        bool replaceExisting = true)
    {
        token.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(outputPath);
        ValidateTargets([target],sources,false);
        if (!replaceExisting)
        {
            if (volumeSizeBytes>0) throw new NotSupportedException("快捷压缩不支持多卷输出。");
            if (System.IO.Path.Exists(target)) throw new IOException($"文件已存在，未覆盖：{target}");

            AtomicOutput.Write(target,tmp=>
            {
                File.Delete(tmp);
                Create(tmp,format,sources,level,progress,token,password,encryptNames,zipAes,volumeSizeBytes,
                    sfx,pause,onSkipped,useVolumeShadow,verifyBeforeCommit);
            },token,overwrite:false);
            return;
        }

        if (volumeSizeBytes>0 && format is OutFormat.Tar or OutFormat.GZip)
            throw new NotSupportedException("TAR 和 GZip 不支持分卷，请选择 ZIP 或 7Z。");

        if (format == OutFormat.SevenZip)
        {
            SevenZipCli.Create7z(outputPath, sources, level, password, encryptNames, volumeSizeBytes, sfx, progress, token,verifyBeforeCommit);
            return;
        }

        if (format == OutFormat.Rar)
        {
            if (sfx)
            {
                throw new NotSupportedException("自解压 EXE 只支持 7Z 格式。");
            }

            RarCli.Create(outputPath, sources, level, password, encryptNames, volumeSizeBytes, progress, token);
            return;
        }

        if (format == OutFormat.Zpaq)
        {
            if (sfx)
            {
                throw new NotSupportedException("自解压 EXE 只支持 7Z 格式。");
            }

            if (volumeSizeBytes > 0)
            {
                throw new NotSupportedException("ZPAQ 不支持分卷。");
            }

            ZpaqCli.Create(target, sources, level, password, progress, token,verifyBeforeCommit);
            return;
        }

        if (format == OutFormat.Brotli)
        {
            if (sfx)
            {
                throw new NotSupportedException("自解压 EXE 只支持 7Z 格式。");
            }

            if (volumeSizeBytes > 0)
            {
                throw new NotSupportedException("Brotli 不支持分卷。");
            }

            if (!string.IsNullOrEmpty(password))
            {
                throw new NotSupportedException("Brotli 不支持密码。");
            }

            var only = sources.Count == 1
                ? sources[0]
                : throw new InvalidOperationException("Brotli 只能压缩单个文件；多个文件请使用 ZIP 或 7Z。");
            if (Directory.Exists(only))
            {
                throw new InvalidOperationException("Brotli 只能压缩单个文件，不能压缩文件夹。");
            }

            AtomicOutput.Write(target,tmp=>BrotliCli.Compress(tmp, only, level, progress, token,verifyBeforeCommit),token);
            return;
        }

        if (sfx)
        {
            throw new NotSupportedException("自解压 EXE 只支持 7Z 格式。");
        }

        var isZipFamily = format is OutFormat.Zip or OutFormat.ZipX;
        if (isZipFamily && (!string.IsNullOrEmpty(password) || volumeSizeBytes > 0))
        {
            SevenZipCli.CreateZip(outputPath, sources, level, password, zipAes, volumeSizeBytes, progress, token,verifyBeforeCommit);
            return;
        }

        if (!string.IsNullOrEmpty(password))
        {
            throw new NotSupportedException("TAR/GZip 不支持密码；ZIP 与 7Z 支持。");
        }

        var entries = CollectSources(sources, target, token);
        if (entries.Count==0) throw new IOException("没有可以压缩的文件或文件夹。");
        if (format == OutFormat.GZip && entries.Count(e => !e.IsDirectory) != 1)
        {
            throw new InvalidOperationException("GZip 只能压缩单个文件；多个文件请使用 ZIP 或 TAR。");
        }

        token.ThrowIfCancellationRequested();

        AtomicOutput.Write(target,staged =>
        {
            switch (format)
            {
                case OutFormat.Zip:
                case OutFormat.ZipX:

                    CreateZip(staged, entries, level, progress, token, pause, onSkipped, useVolumeShadow);
                    break;
                case OutFormat.Tar:
                    CreateTar(staged, entries, progress, token);
                    break;
                case OutFormat.GZip:
                    CreateGZip(staged, entries, level, progress, token);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(format));
            }
            token.ThrowIfCancellationRequested();
            if (verifyBeforeCommit && !ArchiveSession.TestQuick(staged,null,token))
                throw new InvalidDataException("新压缩包未通过校验，未替换目标文件。");
        },token);
    }

    private static void CreateZip(
        string outputPath,
        IReadOnlyList<SourceEntry> entries,
        int level,
        IProgress<CreateProgress>? progress,
        CancellationToken token,
        PauseToken? pause,
        Action<IReadOnlyList<string>>? onSkipped,
        bool useVolumeShadow)
    {
        var fastEntries = entries
            .Select(e => new FastZipWriter.Entry(e.Key, e.FullPath, e.IsDirectory, e.Size, e.Modified))
            .ToList();

        FastZipWriter.Create(outputPath, fastEntries, level, progress, token, pause, onSkipped, useVolumeShadow);
    }

    private sealed class ProgressStream : Stream
    {
        private const int ReportIntervalMs = 120;

        private readonly Stream _inner;
        private readonly CancellationToken _token;
        private readonly Action<long, long> _onRead;
        private readonly long _total;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _read;
        private long _lastReport = -ReportIntervalMs;

        public ProgressStream(Stream inner, Action<long, long> onRead, long total, CancellationToken token)
        {
            _token = token;
            _inner = inner;
            _onRead = onRead;
            _total = total > 0 ? total : inner.Length;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _token.ThrowIfCancellationRequested();
            var read = _inner.Read(buffer, offset, count);
            if (read > 0)
            {
                _read += read;
                Report();
            }

            return read;
        }

        private void Report()
        {
            var now = _clock.ElapsedMilliseconds;
            var forced = _read >= _total;
            if (!forced && now - _lastReport < ReportIntervalMs)
            {
                return;
            }

            _lastReport = now;
            _onRead(_read, _total);
        }

        public override void Flush() => _inner.Flush();

        public override long Seek(long offset, SeekOrigin origin)
            => _inner.Seek(offset, origin);

        public override void SetLength(long value) => _inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
            => _inner.Write(buffer, offset, count);

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => _inner.CanWrite;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static void CreateTar(
        string outputPath,
        IReadOnlyList<SourceEntry> entries,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        using var archive = TarArchive.CreateArchive();
        var streams = new List<Stream>();
        var totalBytes = entries.Where(e => !e.IsDirectory).Sum(e => Math.Max(0, e.Size));
        var doneBytes = 0L;
        var done = 0;
        try
        {
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();

                ProgressStream? current = null;
                if (!entry.IsDirectory)
                {
                    var capturedDone = doneBytes;
                    current = new ProgressStream(
                        File.OpenRead(entry.FullPath),
                        (read, total) => progress?.Report(new CreateProgress
                        {
                            Done = done,
                            Total = entries.Count,
                            Current = entry.Key,
                            DoneBytes = capturedDone + read,
                            TotalBytes = totalBytes,
                            CurrentBytes = read,
                            CurrentTotalBytes = total,
                        }),
                        Math.Max(0, entry.Size),token);
                    streams.Add(current);
                }

                progress?.Report(new CreateProgress
                {
                    Done = done,
                    Total = entries.Count,
                    Current = entry.Key,
                    DoneBytes = doneBytes,
                    TotalBytes = totalBytes,
                    CurrentBytes = 0,
                    CurrentTotalBytes = entry.IsDirectory ? 0 : Math.Max(0, entry.Size),
                });

                if (entry.IsDirectory)
                {
                    archive.AddDirectoryEntry(entry.Key.TrimEnd('/') + "/", entry.Modified);
                }
                else
                {
                    archive.AddEntry(entry.Key, current!, false, entry.Size, entry.Modified);
                }

                doneBytes += entry.IsDirectory ? 0 : Math.Max(0, entry.Size);
                done++;
            }

            using var output = File.Create(outputPath);
            archive.SaveTo(output, new TarWriterOptions(CompressionType.None));
            output.Flush();
        }
        finally
        {
            foreach (var stream in streams)
            {
                stream.Dispose();
            }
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
    }

    private static void CreateGZip(
        string outputPath,
        IReadOnlyList<SourceEntry> entries,
        int level,
        IProgress<CreateProgress>? progress,
        CancellationToken token)
    {
        var file = entries.First(e => !e.IsDirectory);
        var total = Math.Max(0, file.Size);
        var read = 0L;

        ProgressStream ReportStream(Stream inner) => new(
            inner,
            (done, totalBytes) => progress?.Report(new CreateProgress
            {
                Done = 0,
                Total = 1,
                Current = file.Key,
                DoneBytes = done,
                TotalBytes = totalBytes,
                CurrentBytes = done,
                CurrentTotalBytes = totalBytes,
            }),
            total,token);

        using var input = ReportStream(File.OpenRead(file.FullPath));
        using var writer = WriterFactory.OpenWriter(
            outputPath,
            ArchiveType.GZip,
            new WriterOptions(CompressionType.GZip) { CompressionLevel = Math.Clamp(level, 0, 9) });
        token.ThrowIfCancellationRequested();
        progress?.Report(new CreateProgress
        {
            Done = 0,
            Total = 1,
            Current = file.Key,
            DoneBytes = 0,
            TotalBytes = total,
            CurrentBytes = 0,
            CurrentTotalBytes = total,
        });
        writer.Write(file.Key, input, file.Modified);
        read = total;
        progress?.Report(new CreateProgress
        {
            Done = total > 0 ? 1 : 0,
            Total = 1,
            Current = "",
            DoneBytes = read,
            TotalBytes = total,
            CurrentBytes = read,
            CurrentTotalBytes = total,
        });
    }

    private static List<SourceEntry> CollectSources(IReadOnlyList<string> sources, string outputPath, CancellationToken token)
    {
        var entries = new List<SourceEntry>();
        var outputFull = Path.GetFullPath(outputPath);

        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string UniqueName(string original,bool folder)
        {
            var name=original;
            var stem=folder ? original : Path.GetFileNameWithoutExtension(original);
            var ext=folder ? "" : Path.GetExtension(original);
            for (int n=1;!names.Add(name);n++) name=$"{stem} ({n}){ext}";
            return name;
        }

        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(source))
            {
                var info = new FileInfo(source);
                if (string.Equals(info.FullName, outputFull, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                entries.Add(new SourceEntry(UniqueName(info.Name,false), info.FullName, false, info.Length, info.LastWriteTime));
                continue;
            }

            if (!Directory.Exists(source))
            {
                throw new FileNotFoundException($"找不到要压缩的源文件或目录：{source}",source);
            }

            var dirInfo = new DirectoryInfo(source);
            var rootName = UniqueName(dirInfo.Name,true);
            CollectDirectory(dirInfo, rootName, entries, outputFull, token);
        }

        return entries;
    }

    private static void CollectDirectory(DirectoryInfo root,string rootKey,List<SourceEntry> entries,
        string outputFull,CancellationToken token)
    {
        var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending=new Stack<(DirectoryInfo Dir,string Key,bool Leaving)>();
        pending.Push((root,rootKey,false));
        while(pending.TryPop(out var frame))
        {
            token.ThrowIfCancellationRequested();
            var (dir,key,leaving)=frame;
            if(leaving) { active.Remove(dir.FullName); continue; }
            if((dir.Attributes & FileAttributes.ReparsePoint)!=0 && dir.LinkTarget!=null)
            {
                dir=dir.ResolveLinkTarget(true) as DirectoryInfo ??
                    throw new IOException($"无法读取链接目录：{key}");
            }
            if(!active.Add(dir.FullName)) throw new IOException($"检测到循环目录链接，已停止压缩。\n{key}");
            entries.Add(new SourceEntry(key+"/",dir.FullName,true,0,dir.LastWriteTime));
            pending.Push((dir,key,true));
            foreach(var child in dir.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if(child is DirectoryInfo folder)
                    pending.Push((folder,key+"/"+folder.Name,false));
                else if(child is FileInfo file && !string.Equals(file.FullName,outputFull,StringComparison.OrdinalIgnoreCase))
                    entries.Add(new SourceEntry(key+"/"+file.Name,file.FullName,false,file.Length,file.LastWriteTime));
            }
        }
    }
}
