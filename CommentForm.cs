using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

public sealed class CommentForm : Form
{
    private readonly TextBox _text = new();
    private readonly string _zipPath;

    public CommentForm(string zipPath)
    {
        _zipPath = zipPath;
        new Shell(this).Assemble(this);
        DialogKit.Fit(this,665,508);
    }

    private sealed class Shell : FormShell
    {
        private readonly CommentForm _owner;

        public Shell(CommentForm owner) => _owner = owner;

        protected override string Title => "压缩包注释";

        protected override Size? MinSize => new Size(520, 340);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            var note = DialogKit.Intro("\uE90A",System.IO.Path.GetFileName(o._zipPath),"ZIP 注释会随压缩包一起保存");
            o._text.Multiline = true;
            o._text.ScrollBars = ScrollBars.Vertical;
            o._text.AcceptsReturn = true;
            o._text.Dock = DockStyle.Fill;
            o._text.Font = AppFont.Mono;

            var count = PageLayout.Note("");
            o._text.MaxLength = 65535;
            var ok = new Button { Text = "保存", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };

            void CountBytes()
            {
                var bytes = System.Text.Encoding.UTF8.GetByteCount(o._text.Text);
                ok.Enabled = bytes <= 65535;
                count.Text = $"UTF-8    ·    {bytes:N0} / 65,535 字节" + (ok.Enabled ? "" : "    超出上限，请缩短注释");
            }
            o._text.TextChanged += (_,_) => CountBytes();
            CountBytes();
            ok.Click += (_, _) =>
            {
                try
                {
                    ZipCommentService.Set(o._zipPath, o._text.Text);
                }
                catch (Exception ex)
                {
                    AppNotice.Show(o, ex.Message, "KZip", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    o.DialogResult = DialogResult.None;
                }
            };

            o.AcceptButton = ok;
            o.CancelButton = cancel;

            return [DialogKit.Stack(1,note,DialogKit.Frame(o._text),count,
                UiLayout.ButtonRow(FlowDirection.RightToLeft, cancel, ok))];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));

            try
            {
                _owner._text.Text = ZipCommentService.Get(_owner._zipPath) ?? "";
            }
            catch (Exception ex)
            {
                _owner._text.Text = "";
                form.Controls[0].Controls[0].Text = "读取注释失败：" + ex.Message;
            }
        }
    }
}
