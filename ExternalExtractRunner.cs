namespace KZip;

internal static class ExternalExtractRunner
{
    internal static Task<ExtractResult> RunAsync(ExtractProgressForm form,string archivePath,
        string destination,string? password,CancellationToken token,bool overwrite=true,Action<CreateProgress>? update=null)
    {
        var name=Path.GetFileName(archivePath);
        var progress=new Progress<CreateProgress>(p=>
        {
            if(form.IsDisposed || token.IsCancellationRequested) return;
            form.ShowExternalProgress(p,name);
            update?.Invoke(p);
        });
        return Task.Run(()=>ArchiveExtractor.ExtractExternal(archivePath,destination,password,progress,token,overwrite),token);
    }

    public static ExtractResult Extract(string archivePath,string destination,string? password,IWin32Window? owner)
    {
        using var form=new ExtractProgressForm();
        form.PrepareExternal();
        Task<ExtractResult>? job=null;
        form.Shown+=(_,_) =>
        {
            job=RunAsync(form,archivePath,destination,password,form.Cts.Token);
            _=job.ContinueWith(_=>form.Finish(),TaskScheduler.Default);
        };
        if(owner==null) form.ShowDialog();
        else form.ShowDialog(owner);
        return job?.GetAwaiter().GetResult() ?? throw new OperationCanceledException();
    }
}
