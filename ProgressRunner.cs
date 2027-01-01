using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KZip;

internal static class ProgressRunner
{
    public static ExtractResult? Extract(
        ArchiveSession session,
        List<ArchiveItem> items,
        string destination,
        bool overwrite,
        IWin32Window? owner)
    {
        ExtractResult? result = null;
        Exception? error = null;

        using var form = new ExtractProgressForm();
        form.Shown += (_, _) =>
        {
            var progress = new Progress<ExtractProgress>(form.UpdateProgress);
            Task.Run(() =>
            {
                try
                {
                    result = session.Extract(items, destination, overwrite, progress, form.Pause, form.Cts.Token);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    form.Finish();
                }
            });
        };

        if (owner is null)
        {
            form.ShowDialog();
        }
        else
        {
            form.ShowDialog(owner);
        }

        if (error is not null)
        {
            throw error;
        }

        return result;
    }
}
