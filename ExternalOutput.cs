namespace KZip;

internal static class ExternalOutput
{
    internal static ExtractResult Run(string archivePath,string destination,IProgress<CreateProgress>? progress,
        CancellationToken token,bool overwrite,Action<string> unpack)
    {
        token.ThrowIfCancellationRequested();
        var archive=Path.GetFullPath(archivePath);
        var root=Path.GetFullPath(destination);
        var temp=Path.Combine(root,".kzip-extract-"+Guid.NewGuid().ToString("N"));
        var stage=Path.Combine(temp,"files");
        Directory.CreateDirectory(root);
        if (Path.Exists(temp)) throw new IOException("未能建立独立的解压临时目录。");
        Directory.CreateDirectory(temp);
        try
        {
            Directory.CreateDirectory(stage);
            unpack(stage);
            token.ThrowIfCancellationRequested();
            return Publish(archive,root,stage,progress,token,overwrite);
        }
        finally
        {
            try { Cleanup(temp); }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"未能清理解压临时目录 {temp}，{ex.Message}");
            }
        }
    }

    private static ExtractResult Publish(string archive,string root,string stage,IProgress<CreateProgress>? progress,
        CancellationToken token,bool overwrite)
    {
        int skipped=0;
        var files=new List<(string Source,string Target,string Key)>();
        var folders=new List<(string Target,DateTime Modified)>();
        var pending=new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(stage));
        var volumePrefix=archive.EndsWith(".001",StringComparison.OrdinalIgnoreCase) ? archive[..^3] : null;
        while(pending.TryPop(out var folder))
        {
            token.ThrowIfCancellationRequested();
            foreach(var entry in folder.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                string key=Path.GetRelativePath(stage,entry.FullName);
                string target=ArchiveSession.SafeCombine(root,key);
                if((entry.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw new IOException($"无法发布链接条目，已保留原始文件。\n{key}");
                if(string.Equals(target,archive,StringComparison.OrdinalIgnoreCase) ||
                   (volumePrefix!=null && target.StartsWith(volumePrefix,StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(target.AsSpan(volumePrefix.Length),out _)))
                    throw new IOException($"解压目标与源压缩包或分卷同名，请更换目录。\n{key}");
                if(Path.Exists(target))
                {
                    var attrs=File.GetAttributes(target);
                    if(!overwrite && entry is FileInfo && !attrs.HasFlag(FileAttributes.Directory))
                    {
                        skipped++;
                        continue;
                    }
                    if((attrs & FileAttributes.ReparsePoint)!=0 ||
                        (entry is DirectoryInfo)!=attrs.HasFlag(FileAttributes.Directory) ||
                        (entry is FileInfo && attrs.HasFlag(FileAttributes.ReadOnly)))
                        throw new IOException($"目标已存在且无法替换，请更换解压目录。\n{key}");
                }
                if(entry is DirectoryInfo sub)
                {
                    pending.Push(sub);
                    if(!Directory.Exists(target)) folders.Add((target,sub.LastWriteTimeUtc));
                }
                else files.Add((entry.FullName,target,key));
            }
        }

        int count=0;
        try
        {
            foreach(var (target,_) in folders)
            {
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(target);
            }
            var watch=System.Diagnostics.Stopwatch.StartNew();
            foreach(var file in files)
            {
                if(count==0 || watch.ElapsedMilliseconds>=100)
                {
                    progress?.Report(new CreateProgress {Phase=ExternalPhase.Publishing,Done=count,
                        Total=files.Count,Current=file.Key});
                    watch.Restart();
                }
                token.ThrowIfCancellationRequested();
                try
                {
                    File.Move(file.Source,file.Target,overwrite);
                    count++;
                }
                catch(IOException) when(!overwrite && File.Exists(file.Target))
                {
                    skipped++;
                }
            }
            foreach(var (target,modified) in folders)
            {
                token.ThrowIfCancellationRequested();
                Directory.SetLastWriteTimeUtc(target,modified);
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"已保存 {count} 个文件，其余文件未能全部写入。原压缩包已保留。\n{ex.Message}",ex);
        }
        progress?.Report(new CreateProgress {Phase=ExternalPhase.Publishing,Done=count,Total=count,Current="完成"});
        return new ExtractResult {Extracted=count,Skipped=skipped};
    }

    private static void Cleanup(string temp)
    {
        var pending=new Stack<(DirectoryInfo Dir,bool Leave)>();
        pending.Push((new DirectoryInfo(temp),false));
        while(pending.TryPop(out var frame))
        {
            var (dir,leave)=frame;
            if(leave || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                dir.Delete(false);
                continue;
            }
            pending.Push((dir,true));
            foreach(var item in dir.EnumerateFileSystemInfos())
            {
                if(item is DirectoryInfo sub) pending.Push((sub,false));
                else
                {
                    if((item.Attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint))==FileAttributes.ReadOnly)
                        item.Attributes &= ~FileAttributes.ReadOnly;
                    item.Delete();
                }
            }
        }
    }
}
