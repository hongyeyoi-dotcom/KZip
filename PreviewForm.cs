using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KZip;

public sealed class PreviewForm : Form
{
    private readonly MemoryStream _buffer = new();

    private readonly ArchiveItem _item;

    private void LoadImage()
    {
        try
        {
            using (var entry = _item.Entry?.OpenEntryStream() ?? throw new InvalidDataException("此条目不能直接预览。"))
            {
                entry.CopyTo(_buffer);
            }

            _buffer.Position = 0;
            var image = Image.FromStream(_buffer);
            _picture.Image = image;
            _status.Text = $"{image.Width} × {image.Height}  ·  {ArchiveItem.FormatSize(_buffer.Length)}  ·  {_item.Key}";
        }
        catch (Exception ex)
        {
            _status.Text = "无法预览：" + ex.Message;
        }
    }
    private readonly PictureBox _picture = new();
    private readonly Label _status = new();

    public PreviewForm(ArchiveSession session, ArchiveItem item)
    {
        _item = item;
        new Shell(this).Assemble(this);
        DialogKit.Fit(this,885,676);
    }

    private sealed class Shell : FormShell
    {
        private readonly PreviewForm _owner;

        public Shell(PreviewForm owner) => _owner = owner;

        protected override string Title => $"预览 - {_owner._item.Name}";

        protected override Size? MinSize => new Size(640, 480);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            o._picture.Dock = DockStyle.Fill;
            o._picture.SizeMode = PictureBoxSizeMode.Zoom;
            o._picture.BackColor = Color.Transparent;

            o._status.UseMnemonic = false;
            o._status.AutoSize = true;
            o._status.Dock = DockStyle.Top;
            o._status.TextAlign = ContentAlignment.MiddleLeft;
            o._status.ForeColor = Color.DimGray;

            return [DialogKit.Stack(1,
                DialogKit.Intro("\uEB9F",o._item.Name,"图片预览    ·    Esc 关闭预览"),
                DialogKit.Frame(o._picture),o._status)];
        }

        protected override void WireEvents(Form form)
        {
            SkinHooks.Attach(form, Theme.Parse(SettingsStore.Load().Theme));
            form.KeyPreview = true;
            form.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    form.Close();
                }
            };

            _owner.LoadImage();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _picture.Image = null;
        _buffer.Dispose();
        base.OnFormClosed(e);
    }
}
