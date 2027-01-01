using System.Globalization;

namespace KZip;

internal sealed class SevenZipOutput : IDisposable
{
    private readonly string _target;
    private readonly string _folder;
    private readonly bool _split;
    internal string Staged { get; }
    internal string First => _split ? Staged + ".001" : Staged;

    internal SevenZipOutput(string output,bool split)
    {
        _target=Path.GetFullPath(output);
        _split=split;
        var parent=Path.GetDirectoryName(_target)!;
        Directory.CreateDirectory(parent);
        if (_split) RejectExistingParts(_target);
        _folder=Path.Combine(parent,".kzip-build-"+Guid.NewGuid().ToString("N"));
        Staged=Path.Combine(_folder,Path.GetFileName(_target));
        Directory.CreateDirectory(_folder);
    }

    internal static void RejectExistingParts(string target)
    {
        var parent=Path.GetDirectoryName(Path.GetFullPath(target))!;
        var prefix=Path.GetFileName(target)+".";
        if (!Directory.Exists(parent)) return;
        foreach (var path in Directory.EnumerateFileSystemEntries(parent,prefix+"*"))
        {
            var file=Path.GetFileName(path);
            if (!file.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
            var suffix=file[prefix.Length..];
            if (int.TryParse(suffix,NumberStyles.None,CultureInfo.InvariantCulture,out var n) &&
                n>0 && n.ToString("D3",CultureInfo.InvariantCulture)==suffix)
                throw new IOException($"已有同名分卷 {file}。为避免混入旧数据，请更换压缩包名称或目标文件夹。");
        }
    }

    internal void ExcludeOutputs(List<string> arguments,string root,IReadOnlyList<string> sources)
    {
        foreach (var source in sources)
        {
            if (!Directory.Exists(source)) continue;
            var prefix=Path.EndsInDirectorySeparator(source)?source:source+Path.DirectorySeparatorChar;
            if (!_folder.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
            arguments.Add("-x!"+Path.GetRelativePath(root,_folder));
            if (File.Exists(_target)) arguments.Add("-x!"+Path.GetRelativePath(root,_target));
            break;
        }
    }

    internal void Commit(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!_split)
        {
            if (new FileInfo(Staged).Length==0) throw new IOException("新压缩包为空，已保留原文件。");
            File.Move(Staged,_target,true);
            return;
        }

        var parts=SplitMergeService.FindVolumes(First);
        if (parts.Any(path=>new FileInfo(path).Length==0))
            throw new IOException("检测到空分卷，已停止保存。");
        RejectExistingParts(_target);
        var moved=new Stack<(string From,string To)>();
        try
        {
            foreach (var path in parts.Reverse())
            {
                token.ThrowIfCancellationRequested();
                var destination=_target+Path.GetExtension(path);
                File.Move(path,destination,overwrite:false);
                moved.Push((path,destination));
            }
        }
        catch (Exception failure)
        {
            var remaining=new List<string>();
            foreach (var (from,to) in moved)
            {
                try { File.Move(to,from,overwrite:false); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { remaining.Add(to); }
            }
            if (remaining.Count!=0)
                throw new IOException("分卷保存未完成，以下文件仍在目标目录内，请检查："+string.Join("、",remaining),failure);
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_folder)) File.Delete(file);
            Directory.Delete(_folder,recursive:false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"暂存目录未能清理：{_folder} ({ex.Message})");
        }
    }
}
