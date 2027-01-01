using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace KZip;

internal static class EachCompressRunner
{
    private static string QueueDir => Path.Combine(Path.GetTempPath(), "KZip");

    private static void Trace(string message)
    {
        if (Environment.GetEnvironmentVariable("KZIP_EACH_TRACE") is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(QueueDir);
            File.AppendAllText(
                Path.Combine(QueueDir, "each.log"),
                $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    public static int Run(string[] paths, OutFormat format, int level) =>
        RunCore(paths, format, level, deleteSource: false);

    public static int RunSingle(string[] paths, OutFormat format, int level, bool deleteSource) =>
        Start(paths,format,level,deleteSource,true);

    public static int RunCore(string[] paths, OutFormat format, int level, bool deleteSource) =>
        Start(paths,format,level,deleteSource,false);

    internal static string BatchKey(bool single,OutFormat format,int level,bool deleteSource) =>
        $"{(single?"one":"each")}-{format}-{level}-{(deleteSource?"recycle":"keep")}";

    private static int Start(string[] paths,OutFormat format,int level,bool deleteSource,bool single)
    {
        try
        {
            if (SelectionBatch.CleanPaths(paths).Count==0)
                throw new IOException("找不到选中的文件或文件夹。");
            var batch=SelectionBatch.Join(paths,BatchKey(single,format,level,deleteSource));
            if(batch==null) return 0;
            var sources=batch.Select(p=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(sources.Count==0) throw new IOException("没有可压缩的来源。");
            var ok=Compress(sources,format,level,deleteSource,single);
            Trace($"compress done ok={ok} sources={sources.Count}");
            return ok ? 0 : 1;
        }
        catch(Exception ex)
        {
            AppNotice.Show(ex.Message,"压缩未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }

    internal static string PlanSingleOutput(IReadOnlyList<string> sources,OutFormat format) =>
        Plan(sources,format,true).Single();

    internal static List<string> PlanOutputs(IReadOnlyList<string> sources,OutFormat format) =>
        Plan(sources,format,false);

    private static List<string> Plan(IReadOnlyList<string> sources,OutFormat format,bool single)
    {
        if (sources.Count==0) throw new ArgumentException("没有可压缩的来源。");
        var used=sources.Select(p=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outputs=new List<string>();
        var extension=ExtensionFor(format);
        foreach(var raw in sources)
        {
            var source=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            var parent=Path.GetDirectoryName(source) ?? throw new IOException("请为磁盘根目录单独选择输出位置。");
            var stem=Directory.Exists(source)?Path.GetFileName(source):Path.GetFileNameWithoutExtension(source);
            if(string.IsNullOrWhiteSpace(stem)) stem="archive";
            string target=Path.Combine(parent,stem+extension);
            for(int n=1;used.Contains(target) || Path.Exists(target);n++)
                target=Path.Combine(parent,$"{stem} ({n}){extension}");
            used.Add(target);
            outputs.Add(target);
            if(single) break;
        }
        return outputs;
    }

    private static bool Compress(List<string> sources,OutFormat format,int level,bool deleteSource,bool single)
    {
        var outputs=Plan(sources,format,single);
        var useShadow=SettingsStore.Load().UseVolumeShadow;
        var skipped=new List<string>();
        int completed=0;
        using var dialog=new CompressProgressForm();
        var progress=new Progress<CreateProgress>(dialog.UpdateProgress);
        IProgress<string> jobName=new Progress<string>(dialog.ResetForNextJob);
        var work=Task.Run(()=>
        {
            var token=dialog.Cts.Token;
            ArchiveService.ValidateTargets(outputs,sources,deleteSource);
            var snapshot=deleteSource ? SourceSnapshot.Capture(sources,token) : null;
            for(int i=0;i<outputs.Count;i++)
            {
                token.ThrowIfCancellationRequested();
                jobName.Report(Path.GetFileName(outputs[i]));
                IReadOnlyList<string> job=single ? sources : [sources[i]];
                ArchiveService.Create(outputs[i],format,job,level,progress,token,pause:dialog.Pause,
                    onSkipped:files=>skipped.AddRange(files),useVolumeShadow:useShadow,
                    verifyBeforeCommit:deleteSource,replaceExisting:false);
                snapshot?.RecordOutput(outputs[i],false);
                completed++;
            }
            if(snapshot!=null && skipped.Count==0)
            {
                if (format==OutFormat.Rar || outputs.Any(path=>!File.Exists(path) || new FileInfo(path).Length==0))
                    throw new IOException("无法确认所有压缩包都已通过校验，已保留原始文件。");
                snapshot.Confirm(token);
            }
        });
        _=work.ContinueWith(_=>dialog.Finish(),TaskScheduler.Default);
        dialog.ShowDialog();
        try { work.GetAwaiter().GetResult(); }
        catch(OperationCanceledException)
        {
            if(completed>0) AppNotice.Show($"已停止，已完成 {completed} 个压缩文件。原始文件已保留。","KZip");
            return false;
        }
        if(skipped.Count>0)
        {
            var names=string.Join(Environment.NewLine,skipped.Take(10).Select(Path.GetFileName));
            AppNotice.Show($"有 {skipped.Count} 个文件未能读取，压缩包不完整。原始文件已保留。\n\n{names}",
                "压缩未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
        if(dialog.Cts.IsCancellationRequested) return false;
        if(deleteSource)
        {
            var (_,failures)=RecycleBin.DeleteMany(sources);
            if(failures.Count>0)
            {
                AppNotice.Show(string.Join(Environment.NewLine,failures.Take(10)),"部分文件未移至回收站",
                    MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return false;
            }
        }
        return true;
    }

    private static string ExtensionFor(OutFormat format) => format switch
    {
        OutFormat.Zip => ".zip",
        OutFormat.SevenZip => ".7z",
        OutFormat.Tar => ".tar",
        OutFormat.GZip => ".gz",
        OutFormat.Rar => ".rar",
        OutFormat.ZipX => ".zipx",
        OutFormat.Zpaq => ".zpaq",
        OutFormat.Brotli => ".br",
        _ => ".zip",
    };
}
