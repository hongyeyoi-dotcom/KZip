using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace KZip;

public abstract class ProgressFormBase : Form
{
    private bool _external;
    private System.Windows.Forms.Timer? _elapsedTimer;

    internal void PrepareExternal()
    {
        if(_external) return;
        _external=true;
        _pause.Visible=false;
        _current.Visible=false;
        DialogKit.Fit(this,640,314);
        _elapsedTimer=new System.Windows.Forms.Timer { Interval=60 };
        _elapsedTimer.Tick+=(_,_) =>
        {
            _timing.Text=$"已用时 {FormatDuration(_watch.Elapsed)}";
            if(_overall.Indeterminate) _overall.Invalidate();
        };
        _elapsedTimer.Start();
        Disposed+=(_,_) => _elapsedTimer.Dispose();
    }

    internal void ShowExternalProgress(CreateProgress p,string archive)
    {
        if(_finishRequested || IsDisposed || Disposing) return;
        var saving=p.Phase==ExternalPhase.Publishing;
        bool unknown=p.Total<=0;
        _overall.Indeterminate=unknown;
        int value=unknown ? 0 : (int)Math.Clamp(p.Done*1000d/p.Total,0,1000);
        string title=p.Phase switch
        {
            ExternalPhase.Checking => "正在检查压缩包",
            ExternalPhase.Unwrapping => "正在展开内部 TAR",
            ExternalPhase.Publishing => $"正在保存文件    {p.Done} / {p.Total}",
            _ => unknown ? "正在解压" : $"正在解压    {value/10d:0.#}%"
        };
        string detail=saving ? "保存到目标文件夹" : "当前压缩包";
        string file=saving && p.Current.Length>0 ? p.Current : archive;
        Render(new ProgressFrame(value,title,0,detail,ShortenMiddle(file,88),file,
            (int)p.Phase,$"已用时 {FormatDuration(_watch.Elapsed)}"));
    }

    private readonly TransferMeter _overall = new() { Height = 13 };
    private readonly TransferMeter _current = new() { Height = 7 };
    private readonly Label _overallText = new();
    private readonly Label _timing = new() { AutoSize = true, ForeColor = Color.DimGray };
    private readonly Label _currentText = new();
    private readonly Label _fileText = new();
    private readonly Button _pause = new();
    private readonly Button _stop = new();
    private readonly Stopwatch _watch = Stopwatch.StartNew();

    private long? _lastPaint;

    private volatile bool _finishRequested;
    private string _lastFile = "";
    private int _lastIndex = -1;

    private static int _shownCount;

    internal static int ShownCount => Volatile.Read(ref _shownCount);

    internal static void ResetShownCount() => Volatile.Write(ref _shownCount, 0);

    private long _shownTicks;

    protected ProgressFormBase(string title)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;

        MaximizeBox = false;
        MinimizeBox = true;
        ShowInTaskbar = true;
        ControlBox = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = AppFont.Base;

        _overallText.Text = "正在准备文件…";
        _overallText.Font = AppFont.Title;
        _overallText.AutoSize = true;
        _currentText.Text = "当前文件";
        _currentText.AutoSize = true;
        _currentText.ForeColor = Color.DimGray;
        _fileText.AutoEllipsis = true;
        _fileText.UseMnemonic = false;
        _fileText.TextAlign = ContentAlignment.MiddleLeft;
        _pause.Text = "暂停";
        _pause.Click += (_, _) =>
        {
            if (Pause.IsPaused)
            {
                Pause.Resume();
                _pause.Text = "暂停";
            }
            else
            {
                Pause.Pause();
                _pause.Text = "继续";
            }
        };

        _stop.Text = "停止";
        _stop.Click += (_, _) =>
        {
            _stop.Enabled = false;
            _stop.Text = "停止中...";
            Cts.Cancel();
        };

        var buttons = UiLayout.ButtonRow(FlowDirection.RightToLeft, _stop, _pause);

        Controls.Add(DialogKit.Stack(4, _overallText, _overall, _currentText, _current,
            DialogKit.Frame(_fileText),_timing,buttons));
        SkinHooks.Attach(this,Theme.Parse(SettingsStore.Load().Theme));
        DialogKit.Fit(this,680,348);
        ResetButtons();
    }

    public PauseToken Pause { get; } = new();

    public CancellationTokenSource Cts { get; } = new();

    public string OverallText => (_overallText.Text + "    " + _timing.Text).TrimEnd();

    public string CurrentText => _currentText.Text;

    public string FileText => _fileText.Text;

    protected readonly record struct ProgressFrame(
        int OverallPermille,
        string OverallLine,
        int CurrentPermille,
        string CurrentLine,
        string FileLine,
        string FileKey,
        int Index, string Timing);

    protected void Render(ProgressFrame frame)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action<ProgressFrame>(Render), frame);
            }
            catch (InvalidOperationException)
            {
            }

            return;
        }

        var now = _watch.ElapsedMilliseconds;

        var stateChanged = !string.Equals(_lastFile, frame.FileKey, StringComparison.Ordinal) ||
                           _lastIndex != frame.Index;
        if (!stateChanged && frame.OverallPermille < 1000 && _lastPaint is { } previous && now - previous < 100)
        {
            return;
        }

        _lastPaint = now;
        _lastFile = frame.FileKey;
        _lastIndex = frame.Index;

        _overall.Value = Math.Clamp(frame.OverallPermille, 0, 1000);
        _overallText.Text = frame.OverallLine;
        _timing.Text = frame.Timing;

        _current.Value = Math.Clamp(frame.CurrentPermille, 0, 1000);
        _currentText.Text = frame.CurrentLine;

        _fileText.Text = frame.FileLine;
    }

    public void SetFileText(string text)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        _fileText.Text = text ?? "";
    }

    public void ResetForNextJob(string nextName)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action<string>(ResetForNextJob), nextName);
            }
            catch (InvalidOperationException)
            {
            }

            return;
        }

        _overall.Value = 0;
        _current.Value = 0;
        _overallText.Text = "准备中...";
        _timing.Text = "";
        _currentText.Text = "当前文件";
        _fileText.Text = nextName;
        _lastPaint = null;
        _lastFile = "";
        _lastIndex = -1;
        _watch.Restart();

        ResetButtons();
    }

    private void ResetButtons()
    {
        _stop.Enabled = true;
        _stop.Text = "停止";
        _pause.Text = "暂停";
    }

    public void Finish()
    {
        _finishRequested = true;

        if (!IsHandleCreated)
        {
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(Close));
            }
            else
            {
                Close();
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        Interlocked.Increment(ref _shownCount);
        Interlocked.Exchange(ref _shownTicks, _watch.ElapsedMilliseconds);

        if (_finishRequested)
        {
            Close();
        }
    }

    private long VisibleForMs
    {
        get
        {
            var shown = Interlocked.Read(ref _shownTicks);
            return shown <= 0 ? -1 : _watch.ElapsedMilliseconds - shown;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_finishRequested && e.CloseReason == CloseReason.UserClosing && !Cts.IsCancellationRequested)
        {
            Cts.Cancel();
        }

        if(_external && !_finishRequested && e.CloseReason==CloseReason.UserClosing)
        {
            e.Cancel=true;
            _stop.Enabled=false;
            _stop.Text="停止中…";
        }
        base.OnFormClosing(e);
    }

    protected static string ShortenMiddle(string path, int max)
    {
        if (path.Length <= max)
        {
            return path;
        }

        const string ellipsis = " ... ";
        var keep = max - ellipsis.Length;
        var head = keep / 2;
        var tail = keep - head;

        var tailStart = path.Length - tail;
        while (tailStart < path.Length && char.IsLowSurrogate(path[tailStart]))
        {
            tailStart++;
        }

        return string.Concat(path.AsSpan(0, head), ellipsis, path.AsSpan(tailStart));
    }

    protected static string FormatDuration(TimeSpan value)
    {
        if (value.TotalHours >= 1)
        {
            return $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";
        }

        return $"{value.Minutes:00}:{value.Seconds:00}";
    }

    protected string DescribeTiming(long doneBytes, long totalBytes)
    {
        var elapsed = _watch.Elapsed;
        var eta = TimeSpan.Zero;
        if (doneBytes > 0 && totalBytes > doneBytes)
        {
            var seconds = elapsed.TotalSeconds * (totalBytes - doneBytes) / doneBytes;
            if (seconds is > 0 and < 86400)
            {
                eta = TimeSpan.FromSeconds(seconds);
            }
        }

        var speed = doneBytes / 1024.0 / 1024.0 / Math.Max(0.001, elapsed.TotalSeconds);
        return $"用时 {FormatDuration(elapsed)}    剩余 {FormatDuration(eta)}    {speed:0.0} MB/s";
    }
}
