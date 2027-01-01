using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SharpCompress.Archives;

namespace KZip;

public sealed class ArchiveItem
{
    public IArchiveEntry? Entry { get; init; }
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Parent { get; init; }
    public required bool IsDirectory { get; init; }

    public long Size => IsDirectory ? 0 : Entry?.Size ?? 0;
    public long CompressedSize => IsDirectory ? 0 : Entry?.CompressedSize ?? 0;
    public DateTime? Modified => IsDirectory ? null : Entry?.LastModifiedTime;
    public long Crc => IsDirectory ? 0 : Entry?.Crc ?? 0;
    public string Method => IsDirectory ? "文件夹" : Entry?.CompressionType.ToString() ?? "";
    public bool IsEncrypted => !IsDirectory && (Entry?.IsEncrypted ?? false);

    public string DisplaySize => IsDirectory ? "" : FormatSize(Size);

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{value:0.##} {units[unit]}";
    }
}

public sealed class ExtractProgress
{
    public int Failed { get; init; }
    public int Skipped { get; init; }
    public long DoneBytes { get; init; }
    public long TotalBytes { get; init; }
    public long CurrentBytes { get; init; }
    public long CurrentTotalBytes { get; init; }
    public int FilesDone { get; init; }
    public int FilesTotal { get; init; }
    public string Current { get; init; } = "";
}

public sealed class PauseToken
{
    private readonly ManualResetEventSlim _resume = new(true);

    public bool IsPaused => !_resume.IsSet;

    public void Pause() => _resume.Reset();

    public void Resume() => _resume.Set();

    public void Wait(CancellationToken token)
    {
        while (!_resume.IsSet)
        {
            token.ThrowIfCancellationRequested();
            _resume.Wait(100, token);
        }
    }
}

public sealed class ExtractResult
{
    public int Extracted { get; init; }
    public int Skipped { get; init; }
    public List<string> Errors { get; } = [];
}

/// <summary>持有打开的压缩包及其目录索引。调用方应在所有条目读取完毕后释放会话。</summary>
public sealed class ArchiveSession : IDisposable
{
    private const int ReportIntervalMs = 120;

    private readonly Dictionary<string, List<ArchiveItem>> _filesByParent = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArchiveItem> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _foldersByParent = new(StringComparer.OrdinalIgnoreCase);

    public string Path { get; }
    public string? Password { get; }
    public IArchive Archive { get; }
    public List<ArchiveItem> Items { get; } = [];
    public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string Name => System.IO.Path.GetFileName(Path);
    public string ArchiveTypeName => Archive.Type.ToString();

    internal IEnumerable<SharpCompress.Archives.IArchiveEntry> RawEntriesForTest() => Archive.Entries;
    public bool IsSolid => Archive.IsSolid;

    private static void PathDiag(string m)
    {
        try
        {
            if (Environment.GetEnvironmentVariable("KZIP_DIAG") is not { Length: > 0 }) return;
            File.AppendAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kzip-parallel.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {m}{Environment.NewLine}");
        }
        catch { }
    }

    private readonly string _path;

    internal static bool ParallelExtractEnabled { get; set; } = true;

    internal static int ParallelExtractThreads { get; set; }

    private ArchiveSession(string path, string? password, IArchive archive)
    {
        _path = path;
        Path = path;
        Password = password;
        Archive = archive;
    }

    public static ArchiveSession Open(string path, string? password = null)
    {
        var options = new SharpCompress.Readers.ReaderOptions
        {
            Password = password,
            LookForHeader = true,
            LeaveStreamOpen = false,
        };

        var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            1 << 16);

        SharpCompress.Archives.IArchive archive;
        try
        {
            archive = SharpCompress.Archives.ArchiveFactory.OpenArchive(stream, options);
        }
        catch
        {
            stream.Dispose();
            throw;
        }

        var session = new ArchiveSession(path, password, archive);
        try
        {
            session.BuildIndex();
        }
        catch
        {
            session.Dispose();
            throw;
        }

        return session;
    }

    public static bool TestQuick(string path, string? password = null, CancellationToken token = default)
    {
        using var session = Open(path, password);
        var buffer = new byte[1 << 20];

        foreach (var item in session.Items)
        {
            token.ThrowIfCancellationRequested();

            if (item.IsDirectory || item.Entry is null)
            {
                continue;
            }

            session.CopyChecked(item,Stream.Null,buffer,null,null,token);
        }

        return true;
    }

    private void BuildIndex()
    {
        Folders.Add("");

        foreach (var entry in Archive.Entries)
        {
            var key = NormalizeKey(entry.Key);
            if (key.Length == 0)
            {
                continue;
            }

            var isDir = entry.IsDirectory;
            var parent = ParentOf(key);
            AddParentFolders(parent);

            var item = new ArchiveItem
            {
                Entry = entry,
                Key = key,
                Name = isDir ? key[(key.LastIndexOf('/') + 1)..] : System.IO.Path.GetFileName(key),
                Parent = parent,
                IsDirectory = isDir,
            };

            Items.Add(item);

            if (isDir)
            {
                Folders.Add(key);
                _directories.TryAdd(key,item);
            }
            else
            {
                if (!_filesByParent.TryGetValue(parent, out var list))
                {
                    list = [];
                    _filesByParent[parent] = list;
                }

                list.Add(item);
            }
        }

        foreach (var folder in Folders)
        {
            var parent = ParentOf(folder);
            if (!_foldersByParent.TryGetValue(parent, out var list))
            {
                list = [];
                _foldersByParent[parent] = list;
            }

            if (folder.Length > 0)
            {
                list.Add(folder);
            }
        }

        foreach (var list in _filesByParent.Values)
        {
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var list in _foldersByParent.Values)
        {
            list.Sort(StringComparer.OrdinalIgnoreCase);
        }
    }

    public IReadOnlyList<ArchiveItem> FilesIn(string folder) =>
        _filesByParent.TryGetValue(folder, out var list) ? list : [];

    public IReadOnlyList<string> FoldersIn(string folder) =>
        _foldersByParent.TryGetValue(folder, out var list) ? list : [];

    internal ArchiveItem DirectoryItem(string key)
    {
        if(_directories.TryGetValue(key,out var item)) return item;

        return new ArchiveItem { Key=key,Name=key[(key.LastIndexOf('/')+1)..],
            IsDirectory=true,Parent=ParentOf(key) };
    }

    private Dictionary<string,(int Files,long Bytes)>? _totals;

    internal (int Files,long Bytes) Summarize(IEnumerable<ArchiveItem> items)
    {
        int files=0;
        long bytes=0;
        foreach(var item in items)
        {
            if(!item.IsDirectory)
            {
                files++;
                bytes+=item.Size;
                continue;
            }
            _totals??=FolderTotals();
            if(_totals.TryGetValue(item.Key,out var data))
            {
                files+=data.Files;
                bytes+=data.Bytes;
            }
        }
        return (files,bytes);
    }

    private Dictionary<string,(int Files,long Bytes)> FolderTotals()
    {
        var totals=new Dictionary<string,(int Files,long Bytes)>(StringComparer.OrdinalIgnoreCase);
        var pending=new List<string> { "" };
        for(int i=0;i<pending.Count;i++) pending.AddRange(FoldersIn(pending[i]));
        for(int i=pending.Count-1;i>=0;i--)
        {
            string key=pending[i];
            var entries=FilesIn(key);
            int count=entries.Count;
            long bytes=0;
            foreach(var file in entries) bytes+=file.Size;
            foreach(var sub in FoldersIn(key))
            {
                var child=totals[sub];
                count+=child.Files;
                bytes+=child.Bytes;
            }
            totals[key]=(count,bytes);
        }
        return totals;
    }

    public IEnumerable<ArchiveItem> AllFilesUnder(string folder) => ContentsUnder(folder,false);

    internal IEnumerable<ArchiveItem> ContentsUnder(string folder,bool includeEmpty=true)
    {
        var pending=new Stack<string>();
        pending.Push(folder);
        while(pending.TryPop(out var current))
        {
            var files=FilesIn(current);
            var subfolders=FoldersIn(current);
            if(includeEmpty && current.Length!=0 && files.Count==0 && subfolders.Count==0 && Folders.Contains(current))
                yield return DirectoryItem(current);
            foreach(var file in files) yield return file;
            for(int i=subfolders.Count-1;i>=0;i--) pending.Push(subfolders[i]);
        }
    }

    /// <summary>将归档内的路径转换为索引键。写入磁盘前仍需独立验证目标路径。</summary>
    public static string NormalizeKey(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return "";
        }

        var value = key.Replace('\\', '/').TrimStart('/');
        while (value.StartsWith("./", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        return value.TrimEnd('/');
    }

    public static string ParentOf(string key)
    {
        var index = key.LastIndexOf('/');
        return index <= 0 ? "" : key[..index];
    }

    private void AddParentFolders(string parent)
    {
        var current = parent;
        while (current.Length > 0 && Folders.Add(current))
        {
            current = ParentOf(current);
        }
    }

    public ExtractResult Extract(
        IEnumerable<ArchiveItem> selection,
        string destination,
        bool overwrite,
        IProgress<ExtractProgress>? progress,
        CancellationToken token)
        => Extract(selection, destination, overwrite, progress, null, token);

    public ExtractResult Extract(
        IEnumerable<ArchiveItem> selection,
        string destination,
        bool overwrite,
        IProgress<ExtractProgress>? progress,
        PauseToken? pause,
        CancellationToken token)
    {
        if (Password is null)
        {
            var encryptedCount = Items.Count(i => !i.IsDirectory && i.IsEncrypted);

            if (encryptedCount > 0)
            {
                throw new InvalidOperationException(
                    $"这个压缩包有 {encryptedCount} 个文件是加密的，必须提供密码才能解压。");
            }
        }

        token.ThrowIfCancellationRequested();
        var files=new List<ArchiveItem>();
        var directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected=new HashSet<ArchiveItem>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int nameCollisions=0;
        void SelectFile(ArchiveItem item)
        {
            if (!selected.Add(item)) return;
            if (seen.Add(item.Key)) files.Add(item);
            else nameCollisions++;
        }

        var pending=new Stack<string>();
        foreach (var item in selection)
        {
            token.ThrowIfCancellationRequested();
            if (!item.IsDirectory) { SelectFile(item); continue; }
            pending.Push(item.Key);
            while (pending.TryPop(out var key))
            {
                token.ThrowIfCancellationRequested();
                if (!directories.Add(key)) continue;
                foreach (var child in FilesIn(key)) SelectFile(child);
                foreach (var folder in FoldersIn(key)) pending.Push(folder);
            }
        }

        Directory.CreateDirectory(destination);
        foreach (var key in directories)
        {
            token.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(key))
            {
                Directory.CreateDirectory(SafeCombine(destination, key));
            }
        }

        var total=files.Sum(f=>Math.Max(0,f.Size));
        var errors=new List<string>();
        long done=0;
        int extracted=0,skipped=nameCollisions,finished=0;
        var timer=Stopwatch.StartNew();
        long lastReport=-ReportIntervalMs;

        void Advance(ArchiveItem item,long bytes,long current)
        {
            Interlocked.Add(ref done,bytes);
            if (progress==null || timer.ElapsedMilliseconds-Volatile.Read(ref lastReport)<ReportIntervalMs) return;
            lock (timer)
            {
                if (timer.ElapsedMilliseconds-lastReport<ReportIntervalMs) return;
                Volatile.Write(ref lastReport,timer.ElapsedMilliseconds);
                progress.Report(new ExtractProgress
                {
                    DoneBytes=Interlocked.Read(ref done),TotalBytes=total,
                    CurrentBytes=current,CurrentTotalBytes=Math.Max(0,item.Size),
                    FilesDone=Volatile.Read(ref finished),FilesTotal=files.Count,Current=item.Key
                });
            }
        }

        var readers=new List<(ArchiveSession Session,Dictionary<string,ArchiveItem> Map)>();
        try
        {
            if (ParallelExtractEnabled && files.Count>=4 && nameCollisions==0)
            {
                int count=Math.Min(files.Count,ParallelExtractThreads>0
                    ? ParallelExtractThreads : Math.Clamp(Environment.ProcessorCount/2,2,4));
                for (int i=1;i<count;i++)
                {
                    token.ThrowIfCancellationRequested();
                    ArchiveSession? worker=null;
                    try
                    {
                        worker=Open(_path,Password);
                        var map=worker.Items.Where(e=>!e.IsDirectory)
                            .ToDictionary(e=>e.Key,StringComparer.OrdinalIgnoreCase);
                        if (files.Any(f=>!map.TryGetValue(f.Key,out var other) || other.Size!=f.Size)) break;
                        readers.Add((worker,map));
                        worker=null;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                    {
                        PathDiag("reader unavailable: "+ex.GetType().Name);
                        break;
                    }
                    finally { worker?.Dispose(); }
                }
            }

            var concurrency=readers.Count+1;
            PathDiag($"EXTRACT files={files.Count} workers={concurrency}");
            int next=-1;
            void Run(int index)
            {
                var reader=index==0?this:readers[index-1].Session;

                var buffer=new byte[256*1024];
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    pause?.Wait(token);
                    int i=Interlocked.Increment(ref next);
                    if (i>=files.Count) break;
                    var item=index==0?files[i]:readers[index-1].Map[files[i].Key];
                    long current=0;
                    try
                    {
                        var target=SafeCombine(destination,item.Key);
                        bool written=reader.WriteEntry(item,target,overwrite,buffer,bytes=>
                        {
                            current+=bytes;
                            Advance(item,bytes,current);
                        },pause,token);
                        if (written) Interlocked.Increment(ref extracted);
                        else
                        {
                            Interlocked.Increment(ref skipped);
                            Advance(item,Math.Max(0,item.Size-current),current);
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        lock (errors) errors.Add($"{item.Key}  ·  {ex.Message}");
                    }
                    Interlocked.Increment(ref finished);
                }
            }

            if (concurrency==1) Run(0);
            else
            {
                Parallel.For(0,concurrency,new ParallelOptions
                {
                    CancellationToken=token, MaxDegreeOfParallelism=concurrency, TaskScheduler=TaskScheduler.Default
                },Run);
            }
        }
        finally
        {
            foreach (var reader in readers) reader.Session.Dispose();
        }

        token.ThrowIfCancellationRequested();
        var result=new ExtractResult{Extracted=extracted,Skipped=skipped};
        result.Errors.AddRange(errors);
        progress?.Report(new ExtractProgress
        {
            DoneBytes=done,TotalBytes=total,FilesDone=finished,FilesTotal=files.Count,
            Current="",Failed=errors.Count,Skipped=skipped
        });
        return result;
    }

    private bool WriteEntry(ArchiveItem item,string target,bool overwrite,byte[] buffer,
        Action<int>? report,PauseToken? pause,CancellationToken token)
    {
        if (!overwrite && File.Exists(target)) return false;
        if (string.Equals(System.IO.Path.GetFullPath(_path),target,StringComparison.OrdinalIgnoreCase))
            throw new IOException("解压目标与正在读取的压缩包同名，请换一个文件夹。");

        bool ready=false;
        try
        {
            AtomicOutput.Write(target,tmp=>
            {
                using (var output=new FileStream(tmp,FileMode.Truncate,FileAccess.Write,FileShare.None,4096,FileOptions.SequentialScan))
                    CopyChecked(item,output,buffer,report,pause,token);
                if (item.Modified is { } modified)
                {
                    try { File.SetLastWriteTime(tmp,modified); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
                }
                ready=true;
            },token,overwrite,allowEmpty:true);
            return true;
        }
        catch (IOException) when (!overwrite && ready && File.Exists(target))
        {
            return false;
        }
    }

    private void CopyChecked(ArchiveItem item,Stream output,byte[] buffer,
        Action<int>? report,PauseToken? pause,CancellationToken token)
    {
        var entry=item.Entry ?? throw new InvalidDataException("无法读取该文件。");
        bool zip=Archive.Type==SharpCompress.Common.ArchiveType.Zip && !item.IsEncrypted;
        long length=0;
        uint crc=0;
        using var stream=entry.OpenEntryStream();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            pause?.Wait(token);
            int read=stream.Read(buffer,0,buffer.Length);
            if (read==0) break;
            if (zip)
            {
                var part=Crc32Table.Compute(buffer.AsSpan(0,read));
                crc=length==0 ? part : Crc32Table.Combine(crc,part,read);
            }
            output.Write(buffer,0,read);
            length+=read;
            report?.Invoke(read);
        }
        if (zip && (length!=item.Size || crc!=unchecked((uint)item.Crc)))
            throw new InvalidDataException("ZIP 文件内容校验失败，数据可能不完整或已损坏。");
    }

    public string ExtractSingleToTemp(ArchiveItem item, string? password = null)
    {
        var root = System.IO.Path.Combine(Paths.ExtractTempDir, "open", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        TempCopyCleaner.Track(root);
        var target = SafeCombine(root, item.Key);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);

        WriteEntry(item,target,true,new byte[256*1024],null,null,CancellationToken.None);
        return target;
    }

    public (int Tested, List<string> Errors) TestArchive(CancellationToken token)
    {
        var errors = new List<string>();
        var tested = 0;
        var buffer = new byte[1 << 20];

        foreach (var item in Items)
        {
            if (item.IsDirectory)
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            try
            {
                CopyChecked(item,Stream.Null,buffer,null,null,token);
                tested++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"{item.Key}: {ex.Message}");
            }
        }

        return (tested, errors);
    }

    /// <summary>验证规范化后的路径位于目标目录内。此检查不解析文件系统重解析点。</summary>
    public static string SafeCombine(string root, string key)
    {
        var relative = key.Replace('/', System.IO.Path.DirectorySeparatorChar);
        var fullRoot = System.IO.Path.GetFullPath(root);
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(fullRoot, relative));
        var prefix = fullRoot.EndsWith(System.IO.Path.DirectorySeparatorChar)
            ? fullRoot
            : fullRoot + System.IO.Path.DirectorySeparatorChar;

        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(full, fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"非法路径（疑似路径穿越）：{key}");
        }

        return full;
    }

    public void Dispose() => Archive.Dispose();
}
