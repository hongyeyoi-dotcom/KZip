using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace KZip;

internal static class SelectionBatch
{
    private static readonly TimeSpan IdleWindow = TimeSpan.FromMilliseconds(600);

    private static readonly TimeSpan HardLimit = TimeSpan.FromSeconds(5);

    private static string QueueDir => Path.Combine(Path.GetTempPath(), "KZip");

    private static string QueuePathFor(string purpose) => Path.Combine(QueueDir, $"batch-{purpose}.txt");

    private static string MutexNameFor(string purpose) => $@"Local\KZipBatch_{purpose}";

    private static void Trace(string purpose, string message)
    {
        if (Environment.GetEnvironmentVariable("KZIP_BATCH_TRACE") is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(QueueDir);
            File.AppendAllText(
                Path.Combine(QueueDir, "batch.log"),
                $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {purpose}: {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    /// <summary>合并资源管理器为同一组选择启动的多个进程。返回 null 表示已有其他进程接管任务。</summary>
    public static List<string>? Join(string[] paths, string purpose)
    {
        var real = CleanPaths(paths);
        Trace(purpose, $"start args={paths.Length} real={real.Count}");
        if (real.Count == 0)
        {
            Trace(purpose, "no real paths");
            return null;
        }

        using var gate=new Mutex(false,MutexNameFor(purpose));
        using var lease=new Mutex(false,MutexNameFor(purpose)+"_owner");
        bool leader=false;
        var path=QueuePathFor(purpose);
        try
        {
            if(!Acquire(gate,3000)) throw new IOException("等待快速压缩队列超时，请重试。");
            try
            {
                leader=Acquire(lease,0);
                Directory.CreateDirectory(QueueDir);
                using var stream=new FileStream(path,leader?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.Read);
                using var writer=new StreamWriter(stream);
                foreach(var source in real)
                    writer.WriteLine(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(source))));
            }
            finally { gate.ReleaseMutex(); }
            if(!leader) return null;
            var watch=Stopwatch.StartNew();
            long length=-1;
            var changed=TimeSpan.Zero;
            while(true)
            {
                Thread.Sleep(80);
                if(!Acquire(gate,3000)) throw new IOException("无法读取压缩队列，请重试。");
                try
                {
                    long size=new FileInfo(path).Length;
                    if(size!=length){length=size; changed=watch.Elapsed;}
                    if(watch.Elapsed<HardLimit && watch.Elapsed-changed<IdleWindow) continue;
                    var batch=File.ReadAllLines(path)
                        .Where(line=>!string.IsNullOrWhiteSpace(line))
                        .Select(line=>System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(line)))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    File.Delete(path);
                    lease.ReleaseMutex();
                    leader=false;
                    Trace(purpose,$"collected {batch.Count}");
                    return batch;
                }
                finally { gate.ReleaseMutex(); }
            }
        }
        finally { if(leader) lease.ReleaseMutex(); }
    }

    private static bool Acquire(Mutex mutex,int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch(AbandonedMutexException) { return true; }
    }

    public static List<string> CleanPaths(IEnumerable<string> paths)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in paths)
        {
            var path = raw?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(path) || path == "%1" || path == "%*")
            {
                continue;
            }

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                continue;
            }

            if (seen.Add(path))
            {
                list.Add(path);
            }
        }

        return list;
    }
}
