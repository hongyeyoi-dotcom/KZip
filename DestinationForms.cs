namespace KZip;

internal sealed class ExtractDestinationForm : Form
{
    private readonly TextBox _target = new();
    internal string SelectedPath => _target.Text.Trim();

    public ExtractDestinationForm(string archive, IReadOnlyList<ArchiveItem>? items) : this(archive,items,null) { }

    internal ExtractDestinationForm(string archive,IReadOnlyList<ArchiveItem>? items,ArchiveSession? session)
    {
        Text = "解压到";
        Font = AppFont.Base;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(552,330);
        var parent = Path.GetDirectoryName(Path.GetFullPath(archive))!;
        var stem = SmartExtract.ArchiveStem(archive);
        var suggested = Path.Combine(parent,stem is "" or "." or ".." ? "解压文件" : stem);
        if(File.Exists(suggested)) suggested=SmartExtract.UniqueFolder(parent,stem);
        _target.Text = suggested;
        var browse = new Button { Text = "浏览…" };
        browse.Click += (_,_) =>
        {
            using var pick = new FolderBrowserDialog { Description = "选择解压目标文件夹",
                InitialDirectory = Directory.Exists(SelectedPath) ? SelectedPath : parent };
            if (pick.ShowDialog(this) == DialogResult.OK) _target.Text = pick.SelectedPath;
        };
        Button Preset(string title,string path)
        {
            var button = new Button { Text = title, Enabled = path.Length > 0 };
            button.Click += (_,_) => { _target.Text = path; _target.Focus(); _target.SelectAll(); };
            return button;
        }
        string engine=ArchiveSupport.NeedsZpaq(archive) ? "ZPAQ" :
            ArchiveSupport.NeedsBrotli(archive) ? "Brotli" : "7-Zip";
        var (count,bytes)=items==null ? (0,0L) : session?.Summarize(items) ??
            (items.Count(i=>!i.IsDirectory),items.Sum(i=>i.Size));
        var summary = items is null ? $"{engine} 引擎    ·    解压完成后保存到目标文件夹" :
            count==0 && items.Any(i=>i.IsDirectory) ? "仅包含空目录    ·    保留目录结构" :
            $"{count:N0} 个文件    ·    {ArchiveItem.FormatSize(bytes)}    ·    保留目录结构";
        var run = new Button { Text = "开始解压" };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        var hint = PageLayout.Note("如果目标文件夹不存在，将在解压时创建。");
        run.Click += (_,_) =>
        {
            if (!Path.IsPathFullyQualified(SelectedPath) || File.Exists(SelectedPath))
            {
                hint.Text = "请输入完整的文件夹路径，或点击浏览选择文件夹。";
                _target.Focus();
                return;
            }
            try { _target.Text = Path.GetFullPath(SelectedPath); }
            catch (Exception ex) { hint.Text = ex.Message; return; }
            DialogResult = DialogResult.OK;
        };
        AcceptButton = run;
        CancelButton = cancel;
        Controls.Add(DialogKit.Stack(3,DialogKit.Intro("\uE896",Path.GetFileName(archive),summary),
            UiLayout.FieldRow("目标位置",DialogKit.Input(_target),browse),
            UiLayout.ButtonRow(FlowDirection.LeftToRight,Preset("同名文件夹",suggested),
                Preset("压缩包所在目录",parent),Preset("桌面",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))),
            hint, UiLayout.ButtonRow(FlowDirection.RightToLeft,cancel,run)));
        SkinHooks.Attach(this,Theme.Parse(SettingsStore.Load().Theme));
        Shown += (_,_) => { _target.Select(0,0); run.Focus(); };
        DialogKit.Fit(this,718,337);
    }
}

internal sealed class MergeVolumesForm : Form
{
    private readonly TextBox _first = new() { PlaceholderText = "选择以 .001 结尾的分卷文件" };
    private readonly TextBox _output = new() { PlaceholderText = "合并后的文件路径" };
    internal string First => _first.Text.Trim();
    internal string Output => _output.Text.Trim();

    public MergeVolumesForm()
    {
        Text = "合并分卷";
        Font = AppFont.Base;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(560,335);
        var open = new Button { Text = "浏览…" };
        var save = new Button { Text = "另存为…" };
        var run = new Button { Text = "开始合并" };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        var hint = PageLayout.Note("将所有分卷放在同一文件夹内，文件名按 .001、.002、.003 顺序编号。");
        open.Click += (_,_) =>
        {
            using var pick = new OpenFileDialog { Title = "选择首个分卷", Filter = "首个分卷|*.001" };
            if (pick.ShowDialog(this) != DialogResult.OK) return;
            _first.Text = pick.FileName;
            _output.Text = pick.FileName[..^4];
        };
        save.Click += (_,_) =>
        {
            using var pick = new SaveFileDialog { Title = "合并后的压缩包", Filter = "所有文件|*.*",
                FileName = Path.GetFileName(Output), OverwritePrompt = false };
            if (pick.ShowDialog(this) == DialogResult.OK) _output.Text = pick.FileName;
        };
        run.Click += (_,_) =>
        {
            if (!File.Exists(First) || !First.EndsWith(".001",StringComparison.OrdinalIgnoreCase))
            { hint.Text = "请选择有效的首个分卷文件（.001）。"; return; }
            if (!Path.IsPathFullyQualified(Output) || Directory.Exists(Output))
            { hint.Text = "请输入完整的目标文件路径。"; return; }
            if (File.Exists(Output) && AppNotice.Show(this,$"文件已存在，确认替换？\n{Output}",Text,
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            DialogResult = DialogResult.OK;
        };
        AcceptButton = run;
        CancelButton = cancel;
        Controls.Add(DialogKit.Stack(3,DialogKit.Intro("\uE8B1","合并分卷文件","按编号读取分卷，拼合为一个完整文件。"),
            UiLayout.FieldRow("首个分卷",DialogKit.Input(_first),open), UiLayout.FieldRow("合并到",DialogKit.Input(_output),save),hint,
            UiLayout.ButtonRow(FlowDirection.RightToLeft,cancel,run)));
        SkinHooks.Attach(this,Theme.Parse(SettingsStore.Load().Theme));
        DialogKit.Fit(this,718,339);
    }
}
