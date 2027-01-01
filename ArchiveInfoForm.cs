using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed class ArchiveInfoForm : Form
{
    private readonly ArchiveSession _session;

    public ArchiveInfoForm(ArchiveSession session)
    {
        _session = session;
        new Shell(this).Assemble(this);
        DialogKit.Fit(this,650,514);
    }

    private sealed class Shell : FormShell
    {
        private readonly ArchiveInfoForm _owner;

        public Shell(ArchiveInfoForm owner) => _owner = owner;

        protected override string Title => "压缩包属性";

        protected override Size? MinSize => new Size(560, 340);

        protected override Control[] BuildContent()
        {
            var session = _owner._session;

            var files = session.Items.Where(i => !i.IsDirectory).ToList();
            var totalSize = files.Sum(f => f.Size);
            var totalCompressed = files.Sum(f => f.CompressedSize);
            var ratio = totalSize <= 0 ? "-" : $"{totalCompressed * 100.0 / totalSize:0.0}%";

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ColumnCount = 2,
                Height = 260,
                MinimumSize = new Size(0, 140),
                Margin = new Padding(0, 0, 0, UiMetrics.Gap),
                AutoScroll = true,
            };
            table.ColumnStyles.Clear();
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            AddRow(table, "所在位置", System.IO.Path.GetDirectoryName(session.Path) ?? session.Path);

            AddRow(table, "文件夹", (session.Items.Count - files.Count).ToString("N0"));
            AddRow(table, "文件数", files.Count.ToString("N0"));
            AddRow(table, "原始大小", ArchiveItem.FormatSize(totalSize) + $"（{totalSize:N0} 字节）");
            AddRow(table, "压缩后大小", ArchiveItem.FormatSize(totalCompressed) + $"（{totalCompressed:N0} 字节）");
            AddRow(table, "压缩率", ratio);

            var close = new Button { Text = "关闭", DialogResult = DialogResult.OK };
            _owner.AcceptButton = close;
            _owner.CancelButton = close;
            _owner.Shown += (_,_) =>
            {
                close.Focus();
                foreach (var field in table.Controls.OfType<TextBox>()) field.Select(0,0);
            };

            return [DialogKit.Stack(1,
                DialogKit.Intro("\uE8B7", System.IO.Path.GetFileName(session.Path),
                    session.ArchiveTypeName.ToUpperInvariant() + (session.IsSolid ? "  ·  固实压缩" : "") + $"    /    {session.Items.Count:N0} 个条目"),
                DialogKit.Frame(table), UiLayout.ButtonRow(FlowDirection.RightToLeft, close))];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
        }

        private static void AddRow(TableLayoutPanel table, string label, string value)
        {
            var row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Percent,1));

            var name = new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Color.DimGray,
                Margin = new Padding(0, 6, 8, 6),
            };

            var text = new TextBox
            {
                Text = value,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                BackColor = SystemColors.Control,
                Margin = new Padding(0, 4, 0, 4),
            };

            table.Controls.Add(name, 0, row);
            table.Controls.Add(text, 1, row);
        }
    }
}
