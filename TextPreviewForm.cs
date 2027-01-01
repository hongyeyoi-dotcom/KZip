using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KZip;

public sealed class TextPreviewForm : Form
{
    private readonly RichTextBox _textBox = new();
    private readonly Label _status = new();

    private readonly ArchiveItem _item;

    private readonly Shell _shell;
    private const int MaxBytes = 4 * 1024 * 1024;

    public TextPreviewForm(ArchiveSession session, ArchiveItem item)
    {
        _item = item;
        _shell = new Shell(this);
        _shell.Assemble(this);
        DialogKit.Fit(this,885,676);
    }

    private sealed class Shell : FormShell
    {
        private readonly TextPreviewForm _owner;

        public Shell(TextPreviewForm owner) => _owner = owner;

        protected override string Title => $"预览 - {_owner._item.Name}";

        protected override Size? MinSize => new Size(640, 480);

        protected override Control[] BuildContent()
        {
            var o = _owner;

            o._textBox.Dock = DockStyle.Fill;
            o._textBox.ReadOnly = true;
            o._textBox.WordWrap = false;
            o._textBox.ScrollBars = RichTextBoxScrollBars.Both;
            o._textBox.Font = AppFont.Mono;
            o._textBox.BackColor = Color.White;
            o._textBox.DetectUrls = false;

            o._status.UseMnemonic = false;
            o._status.AutoSize = true;
            o._status.Dock = DockStyle.Top;
            o._status.TextAlign = ContentAlignment.MiddleLeft;
            o._status.ForeColor = Color.DimGray;

            return [DialogKit.Stack(1,
                DialogKit.Intro("\uE8A5",o._item.Name,"文本预览    ·    Esc 关闭预览"),
                DialogKit.Frame(o._textBox),o._status)];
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

            _owner.LoadText();
        }
    }

    private void LoadText()
    {
        const int Limit = MaxBytes;

        try
        {
            using var stream = _item.Entry?.OpenEntryStream() ?? throw new InvalidDataException("此条目不能直接预览。");
            using var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];
            var total = 0;
            int read;

            while (total < Limit && (read = stream.Read(chunk, 0, Math.Min(chunk.Length,Limit-total))) > 0)
            {
                buffer.Write(chunk, 0, read);
                total += read;
            }

            var truncated = _item.Size > total;
            var (text, encoding) = Decode(buffer.ToArray());
            _textBox.Text = text;
            _status.Text = (truncated ? $"仅显示前 {ArchiveItem.FormatSize(Limit)}  ·  " : "")
                + $"{encoding}   ·   {ArchiveItem.FormatSize(_item.Size)}   ·   {_item.Key}";
        }
        catch (Exception ex)
        {
            _status.Text = "无法预览：" + ex.Message;
        }
    }

    private static (string Text, string EncodingName) Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), "UTF-8 BOM");
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 LE");
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 BE");
        }

        try
        {
            var strictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
            return (strictUtf8.GetString(bytes), "UTF-8");
        }
        catch (DecoderFallbackException)
        {
        }

        try
        {
            var gb = Encoding.GetEncoding(54936);
            return (gb.GetString(bytes), "GB18030");
        }
        catch
        {
            return (Encoding.Latin1.GetString(bytes), "Latin1");
        }
    }
}
