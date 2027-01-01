namespace KZip;

internal sealed class SourceSnapshot
{
    private readonly record struct Stamp(bool Directory,long Size,long Modified);
    private readonly Dictionary<string,Stamp> _entries=new(StringComparer.OrdinalIgnoreCase);
    private readonly string[] _roots;

    private SourceSnapshot(string[] roots,CancellationToken token)
    {
        _roots=roots;
        var pending=new Stack<FileSystemInfo>();
        foreach (var root in roots)
            pending.Push(Directory.Exists(root)?new DirectoryInfo(root):new FileInfo(root));
        while(pending.TryPop(out var entry))
        {
            token.ThrowIfCancellationRequested();
            if(!entry.Exists) throw new IOException($"来源已变动或不可读，已保留原始文件。\n{entry.FullName}");
            if((entry.Attributes&FileAttributes.ReparsePoint)!=0 && entry.LinkTarget!=null)
                throw new IOException($"来源包含链接，无法确认回收范围，请取消压后回收。\n{entry.FullName}");
            var stamp=new Stamp(entry is DirectoryInfo,entry is FileInfo file ? file.Length : 0,entry.LastWriteTimeUtc.Ticks);
            if(!_entries.TryAdd(Path.TrimEndingDirectorySeparator(entry.FullName),stamp))
                throw new IOException($"所选来源存在重复或包含关系，已停止自动回收。\n{entry.FullName}");
            if(entry is DirectoryInfo folder)
                foreach(var child in folder.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    pending.Push(child);
                }
        }
    }

    internal static SourceSnapshot Capture(IReadOnlyList<string> sources,CancellationToken token)
    {
        var roots=sources.Select(s=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(s))).ToArray();
        if(roots.Length==0 || roots.Any(s=>Path.GetDirectoryName(s)==null))
            throw new IOException("无法对磁盘根目录使用压后回收。");
        return new SourceSnapshot(roots,token);
    }

    private readonly Dictionary<string,Stamp> _outputs=new(StringComparer.OrdinalIgnoreCase);

    private static Stamp OutputStamp(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists || file.Length==0 || (file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException($"找不到完整的输出文件，已保留原始文件。\n{path}");
        return new Stamp(false,file.Length,file.LastWriteTimeUtc.Ticks);
    }

    internal void RecordOutput(string first,bool numbered)
    {
        IReadOnlyList<string> parts=numbered ? SplitMergeService.FindVolumes(first) : [first];
        foreach(var path in parts)
            if(!_outputs.TryAdd(path,OutputStamp(path)))
                throw new IOException($"多个任务写入了同一文件，已保留原始文件。\n{path}");
    }

    internal void Confirm(CancellationToken token)
    {
        var current=new SourceSnapshot(_roots,token);
        if(current._entries.Count!=_entries.Count ||
            _entries.Any(pair=>!current._entries.TryGetValue(pair.Key,out var value) || pair.Value!=value))
            throw new IOException("压缩期间有文件被新增、删除或修改。为避免丢失更改，已保留原始文件。");
        foreach (var (path,stamp) in _outputs)
        {
            token.ThrowIfCancellationRequested();
            if (OutputStamp(path)!=stamp)
                throw new IOException($"压缩完成后输出文件已变更，已保留原始文件。\n{path}");
        }
    }
}
