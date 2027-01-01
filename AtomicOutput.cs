namespace KZip;

internal static class AtomicOutput
{
    /// <summary>在目标目录创建临时文件。写入成功且未收到取消请求时才移动到最终路径。</summary>
    internal static void Write(string destination, Action<string> writer, CancellationToken token=default,
        bool overwrite=true, bool allowEmpty=false)
    {
        token.ThrowIfCancellationRequested();
        var path=Path.GetFullPath(destination);
        var folder=Path.GetDirectoryName(path) ?? throw new IOException("无法确定输出目录。");
        Directory.CreateDirectory(folder);
        var extension=allowEmpty ? "" : Path.GetExtension(path);
        var temp=Path.Combine(folder,$".kzip-{Guid.NewGuid():N}.tmp{extension}");

        using (File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { }
        bool committed=false;
        try
        {
            writer(temp);
            token.ThrowIfCancellationRequested();
            if (!allowEmpty && new FileInfo(temp).Length==0) throw new IOException("写入的文件为空，原文件已保留。");
            File.Move(temp,path,overwrite);
            committed=true;
        }
        finally
        {
            if (!committed)
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    internal static void WriteJson(string destination, string json)
    {
        Write(destination,temp =>
        {
            using var stream=new FileStream(temp,FileMode.Truncate,FileAccess.Write,FileShare.None);
            stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
            stream.Flush(flushToDisk:true);
        });
    }
}
