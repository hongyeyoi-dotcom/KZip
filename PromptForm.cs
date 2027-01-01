using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

public sealed class PromptForm : Form
{
    private readonly TextBox _input = new();
    private readonly CheckBox _remember = new() { Text = "保存到密码管理器（DPAPI 加密）", AutoSize = true };

    private PromptForm(string title, string message, bool password, bool showRemember)
    {
        new Shell(this, title, message, password, showRemember).Assemble(this);
        DialogKit.Fit(this,590,showRemember ? 298 : 254);
    }

    private sealed class Shell : FormShell
    {
        private readonly PromptForm _owner;
        private readonly string _title;
        private readonly string _message;
        private readonly bool _password;
        private readonly bool _showRemember;

        public Shell(PromptForm owner, string title, string message, bool password, bool showRemember)
        {
            _owner = owner;
            _title = title;
            _message = message;
            _password = password;
            _showRemember = showRemember;
        }

        protected override string Title => _title;

        protected override Size? MinSize => new Size(465,226);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            var label = DialogKit.Intro(_password ? "\uE72E" : "\uE70F",_title,_message);

            o._input.UseSystemPasswordChar = _password;

            var ok = new Button { Text = "确定", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };

            o.AcceptButton = ok;
            o.CancelButton = cancel;

            var field = DialogKit.Frame(o._input);
            field.Height = Math.Max(44, o._input.PreferredHeight + 21);
            var rows = new List<Control> { label, field };

            if (_showRemember)
            {
                o._remember.AutoSize = true;
                o._remember.Margin = new Padding(0, 0, 0, UiMetrics.Gap);
                rows.Add(o._remember);
            }

            rows.Add(UiLayout.ButtonRow(FlowDirection.RightToLeft, cancel, ok));

            return [DialogKit.Stack(-1,rows.ToArray())];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
        }
    }

    public static string? Ask(IWin32Window owner, string title, string message, bool password = true)
    {
        var (value, _) = AskWithRemember(owner, title, message, showRemember: false, password);
        return value;
    }

    public static (string? Password, bool Remember) AskWithRemember(
        IWin32Window owner,
        string title,
        string message,
        bool showRemember,
        bool password = true)
    {
        using var form = new PromptForm(title, message, password, showRemember);
        var result = form.ShowDialog(owner);
        return result == DialogResult.OK ? (form._input.Text, form._remember.Checked) : (null, false);
    }
}
