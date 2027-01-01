using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed partial class ThemeStudioForm
{
    private SkinPreviewPanel? _preview;
    private readonly Label _status = new();

    private readonly Dictionary<string, Control> _colorButtons = new(StringComparer.Ordinal);
    private NumericUpDown? _cornerRadius;
    private ComboBox? _radiusMode;
    private ComboBox? _shadowStyle;
    private NumericUpDown? _spacing;
    private ComboBox? _focusRing;
    private NumericUpDown? _borderWidth;
    private ComboBox? _buttonFill;
    private CheckBox? _buttonGradient;
    private NumericUpDown? _iconSize;
    private CheckBox? _toolbarShowText;
    private CheckBox? _toolbarShowSeparator;

    private ComboBox? _toolbarIconSet;

    private ListBox? _themeList;
    private readonly TableLayoutPanel _recent = new()
    {
        ColumnCount=4, RowCount=1, Height=46, AccessibleName="最近使用"
    };

    private void RefreshRecent()
    {
        if (_themeList == null) return;
        _recent.SuspendLayout();
        try
        {
            if (_recent.ColumnStyles.Count==0)
                for (int i=0;i<4;i++) _recent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            _recent.Height=Math.Max(46,Font.Height+22);
            while (_recent.Controls.Count>0) _recent.Controls[0].Dispose();
            var items=_themeList.Items.OfType<ThemeItem>().ToArray();
            foreach (var id in new[] {_settings.Theme}.Concat(_settings.RecentThemes ?? [])
                         .Distinct(StringComparer.OrdinalIgnoreCase).Take(4))
            {
                var item=items.FirstOrDefault(x=>x.Theme.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
                if (item==null) continue;
                var b=new Button { Text=item.Theme.Name, AutoEllipsis=true, UseMnemonic=false,
                    Dock=DockStyle.Fill, Margin=new Padding(0,2,10,2),
                    AccessibleName="切换到"+item.Theme.Name };
                b.Click+=(_,_)=>_themeList.SelectedItem=item;
                _recent.Controls.Add(b);
            }
        }
        finally { _recent.ResumeLayout(true); }
    }

    private NumericUpDown? _toolbarHeight;
    private TextBox? _wallpaperPath;
    private ComboBox? _wallpaperMode;
    private ComboBox? _backdropKind;
    private CheckBox? _borderless;
    private NumericUpDown? _titleBarHeight;
    private ComboBox? _cornerRadiusMode;
    private NumericUpDown? _windowBorderWidth;
    private Control? _wallpaperOpacity;
    private Control? _opacity;
    private Control? _animation;
    private Control? _tint;
    private CheckBox? _followSystem;

    private static readonly (string Key, string Label, Func<Theme, Color> Get, Func<Theme, Color, Theme> Set)[] Slots =
    [
        ("Back",     "窗口背景",   t => t.Back,     (t, c) => t with { Back = c }),
        ("Text",     "正文文字",   t => t.Text,     (t, c) => t with { Text = c }),
        ("Surface",  "面板/列表",   t => t.Surface,  (t, c) => t with { Surface = c }),
        ("Input",    "输入框",     t => t.Input,    (t, c) => t with { Input = c }),
        ("Accent",   "强调色",     t => t.Accent,   (t, c) => t with { Accent = c }),
        ("OnAccent", "强调色文字", t => t.OnAccent, (t, c) => t with { OnAccent = c }),
        ("Muted",    "次要文字",   t => t.Muted,    (t, c) => t with { Muted = c }),
        ("Danger",   "警告/错误",  t => t.Danger,   (t, c) => t with { Danger = c }),
        ("Success",  "成功/正常",  t => t.Success,  (t, c) => t with { Success = c }),
        ("Border",   "边框/分隔线", t => t.Border,   (t, c) => t with { Border = c }),

        ("MenuBar",  "菜单栏背景",  t => t.EffectiveMenuBar, (t, c) => t with { MenuBar = c }),
        ("ToolBar",  "工具栏背景",  t => t.EffectiveToolBar, (t, c) => t with { ToolBar = c }),

        ("WindowBorder", "窗口边框", t => t.EffectiveWindowBorder, (t, c) => t with { WindowBorder = c }),

        ("TitleBarBack", "标题栏背景", t => t.TitleBarBackColor, (t, c) => t with
        {
            Window = (t.Window ?? WindowStyle.Default) with { TitleBarBack = c },
        }),
        ("TitleBarText", "标题栏文字", t => t.TitleBarTextColor, (t, c) => t with
        {
            Window = (t.Window ?? WindowStyle.Default) with { TitleBarText = c },
        }),

        ("CaptionClose", "关闭键悬停", t => t.EffectiveCaptionCloseHover, (t, c) => t with { CaptionCloseHover = c }),
    ];

    private TabPage BuildThemeTab()
    {
        _themeList = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            Font = AppFont.Base,
        };

        _themeList.DrawMode = DrawMode.OwnerDrawFixed;
        _themeList.ItemHeight = Math.Max(35,Font.Height+12);
        _themeList.Height = Theme.BuiltInThemes.Count*_themeList.ItemHeight;
        _themeList.BorderStyle = BorderStyle.None;
        _themeList.DrawItem += (_,e) =>
        {
            if (e.Index < 0 || _themeList.Items[e.Index] is not ThemeItem entry) return;
            var t = entry.Theme;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bg = _themeList.BackColor;
            var fg = _themeList.ForeColor;
            using var clear = new SolidBrush(bg);
            g.FillRectangle(clear,e.Bounds);
            var r = Rectangle.Inflate(e.Bounds,-1,-2);
            if (selected) ArchiveArtwork.Tile(g,r,9,Skin.Blend(bg,t.Accent,.12f));
            int x = r.X+14;
            foreach (var color in new[] {t.Accent,t.Text,t.Back})
            {
                ArchiveArtwork.Tile(g,new Rectangle(x,r.Y+(r.Height-18)/2,18,18),9,color,Skin.Blend(bg,fg,.2f));
                x += 23;
            }
            TextRenderer.DrawText(g,t.Name,e.Font,new Rectangle(x+12,r.Y,Math.Max(1,r.Width-225),r.Height),fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g,selected ? "已选择" : t.BuiltIn ? "内置" : "自定义",e.Font,
                new Rectangle(r.Right-114,r.Top,98,r.Height),Skin.Blend(fg,bg,.25f),TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };

        foreach (var t in ThemeStore.All)
        {
            _themeList.Items.Add(new ThemeItem(t));
        }

        for (var i = 0; i < _themeList.Items.Count; i++)
        {
            if (_themeList.Items[i] is ThemeItem ti &&
                ti.Theme.Id.Equals(_draft.Id, StringComparison.OrdinalIgnoreCase))
            {
                _themeList.SelectedIndex = i;
                break;
            }
        }

        _themeList.SelectedIndexChanged += (_, _) =>
        {
            if (_refreshingList) return;
            if (_themeList.SelectedItem is not ThemeItem ti)
            {
                return;
            }

            _draft = ti.Theme;
            SwitchToExistingTheme(ti.Theme);
        };

        _themeList.DoubleClick += (_, _) => Close();

        RefreshRecent();
        return PageLayout.Tab("主题",
            PageLayout.Heading("最近使用"), _recent,
            PageLayout.Heading("全部主题"), _themeList);
    }

    private sealed class ThemeItem
    {
        public ThemeItem(Theme theme) => Theme = theme;

        public Theme Theme { get; }

        public override string ToString() =>
            Theme.BuiltIn ? $"{Theme.Name}（内置）" : $"{Theme.Name}";
    }

    private TabPage BuildPaletteTab()
    {
        var rows = new List<Control>
        {
            PageLayout.Note("点击色块选择颜色。右侧显示当前颜色值，下方实时预览效果。"),
        };

        var colors = new TableLayoutPanel { ColumnCount = 2, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0,6,0,12) };
        colors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        colors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        rows.Add(colors);
        colors.SuspendLayout();
        for (int i=0;i<Slots.Length;i++)
        {
            var slot=Slots[i];
            var swatch = new ColorSwatch(slot.Get(_draft))
            {
                AccessibleName = slot.Label, Text = slot.Label,
                Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
            swatch.Click += (_,_) => PickColor(slot,swatch);
            _colorButtons[slot.Key] = swatch;
            if (i%2==0) colors.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            colors.Controls.Add(swatch,i%2,i/2);
        }
        colors.ResumeLayout(false);

        var followSystem = new CheckBox
        {
            Text = "从当前 Windows 主题取色（强调色、深/浅色基调）",
            AutoSize = true,
            Checked = _draft.FollowSystemTheme,
        };
        _followSystem = followSystem;

        followSystem.CheckedChanged += (_, _) =>
        {
            _draft = _draft with { FollowSystemTheme = followSystem.Checked };
            if (followSystem.Checked)
            {
                ApplySystemColors();
            }

            RefreshPreview();
        };

        rows.Add(PageLayout.Spacer());
        rows.Add(followSystem);
        rows.Add(PageLayout.Spacer());
        rows.Add(PageLayout.Heading("菜单栏 / 工具栏"));
        rows.Add(PageLayout.Note("菜单栏与工具栏可以单独设置背景色。"));
        rows.Add(UiLayout.ButtonRow(
            FlowDirection.LeftToRight,
            MakeButton("菜单栏跟随窗口", () =>
            {
                _draft = _draft with { MenuBar = null };
                SyncSwatches();
                RefreshPreview();
            }),
            MakeButton("工具栏跟随窗口", () =>
            {
                _draft = _draft with { ToolBar = null };
                SyncSwatches();
                RefreshPreview();
            }),
            MakeButton("边框跟随分隔线色", () =>
            {
                _draft = _draft with { WindowBorder = null };
                SyncSwatches();
                RefreshPreview();
            }),
            MakeButton("标题栏跟随菜单栏", () =>
            {
                _draft = _draft with
                {
                    Window = (_draft.Window ?? WindowStyle.Default) with { TitleBarBack = Color.Empty },
                };
                SyncSwatches();
                RefreshPreview();
            })));

        rows.Add(PageLayout.Spacer());
        rows.Add(PageLayout.Heading("快捷操作"));
        rows.Add(UiLayout.ButtonRow(
            FlowDirection.LeftToRight,
            MakeButton("深色化（整体调暗）", () => ShiftAll(-0.72f)),
            MakeButton("浅色化（整体提亮）", () => ShiftAll(+0.72f)),
            MakeButton("反相强调色", () => InvertAccent())));

        return PageLayout.Tab("配色", rows.ToArray());
    }

    private Button MakeButton(string text, Action onClick)
    {
        var b = new Button { Text = text };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void PickColor((string Key, string Label, Func<Theme, Color> Get, Func<Theme, Color, Theme> Set) slot, Control swatch)
    {
        using var dialog = new ColorDialog
        {
            Color = slot.Get(_draft),
            FullOpen = true,
            AnyColor = true,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _draft = slot.Set(_draft, dialog.Color);
        swatch.BackColor = dialog.Color;

        RefreshPreview();
    }

    private void ApplySystemColors()
    {
        try
        {
            var accent = SystemTheme.AccentColor();
            if (accent is { } a && a != Color.Empty)
            {
                _draft = _draft with { Accent = a, OnAccent = SystemTheme.ReadableOn(a) };
                SyncSwatches();
            }
        }
        catch
        {
            _status.Text = "读取系统主题颜色失败，已保留当前配色。";
        }
    }

    private void ShiftAll(float amount)
    {
        _draft = _draft with
        {
            Back = Shift(_draft.Back, amount),
            Surface = Shift(_draft.Surface, amount),
            Input = Shift(_draft.Input, amount),
            Border = Shift(_draft.Border, amount),
            Text = Shift(_draft.Text, -amount * 0.6f),
            Muted = Shift(_draft.Muted, -amount * 0.4f),
        };

        SyncSwatches();
        RefreshPreview();
    }

    private void InvertAccent()
    {
        var a = _draft.Accent;
        _draft = _draft with { Accent = Color.FromArgb(255 - a.R, 255 - a.G, 255 - a.B) };
        SyncSwatches();
        RefreshPreview();
    }

    private static Color Shift(Color c, float amount)
    {
        static int Clamp(int v) => Math.Clamp(v, 0, 255);
        return Color.FromArgb(
            c.A,
            Clamp((int)Math.Round(c.R + 255 * amount)),
            Clamp((int)Math.Round(c.G + 255 * amount)),
            Clamp((int)Math.Round(c.B + 255 * amount)));
    }

    private void SyncSwatches()
    {
        foreach (var slot in Slots)
        {
            if (!_colorButtons.TryGetValue(slot.Key, out var btn))
            {
                continue;
            }

            var c = slot.Get(_draft);
            btn.BackColor = c;
        }
    }

    private TabPage BuildButtonTab()
    {
        var style = _draft.Button ?? ButtonStyle.Default;

        _cornerRadius = Number("圆角半径", 0, 20, style.CornerRadius,
            v => ChangeButton(b => b with { CornerRadius = v }));

        _borderWidth = Number("边框粗细", 0, 4, style.BorderWidth,
            v => ChangeButton(b => b with { BorderWidth = v }));

        _buttonFill = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _buttonFill.Items.AddRange(["纯色", "渐变", "只描边"]);
        _buttonFill.SelectedIndex = (int)style.Fill;
        _buttonFill.Width = UiMetrics.ComboMinWidth("只描边");
        _buttonFill.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            ChangeButton(b => b with { Fill = (ButtonFill)_buttonFill.SelectedIndex });
            if (_buttonGradient is not null)
            {
                _buttonGradient.Enabled = _buttonFill.SelectedIndex == (int)ButtonFill.Gradient;
            }
        };

        _buttonGradient = new CheckBox
        {
            Text = "使用渐变（仅「渐变」填充时有效）",
            AutoSize = true,
            Checked = style.UseGradient && style.Fill == ButtonFill.Gradient,
            Enabled = style.Fill == ButtonFill.Gradient,
        };
        _buttonGradient.CheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            ChangeButton(b => b with { UseGradient = _buttonGradient.Checked });
        };

        _radiusMode = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _radiusMode.Items.AddRange(["固定像素", "直角（扁平）", "胶囊形"]);
        _radiusMode.SelectedIndex = (int)style.Radius;
        _radiusMode.Width = UiMetrics.ComboMinWidth("直角（扁平）");
        _radiusMode.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            ChangeButton(b => b with { Radius = (RadiusMode)_radiusMode.SelectedIndex });

            if (_cornerRadius is not null)
            {
                _cornerRadius.Enabled = _radiusMode.SelectedIndex == 0;
            }
        };
        _cornerRadius!.Enabled = style.Radius == RadiusMode.Fixed;

        _shadowStyle = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _shadowStyle.Items.AddRange(["无（扁平）", "仅底边", "柔和投影"]);
        _shadowStyle.SelectedIndex = (int)style.Shadow;
        _shadowStyle.Width = UiMetrics.ComboMinWidth("柔和投影");
        _shadowStyle.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            ChangeButton(b => b with { Shadow = (ShadowStyle)_shadowStyle.SelectedIndex });
        };

        _spacing = Number("间距档位", 0, 3, style.Spacing,
            v => ChangeButton(b => b with { Spacing = v }));

        _focusRing = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _focusRing.Items.AddRange(["无", "内描边", "外发光"]);
        _focusRing.SelectedIndex = Math.Clamp(style.FocusRing, 0, 2);
        _focusRing.Width = UiMetrics.ComboMinWidth("内描边");
        _focusRing.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            ChangeButton(b => b with { FocusRing = _focusRing.SelectedIndex });
        };

        var presetFlat = new Button { Text = "套用「扁平化」预设" };
        presetFlat.Click += (_, _) =>
        {
            _draft = _draft with { Button = ButtonStyle.Flat };
            SyncButtonControls();
            RefreshPreview();
        };

        return PageLayout.Tab("按钮",
            PageLayout.Note("主按钮使用强调色，其他按钮使用面板色。"),
            UiLayout.ButtonRow(FlowDirection.LeftToRight, presetFlat),
            PageLayout.Spacer(),
            PageLayout.Heading("形状"),
            PageLayout.Field("圆角形态：", _radiusMode),
            PageLayout.Field("圆角半径：", _cornerRadius),
            PageLayout.Field("边框粗细：", _borderWidth),
            PageLayout.Spacer(),
            PageLayout.Heading("填充"),
            PageLayout.Field("填充方式：", _buttonFill),
            _buttonGradient,
            PageLayout.Spacer(),
            PageLayout.Heading("立体感与留白"),
            PageLayout.Field("阴影：", _shadowStyle),
            PageLayout.Field("间距档位：", _spacing),
            PageLayout.Field("焦点框：", _focusRing),
            PageLayout.Spacer(),
            PageLayout.Note("选择直角并关闭阴影，可获得更简洁的按钮外观。"));
    }

    private bool _syncing;

    private void SyncButtonControls()
    {
        var st = _draft.Button ?? ButtonStyle.Default;

        _syncing = true;

        try
        {
            if (_radiusMode is not null) _radiusMode.SelectedIndex = (int)st.Radius;
            if (_cornerRadius is not null)
            {
                _cornerRadius.Value = Math.Clamp(st.CornerRadius, 0, 20);
                _cornerRadius.Enabled = st.Radius == RadiusMode.Fixed;
            }

            if (_borderWidth is not null) _borderWidth.Value = Math.Clamp(st.BorderWidth, 0, 4);
            if (_buttonFill is not null) _buttonFill.SelectedIndex = (int)st.Fill;
            if (_buttonGradient is not null) _buttonGradient.Checked = st.UseGradient;
            if (_shadowStyle is not null) _shadowStyle.SelectedIndex = (int)st.Shadow;
            if (_spacing is not null) _spacing.Value = Math.Clamp(st.Spacing, 0, 3);
            if (_focusRing is not null) _focusRing.SelectedIndex = Math.Clamp(st.FocusRing, 0, 2);
        if (_backdropKind is not null)
        {
            _backdropKind.SelectedIndex = (int)(_draft.Backdrop ?? BackdropKind.None);
        }

        if (_borderless is not null)
        {
            var w = _draft.Window ?? WindowStyle.Default;
            _borderless.Checked = w.Borderless;
            if (_titleBarHeight is not null)
            {
                _titleBarHeight.Value = Math.Clamp(w.TitleBarHeight > 0 ? w.TitleBarHeight : 40, 24, 80);
                _titleBarHeight.Enabled = w.Borderless;
            }

            if (_cornerRadiusMode is not null)
            {
                _cornerRadiusMode.SelectedIndex = w.CornerRadius > 0 ? 1 : 0;
            }

            if (_windowBorderWidth is not null)
            {
                _windowBorderWidth.Value = Math.Clamp(_draft.WindowBorderWidth, 0, 6);
            }
        }
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ChangeButton(Func<ButtonStyle, ButtonStyle> change)
    {
        if (_syncing)
        {
            return;
        }

        _draft = _draft with { Button = change(_draft.Button ?? ButtonStyle.Default) };
        RefreshPreview();
    }

    private TabPage BuildToolbarTab()
    {
        var style = _draft.Toolbar ?? ToolbarStyle.Default;

        _iconSize = Number("图标边长", 16, 64, style.IconSize,
            v => ChangeToolbar(t => t with { IconSize = v }));

        _toolbarHeight = Number("工具栏高度", 40, 120, style.Height,
            v => ChangeToolbar(t => t with { Height = v }));

        _toolbarShowText = new CheckBox { Text = "在图标下方显示文字", AutoSize = true, Checked = style.ShowText };
        _toolbarShowText.CheckedChanged += (_, _) =>
            ChangeToolbar(t => t with { ShowText = _toolbarShowText.Checked });

        _toolbarShowSeparator = new CheckBox { Text = "显示分组分隔线", AutoSize = true, Checked = style.ShowSeparator };
        _toolbarShowSeparator.CheckedChanged += (_, _) =>
            ChangeToolbar(t => t with { ShowSeparator = _toolbarShowSeparator.Checked });

        _toolbarIconSet = new StudioChoice
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
        };

        foreach (var (value, name) in IconSetRegistry.All)
        {
            _toolbarIconSet.Items.Add(name);

            if (value == style.IconSet)
            {
                _toolbarIconSet.SelectedIndex = _toolbarIconSet.Items.Count - 1;
            }
        }

        if (_toolbarIconSet.SelectedIndex < 0 && _toolbarIconSet.Items.Count > 0)
        {
            _toolbarIconSet.SelectedIndex = 0;
        }

        _toolbarIconSet.SelectedIndexChanged += (_, _) =>
        {
            if (_toolbarIconSet.SelectedIndex < 0)
            {
                return;
            }

            var chosen = IconSetRegistry.All[_toolbarIconSet.SelectedIndex].Value;

            ToolIcons.ClearCache();
            ChangeToolbar(t => t with { IconSet = chosen });
        };

        return PageLayout.Tab("工具栏",
            PageLayout.Note("这些选项统一应用于压缩包浏览器的工具栏。"),
            PageLayout.Spacer(),
            PageLayout.Field("图标风格：", _toolbarIconSet),
            PageLayout.Field("图标边长：", _iconSize),
            PageLayout.Field("工具栏高度：", _toolbarHeight),
            PageLayout.Spacer(),
            _toolbarShowText,
            _toolbarShowSeparator);
    }

    private void ChangeToolbar(Func<ToolbarStyle, ToolbarStyle> change)
    {
        _draft = _draft with { Toolbar = change(_draft.Toolbar ?? ToolbarStyle.Default) };
        RefreshPreview();
    }

    private TabPage BuildWallpaperTab()
    {
        var wp = _draft.Wallpaper ?? new Wallpaper();

        _wallpaperPath = new TextBox { ReadOnly = true, Text = wp.Path, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        var browse = new Button { Text = "浏览..." };
        var clear = new Button { Text = "清除" };

        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Title = "选择壁纸",
                Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件|*.*",
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _wallpaperPath.Text = dialog.FileName;
            _draft = _draft with { Wallpaper = (_draft.Wallpaper ?? new Wallpaper()) with { Path = dialog.FileName } };
            RefreshPreview();
        };

        clear.Click += (_, _) =>
        {
            _wallpaperPath.Text = "";
            _draft = _draft with { Wallpaper = (_draft.Wallpaper ?? new Wallpaper()) with { Path = "" } };
            RefreshPreview();
        };

        _wallpaperMode = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _wallpaperMode.Items.AddRange(["填充（裁剪）", "适应（留边）", "拉伸", "平铺", "居中"]);
        _wallpaperMode.SelectedIndex = (int)wp.Mode;
        _wallpaperMode.Width = UiMetrics.ComboMinWidth("适应（留边）");
        _wallpaperMode.SelectedIndexChanged += (_, _) =>
        {
            _draft = _draft with
            {
                Wallpaper = (_draft.Wallpaper ?? new Wallpaper()) with { Mode = (WallpaperMode)_wallpaperMode.SelectedIndex },
            };
            RefreshPreview();
        };

        _wallpaperOpacity = Slider("壁纸不透明度", wp.Opacity,
            v =>
            {
                _draft = _draft with { Wallpaper = (_draft.Wallpaper ?? new Wallpaper()) with { Opacity = v } };
                RefreshPreview();
            });

        _backdropKind = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _backdropKind.Items.AddRange(
        [
            "无（纯色）",
            "Mica（推荐 · 桌面壁纸质感）",
            "Acrylic（毛玻璃 · 可透见后方）",
            "Mica Alt（更强色调）",
        ]);
        _backdropKind.SelectedIndex = (int)(_draft.Backdrop ?? BackdropKind.None);
        _backdropKind.Width = UiMetrics.ComboMinWidth("Acrylic（毛玻璃 · 可透见后方）");
        _backdropKind.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            var kind = (BackdropKind)_backdropKind.SelectedIndex;
            _draft = _draft with { Backdrop = kind == BackdropKind.None ? null : kind };
            RefreshPreview();
        };

        var win = _draft.Window ?? WindowStyle.Default;

        _borderless = new CheckBox
        {
            Text = "使用自绘标题栏（无边框窗口）",
            AutoSize = true,
            Checked = win.Borderless,
        };

        _borderless.CheckedChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _draft = _draft with
            {
                Window = (_draft.Window ?? WindowStyle.Default) with
                {
                    Borderless = _borderless.Checked,
                },
            };

            if (_titleBarHeight is not null)
            {
                _titleBarHeight.Enabled = _borderless.Checked;
            }

            RefreshPreview();
        };

        _titleBarHeight = Number("标题栏高度", 24, 80, win.TitleBarHeight > 0 ? win.TitleBarHeight : 40,
            v => _draft = _draft with
            {
                Window = (_draft.Window ?? WindowStyle.Default) with { TitleBarHeight = v },
            });
        _titleBarHeight.Enabled = win.Borderless;

        _windowBorderWidth = Number("边框粗细", 0, 6, _draft.WindowBorderWidth,
            v => _draft = _draft with { WindowBorderWidth = v });

        _cornerRadiusMode = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList };
        _cornerRadiusMode.Items.AddRange(["小圆角（系统默认）", "大圆角"]);
        _cornerRadiusMode.SelectedIndex = win.CornerRadius > 0 ? 1 : 0;
        _cornerRadiusMode.Width = UiMetrics.ComboMinWidth("小圆角（系统默认）");
        _cornerRadiusMode.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _draft = _draft with
            {
                Window = (_draft.Window ?? WindowStyle.Default) with
                {
                    CornerRadius = _cornerRadiusMode.SelectedIndex > 0 ? 8 : 0,
                },
            };
        };

        var previewBackdrop = new Button { Text = "在本窗口预览毛玻璃" };
        previewBackdrop.Click += (_, _) =>
        {
            var kind = (BackdropKind)_backdropKind.SelectedIndex;
            WindowChrome.ApplyBackdrop(this, kind);
            _status.Text = kind == BackdropKind.None
                ? "已关闭系统毛玻璃。"
                : $"已套用 {kind}（点「应用」保存到主题）。";
        };

        return PageLayout.Tab("壁纸",
            PageLayout.Heading("系统毛玻璃（Windows 11）"),
            PageLayout.Field("材质：", _backdropKind),
            UiLayout.ButtonRow(FlowDirection.LeftToRight, previewBackdrop),
            PageLayout.Note("系统材质需要 Windows 11 和系统标题栏。"),
            PageLayout.Spacer(),
            PageLayout.Heading("窗口外观"),
            _borderless,
            PageLayout.Field("标题栏高度：", _titleBarHeight),
            PageLayout.Field("窗口圆角：", _cornerRadiusMode),
            PageLayout.Field("边框粗细：", _windowBorderWidth),
            PageLayout.Note("启用自绘后，标题栏将跟随主题配色。"),
            PageLayout.Spacer(),
            PageLayout.Heading("自定义壁纸"),
            PageLayout.Note("壁纸显示在窗口背景上。输入框和列表保留实色背景。"),
            PageLayout.Spacer(),
            PageLayout.Field("图片：", DialogKit.Input(_wallpaperPath), browse, clear),
            PageLayout.Field("铺法：", _wallpaperMode),
            _wallpaperOpacity,
            PageLayout.Spacer(),
            PageLayout.Note("大尺寸壁纸会占用更多内存。"));
    }

    private TabPage BuildOpacityTab()
    {
        _opacity = Slider("背景不透明度", _draft.Opacity, v =>
        {
            _draft = _draft with { Opacity = v };
            RefreshPreview();
        });

        return PageLayout.Tab("透明度",
            PageLayout.Note("调整窗口背景的不透明度，输入框和列表保持清晰。"),
            PageLayout.Spacer(),
            _opacity,
            PageLayout.Spacer(),
            PageLayout.Note("进度指示器保持不透明。"));
    }

    private TabPage BuildAnimationTab()
    {
        _animation = Slider("动画强度", _draft.AnimationLevel * 33, v =>
        {
            _draft = _draft with { AnimationLevel = (int)Math.Round(v / 33.0) };
            RefreshPreview();
        });

        return PageLayout.Tab("动画",
            PageLayout.Note("调整顶部菜单滑动高亮和按钮的悬停过渡。"),
            PageLayout.Spacer(),
            _animation,
            PageLayout.Spacer(),
            PageLayout.Note("设为 0 可关闭滑动和颜色过渡。"));
    }

    private TabPage BuildLayerTab()
    {
        _tint = Slider("色调覆盖强度", _draft.TintStrength, v =>
        {
            _draft = _draft with { TintStrength = v };
            RefreshPreview();
        });

        return PageLayout.Tab("图层",
            PageLayout.Note("调整壁纸上方的色调浓度，提高文字对比度。"),
            PageLayout.Spacer(),
            _tint,
            PageLayout.Spacer(),
            PageLayout.Heading("图层顺序"),
            PageLayout.Note("窗口背景    →    壁纸    →    色调覆盖    →    控件与文字"),
            PageLayout.Spacer(),
            PageLayout.Note("提示：壁纸较花时把「色调覆盖强度」调高，文字会更清楚。"));
    }

    private static readonly Lazy<Task<string[]>> FontNames = new(() => Task.Run(AppFont.ChineseFontFamilies));

    private TabPage BuildFontTab()
    {
        var combo = new StudioChoice { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
        combo.Items.Add(AppFont.Family);
        combo.SelectedIndex = 0;
        combo.Enabled = false;
        async void Populate(object? sender, EventArgs e)
        {
            combo.HandleCreated -= Populate;
            var names = await FontNames.Value;
            if (combo.IsDisposed || IsDisposed || Disposing) return;
            var selected = combo.SelectedItem as string ?? AppFont.Family;
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                combo.Items.AddRange(names.Append(selected).Append(AppFont.DefaultFamily)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
                combo.SelectedIndex = combo.FindStringExact(selected);
                combo.Enabled = true;
            }
            finally { combo.EndUpdate(); }
        }
        combo.HandleCreated += Populate;

        var size = new NumericUpDown
        {
            Minimum = 8,
            Maximum = 20,
            DecimalPlaces = 1,
            Increment = 0.5m,
            Value = (decimal)AppFont.Size,
            Width = UiMetrics.NumberMinWidth(20),
        };

        var applied = new Label { AutoSize = true, ForeColor = SystemColors.GrayText };

        var apply = new Button { Text = "应用字体" };
        apply.Click += (_, _) =>
        {
            var family = combo.SelectedItem as string ?? AppFont.Family;
            var newSize = (float)size.Value;
            AppFont.Reload(family, newSize);
            applied.Text = $"已切换到「{family} {newSize:0.#}pt」。重启 KZip 后所有窗口生效。";
        };

        var reset = new Button { Text = "恢复默认" };
        reset.Click += (_, _) =>
        {
            AppFont.Reload(AppFont.DefaultFamily, AppFont.DefaultSize);
            int i=combo.FindStringExact(AppFont.DefaultFamily);
            combo.SelectedIndex=i>=0 ? i : combo.Items.Add(AppFont.DefaultFamily);
            size.Value = (decimal)AppFont.DefaultSize;
            applied.Text = "已恢复默认字体。重启 KZip 后生效。";
        };

        return PageLayout.Tab("字体",
            PageLayout.Note("选择字体和字号后，重启 KZip 使设置在所有窗口生效。"),
            PageLayout.Spacer(),
            PageLayout.Field("字体：", combo),
            PageLayout.Field("字号：", size),
            UiLayout.ButtonRow(FlowDirection.LeftToRight, apply, reset),
            PageLayout.Spacer(),
            applied,
            PageLayout.Spacer(),
            PageLayout.Note("列表仅显示本机可用的中文字体。"));
    }

    private NumericUpDown Number(string label, int min, int max, int value, Action<int> onChange)
    {
        var n = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Width = UiMetrics.NumberMinWidth(max),
        };

        n.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            onChange((int)n.Value);
        };
        return n;
    }

    private Control Slider(string label, int value, Action<int> onChange)
    {
        var bar = new StudioSlider
        {
            AccessibleName=label, Value=Math.Clamp(value,0,100), Dock=DockStyle.Fill
        };

        var readout = new Label { AutoSize = true, Text = bar.Value + "%", Anchor = AnchorStyles.Left };

        bar.ValueChanged += (_, _) =>
        {
            readout.Text = bar.Value + "%";
            onChange(bar.Value);
        };

        var row = new TableLayoutPanel
        {
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, UiMetrics.Gap),
        };
        row.ColumnStyles.Clear();
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,78));
        row.RowStyles.Clear();
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        row.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        row.Controls.Add(bar, 1, 0);
        row.Controls.Add(readout, 2, 0);

        return row;
    }

    private void RefreshPreview()
    {
        if (_preview is null || _preview.IsDisposed)
        {
            return;
        }

        try
        {
            _preview.ApplyTheme(_draft);
        }
        catch (Exception ex)
        {
            _status.Text = "预览失败：" + ex.Message;
        }
    }

    private string? SaveSelection(string id)
    {
        var old = _settings.Theme;
        var previous = _settings.RecentThemes;
        _settings.SelectTheme(id);
        var result = SettingsStore.Save(_settings);
        if (result != null)
        {
            _settings.Theme = old;
            _settings.RecentThemes = previous;
        }
        else RefreshRecent();
        return result;
    }

    private void SwitchToExistingTheme(Theme theme)
    {
        try
        {
            var saveErr = SaveSelection(theme.Id);

            if (saveErr is not null)
            {
                _draft=Theme.Parse(_settings.Theme);
                RefreshList();
                _status.Text = "切换失败：" + saveErr;
                return;
            }

            if (Owner is MainForm main)
            {
                main.ReloadThemeForTest();
            }

            _status.Text = $"已切换到「{theme.Name}」，立即生效。";
            Chosen = theme.Id;
            ReloadEditors();
        }
        catch (Exception ex)
        {
            _status.Text = "切换失败：" + ex.Message;
        }
    }

    private void ApplyDraft()
    {
        try
        {
            var theme = _draft;
            if (theme.BuiltIn && ThemeStore.All.Any(t => t == theme))
            {
                SwitchToExistingTheme(theme);
                return;
            }

            if (theme.BuiltIn)
            {
                var baseName = string.IsNullOrWhiteSpace(theme.Name) ? theme.Id : theme.Name;
                var newName = baseName + "（自定义）";
                var id = newName;
                var n = 2;

                while (ThemeStore.All.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                {
                    id = $"{newName}{n++}";
                }

                theme = theme with { Id = id, Name = id, BuiltIn = false };
            }

            string path;

            try
            {
                path = ThemeStore.Save(theme);
            }
            catch (Exception saveEx) when (saveEx is IOException or UnauthorizedAccessException)
            {
                var altBase = "应用副本";
                var altId = altBase;
                var k = 2;

                while (ThemeStore.All.Any(t => t.Id.Equals(altId, StringComparison.OrdinalIgnoreCase)))
                {
                    altId = $"{altBase}{k++}";
                }

                theme = theme with { Id = altId, Name = altId, BuiltIn = false };
                path = ThemeStore.Save(theme);
            }

            ThemeStore.Reload();
            var persisted = ThemeStore.All.FirstOrDefault(t => t.Id.Equals(theme.Id, StringComparison.OrdinalIgnoreCase));

            if (persisted is null)
            {
                _status.Text = "保存后未能读回主题，请检查配置目录权限。";
                return;
            }

            _draft = persisted;
            Chosen = persisted.Id;

            RefreshList();
            if (SaveSelection(persisted.Id) is string error)
            {
                _status.Text = "主题已保存，应用失败。" + error;
                return;
            }
            _settings.Theme = persisted.Id;
            SkinHooks.Attach(this,persisted);
            RefreshPreview();

            if (Owner is MainForm main)
            {
                main.ReloadThemeForTest();
            }

            _status.Text = $"已应用到「{persisted.Name}」，已保存到 {Path.GetFileName(path)}。";
            SyncSwatches();
        }
        catch (Exception ex)
        {
            _status.Text = "应用失败：" + ex.Message;
        }
    }

    private bool _refreshingList;

    private void RefreshList()
    {
        if (_themeList == null) return;
        _refreshingList = true;
        _themeList.BeginUpdate();
        try
        {
            _themeList.Items.Clear();
            foreach (var theme in ThemeStore.All)
            {
                var i = _themeList.Items.Add(new ThemeItem(theme));
                if (theme.Id == _draft.Id) _themeList.SelectedIndex = i;
            }
        }
        finally { _themeList.EndUpdate(); _refreshingList = false; }
    }

    private void SaveAs()
    {
        var name = PromptForm.Ask(this, "保存主题", "给这个主题起个名字：", password: false);
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        if (ThemeStore.All.Any(t => t.Id.Equals(name.Trim(),StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "该名称已存在，请使用其他名称。";
            return;
        }
        _draft = _draft with { Id = name.Trim(), Name = name.Trim(), BuiltIn = false };
        ApplyDraft();
    }

    private void ImportTheme()
    {
        using var dialog = new OpenFileDialog { Title = "导入主题", Filter = "KZip 主题|*.json|所有文件|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var theme = ThemeStore.Import(dialog.FileName, out var error);
        if (theme is null)
        {
            AppNotice.Show(this, error ?? "导入失败。", "KZip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _draft = theme;
        RefreshList();
        ReloadEditors();
        _status.Text = $"已导入「{theme.Name}」。";
    }
}
