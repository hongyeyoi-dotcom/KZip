namespace KZip;

internal static class AppNotice
{
    internal static DialogResult Choose(IWin32Window owner,string question,string yes,string no)
    {
        using var form = new NoticeForm(question,"KZip",MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button1,yes,no);
        return form.ShowDialog(owner);
    }

    internal static DialogResult Show(string text, string caption, MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None, MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
        => Show(null,text,caption,buttons,icon,defaultButton);

    internal static DialogResult Show(IWin32Window? owner, string text, string caption,
        MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
            buttons is not (MessageBoxButtons.OK or MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel))
            return MessageBox.Show(owner,text,caption,buttons,icon,defaultButton);
        using var dialog = new NoticeForm(text,caption,buttons,icon,defaultButton);
        var result = dialog.ShowDialog(owner);
        return result == DialogResult.Cancel && buttons == MessageBoxButtons.YesNo ? DialogResult.No : result;
    }
}

internal sealed class NoticeForm : Form
{
    internal NoticeForm(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton) : this(text,caption,buttons,icon,defaultButton,"是","否") { }

    internal NoticeForm(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,string positive,string negative)
    {
        Text = "KZip";
        AccessibleName=caption;
        Font = AppFont.Base;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        var (glyph,title) = icon switch
        {
            MessageBoxIcon.Error => ("\uEA39","操作失败"),
            MessageBoxIcon.Warning => ("\uE7BA","请注意"),
            MessageBoxIcon.Question => ("\uE9CE","确认操作"),
            _ => ("\uE946",buttons == MessageBoxButtons.OK ? "提示" : "确认操作")
        };
        var body = new TextBox
        {
            ReadOnly = true, Multiline = true, TabStop = false, Text = text.ReplaceLineEndings(),
            ScrollBars = ScrollBars.None, WordWrap = true, AccessibleName = "消息"
        };
        var ok = new Button { Text = "确定",DialogResult = DialogResult.OK };
        var yes = new Button { Text = positive,DialogResult = DialogResult.Yes };
        var no = new Button { Text = negative,DialogResult = DialogResult.No };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        Button[] actions = buttons switch
        {
            MessageBoxButtons.YesNo => [yes,no],
            MessageBoxButtons.YesNoCancel => [yes,no,cancel],
            _ => [ok]
        };
        var focus = actions[Math.Clamp((int)defaultButton / 256,0,actions.Length-1)];
        AcceptButton = focus;
        CancelButton = actions[^1];
        Shown += (_,_) => { body.Select(0,0); focus.Focus(); };
        var intro = DialogKit.Intro(glyph, caption == "KZip" ? title : caption, "KZip    /    " + AppVersion.Display);
        Controls.Add(DialogKit.Stack(1,intro, DialogKit.Frame(body),
            UiLayout.ButtonRow(FlowDirection.RightToLeft,actions.Reverse().ToArray())));
        SkinHooks.Attach(this,Theme.Parse(SettingsStore.Load().Theme));
        MinimumSize = new Size(395,260);
        var size = TextRenderer.MeasureText(body.Text,body.Font,new Size(460,0),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        body.Resize += (_,_) =>
        {
            if (body.Width < 40) return;
            int needed = TextRenderer.MeasureText(body.Text,body.Font,new Size(body.Width-22,0),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            var bars = body.Height < needed ? ScrollBars.Vertical : ScrollBars.None;
            if (body.ScrollBars != bars) body.ScrollBars = bars;
        };
        DialogKit.Fit(this,560,252 + Math.Clamp(size.Height,32,350));
    }
}
