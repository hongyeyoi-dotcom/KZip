using System.Diagnostics;

namespace KZip;

internal static class EngineProcess
{
    internal static void Run(Process process,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        process.Start();
        try
        {
            if(process.StartInfo.RedirectStandardInput) process.StandardInput.Close();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            while(!process.WaitForExit(80)) token.ThrowIfCancellationRequested();
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            if(!process.HasExited)
            {
                try { process.Kill(entireProcessTree:true); }
                catch (InvalidOperationException) { }
                if(process.WaitForExit(5000)) process.WaitForExit();
            }
        }
    }
}
