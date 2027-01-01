using System;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

public sealed class PasswordManagerForm : Form
{
    private readonly ListView _list = new();
    private readonly Label _status = new();

    public PasswordManagerForm()
    {
        new Shell(this).Assemble(this);
        DialogKit.Fit(this,736,510);
    }

    private sealed class Shell : FormShell
    {
        private readonly PasswordManagerForm _owner;

        public Shell(PasswordManagerForm owner) => _owner = owner;

        protected override string Title => "密码管理器";

        protected override Size? MinSize => new Size(568,355);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            o._list.Dock = DockStyle.Fill;
            o._list.View = View.Details;
            o._list.FullRowSelect = true;
            o._list.MultiSelect = true;
            o._list.Columns.Add("压缩包", 400);

            o._list.Resize += (_,_) => o._list.Columns[0].Width = Math.Max(180,o._list.ClientSize.Width-8);
            var copy = new Button { Text = "复制密码" };
            var remove = new Button { Text = "删除选中" };
            var clear = new Button { Text = "全部清除" };
            var close = new Button { Text = "关闭", DialogResult = DialogResult.OK };

            copy.Click += (_, _) =>
            {
                if (o._list.SelectedItems.Count != 1)
                {
                    o._status.Text = "请选择一个条目。";
                    return;
                }

                var path = o._list.SelectedItems[0].Text;
                var password = PasswordStore.Get(path);
                if (password is null)
                {
                    o._status.Text = "读取失败（可能换过 Windows 用户）。";
                    return;
                }

                Clipboard.SetText(password);
                o._status.Text = "密码已复制到剪贴板。";
            };

            remove.Click += (_, _) =>
            {
                foreach (ListViewItem item in o._list.SelectedItems)
                {
                    PasswordStore.Remove(item.Text);
                }

                o.RefreshList();
                o._status.Text = "已删除选中条目。";
            };

            clear.Click += (_, _) =>
            {
                if (AppNotice.Show(o, "清空所有已保存密码？", "KZip", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                {
                    PasswordStore.Clear();
                    o.RefreshList();
                    o._status.Text = "已清空。";
                }
            };

            o.CancelButton = close;
            o.AcceptButton = close;

            o._status.AutoSize = true;
            o._status.MaximumSize = new Size(int.MaxValue, 0);
            o._status.ForeColor = Color.DimGray;

            return [DialogKit.Stack(1,
                DialogKit.Intro("\uE72E","已保存的密码","按压缩包路径管理当前 Windows 用户保存的密码。"),
                DialogKit.Frame(o._list),o._status,
                UiLayout.ButtonRow(FlowDirection.RightToLeft,close,clear,remove,copy))];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
            _owner.RefreshList();
        }
    }

    private void RefreshList()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var path in PasswordStore.Paths)
        {
            _list.Items.Add(new ListViewItem(path));
        }

        _list.EndUpdate();
        if (_list.Items.Count == 0)
        {
            _status.Text = "还没有保存密码。打开加密包时勾选“保存到密码管理器”即可。";
        }
    }
}
