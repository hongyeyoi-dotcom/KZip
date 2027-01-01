using System.Windows.Forms;

namespace KZip;

internal static class Notify
{
    internal static bool ShowCompletion
    {
        get
        {
            try
            {
                return SettingsStore.Load().ShowCompletionDialogs;
            }
            catch
            {
                return true;
            }
        }
    }

    internal static void Completion(IWin32Window? owner, string text, string caption = "KZip")
    {
        if (!ShowCompletion)
        {
            return;
        }

        if (owner is null)
        {
            AppNotice.Show(text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            AppNotice.Show(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    internal static bool AskCompletion(IWin32Window? owner, string text, string caption = "KZip")
    {
        if (!ShowCompletion)
        {
            return false;
        }

        var answer = owner is null
            ? AppNotice.Show(text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Information)
            : AppNotice.Show(owner, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Information);

        return answer == DialogResult.Yes;
    }
}
