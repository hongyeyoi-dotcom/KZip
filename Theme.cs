using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KZip;

public sealed record Theme
{
    public string Id { get; init; } = "Default";

    public string Name { get; init; } = "默认";

    public Color Back { get; init; } = SystemColors.Control;

    public Color Text { get; init; } = SystemColors.ControlText;

    public Color Surface { get; init; } = SystemColors.Window;

    public Color Input { get; init; } = SystemColors.Window;

    public Color Accent { get; init; } = Color.FromArgb(15, 108, 189);

    public Color OnAccent { get; init; } = Color.White;

    public Color Muted { get; init; } = SystemColors.GrayText;

    public Color Danger { get; init; } = Color.Firebrick;

    public Color Success { get; init; } = Color.DarkGreen;

    public Color Border { get; init; } = SystemColors.ActiveBorder;

    public Color? MenuBar { get; init; }

    public Color? ToolBar { get; init; }

    public WindowStyle? Window { get; init; }

    public Color? WindowBorder { get; init; }

    [JsonIgnore]
    public Color EffectiveWindowBorder => WindowBorder ?? Border;

    [JsonIgnore]
    public Color TitleBarBackColor
    {
        get
        {
            var w = Window;

            if (w is not null && !w.TitleBarBack.IsEmpty && w.TitleBarBack.A > 0)
            {
                return w.TitleBarBack;
            }

            return EffectiveMenuBar;
        }
    }

    [JsonIgnore]
    public Color TitleBarTextColor
    {
        get
        {
            var w = Window;

            if (w is not null && !w.TitleBarText.IsEmpty && w.TitleBarText.A > 0)
            {
                return w.TitleBarText;
            }

            return Text;
        }
    }

    public Color? CaptionCloseHover { get; init; }

    [JsonIgnore]
    public Color EffectiveCaptionCloseHover => CaptionCloseHover ?? Color.FromArgb(232, 17, 35);

    public int WindowBorderWidth { get; init; } = 1;

    public BackdropKind? Backdrop { get; init; }

    [JsonIgnore]
    public Color EffectiveMenuBar => MenuBar ?? Back;

    [JsonIgnore]
    public Color EffectiveToolBar => ToolBar ?? Back;

    public ButtonStyle? Button { get; init; }

    public ToolbarStyle? Toolbar { get; init; }

    public Wallpaper? Wallpaper { get; init; }

    public int Opacity { get; init; } = 100;

    public int AnimationLevel { get; init; }

    public int TintStrength { get; init; }

    public bool FollowSystemTheme { get; init; }

    public bool BuiltIn { get; init; }

    [JsonIgnore]
    public string DisplayName => BuiltIn ? Name : Name + "（自定义）";

    public Skin ToSkin() => new()
    {
        Name = Name,
        Back = Back,
        Text = Text,
        Surface = Surface,
        Input = Input,
        Accent = Accent,
        OnAccent = OnAccent,
        Muted = Muted,
        Danger = Danger,
        Success = Success,
        Border = Border,

        MenuBar = MenuBar,
        ToolBar = ToolBar,
        WindowBorder = WindowBorder,
        WindowBorderWidth = WindowBorderWidth,
        CaptionCloseHover = CaptionCloseHover,

        Button = Button,
        Toolbar = Toolbar,
        Wallpaper = Wallpaper,
    };

    public static Theme FromSkin(Skin skin) => new()
    {
        Id = skin.Name,
        Name = skin.Name,
        Window = skin.Name == "Dark" ? new WindowStyle
        {
            Borderless = true, TitleBarHeight = 44, TitleBarBack = skin.Back,
            TitleBarText = skin.Text, CornerRadius = 11, ShowTitleText = true,
        } : null,
        Back = skin.Back,
        Text = skin.Text,
        Surface = skin.Surface,
        Input = skin.Input,
        Accent = skin.Accent,
        OnAccent = skin.OnAccent,
        Muted = skin.Muted,
        Danger = skin.Danger,
        Success = skin.Success,
        Border = skin.Border,
        MenuBar = skin.MenuBar,
        ToolBar = skin.ToolBar,
        WindowBorder = skin.WindowBorder,
        WindowBorderWidth = skin.WindowBorderWidth,
        CaptionCloseHover = skin.CaptionCloseHover,
        Button = skin.Button ?? (skin.Name=="Dark" ? InkNavy.Button : null),
        Toolbar = skin.Name == "Dark"
            ? new ToolbarStyle { IconSize = 24, Height = 48, IconSet = IconSet.Photo }
            : skin.Toolbar,
        Wallpaper = skin.Wallpaper,
        BuiltIn = true,
    };

    public static Theme InkNavy => new()
    {
        Id = "InkNavy", Name = "靛蓝", BuiltIn = true, AnimationLevel = 1,
        Back = Color.FromArgb(245, 247, 252), Surface = Color.White, Input = Color.White,
        Text = Color.FromArgb(28, 37, 64), Muted = Color.FromArgb(97, 111, 139),
        Accent = Color.FromArgb(65, 83, 210), OnAccent = Color.White,
        Border = Color.FromArgb(221, 227, 240), MenuBar = Color.White, ToolBar = Color.White,
        WindowBorder = Color.FromArgb(210, 218, 236), WindowBorderWidth = 1,
        Danger = Color.FromArgb(199, 53, 73), Success = Color.FromArgb(14, 132, 108),
        Window = new WindowStyle
        {
            Borderless = true, TitleBarHeight = 44, TitleBarBack = Color.White,
            TitleBarText = Color.FromArgb(28, 37, 64), CornerRadius = 11, ShowTitleText = true,
        },
        Button = new ButtonStyle { Radius = RadiusMode.Fixed, CornerRadius = 7, BorderWidth = 1, Spacing = 1, Shadow = ShadowStyle.None },
        Toolbar = new ToolbarStyle { IconSize = 24, Height = 48, IconSet = IconSet.Photo },
    };

    public static Theme ClassicNavy => new()
    {
        Id = "ClassicNavy",
        Name = "墨蓝圆润", AnimationLevel = 1,
        Back = Color.FromArgb(255, 237, 242, 248),
        Text = Color.FromArgb(255, 30, 58, 95),
        Surface = Color.FromArgb(255, 255, 255, 255),
        Input = Color.FromArgb(255, 255, 255, 255),
        Accent = Color.FromArgb(255, 45, 111, 168),
        OnAccent = Color.FromArgb(255, 255, 255, 255),
        Muted = Color.FromArgb(255, 122, 143, 166),
        Danger = Color.FromArgb(255, 217, 85, 85),
        Success = Color.FromArgb(255, 62, 158, 106),
        Border = Color.FromArgb(255, 212, 224, 236),
        MenuBar = Color.FromArgb(255, 247, 250, 252),
        ToolBar = Color.FromArgb(255, 247, 250, 252),
        WindowBorder = Color.FromArgb(255, 200, 214, 228),
        WindowBorderWidth = 1,
        CaptionCloseHover = Color.FromArgb(255, 217, 85, 85),
        BuiltIn = true,
        Window = new WindowStyle
        {
            Borderless = true,
            TitleBarHeight = 44,
            TitleBarBack = Color.FromArgb(255, 247, 250, 252),
            TitleBarText = Color.FromArgb(255, 30, 58, 95),
            CornerRadius = 10,
            ShowTitleText = true,
        },
        Button = new ButtonStyle
        {
            Radius = (RadiusMode)1,
            CornerRadius = 8,
            BorderWidth = 0,
            Spacing = 6,
        },
        Toolbar = new ToolbarStyle
        {
            IconSize = 32,
            ShowText = true,
            ShowSeparator = true,
            Height = 68,
            IconSet = IconSet.Photo,
        },
        Wallpaper = new Wallpaper(),
    };

    public static IReadOnlyList<Theme> BuiltInThemes { get; } =
        new[] { InkNavy }.Concat(ThemeCatalog.Palettes(InkNavy)).ToArray();

    public static Theme Parse(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return BuiltInThemes[0];
        }

        return BuiltInThemes.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
               ?? ThemeStore.All.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
               ?? (id.Equals("Dark",StringComparison.OrdinalIgnoreCase)
                   ? BuiltInThemes.First(t=>t.Id=="KZip.Polar") : BuiltInThemes[0]);
    }
}

internal static class ThemeStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters =
        {
            new ColorJsonConverter(),

            new JsonStringEnumConverter(),
        },
    };

    private static List<Theme>? _cache;

    internal static string ThemeDir => Path.Combine(Paths.ConfigDir, "themes");

    internal static IReadOnlyList<Theme> All
    {
        get
        {
            EnsureLoaded();
            return Theme.BuiltInThemes.Concat(_cache!).ToList();
        }
    }

    internal static IReadOnlyList<Theme> Custom
    {
        get
        {
            EnsureLoaded();
            return _cache!.ToList();
        }
    }

    private static void EnsureLoaded()
    {
        if (_cache is not null)
        {
            return;
        }

        _cache = new List<Theme>();

        try
        {
            if (!Directory.Exists(ThemeDir))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(ThemeDir, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var theme = JsonSerializer.Deserialize<Theme>(json, JsonOptions);
                    if (theme is null || string.IsNullOrWhiteSpace(theme.Id))
                    {
                        continue;
                    }

                    var id = Path.GetFileNameWithoutExtension(file);
                    if (Theme.BuiltInThemes.Any(t => t.Id.Equals(id,StringComparison.OrdinalIgnoreCase))) continue;
                    _cache.Add(theme with { Id = id, BuiltIn = false });
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    internal static string Save(Theme theme)
    {
        EnsureLoaded();
        Directory.CreateDirectory(ThemeDir);

        var id = SanitizeId(theme.Id);
        var path = Path.Combine(ThemeDir, id + ".json");

        var toWrite = theme with { Id = id, BuiltIn = false };
        var json = JsonSerializer.Serialize(toWrite, JsonOptions);

        AtomicOutput.WriteJson(path,json);
        _cache!.RemoveAll(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        _cache.Add(toWrite);

        return path;
    }

    internal static bool Delete(string id)
    {
        EnsureLoaded();

        if (Theme.BuiltInThemes.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var path = Path.Combine(ThemeDir, SanitizeId(id) + ".json");
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            return false;
        }

        _cache!.RemoveAll(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    internal static Theme? Import(string sourcePath, out string? error)
    {
        error = null;

        try
        {
            var theme = JsonSerializer.Deserialize<Theme>(File.ReadAllText(sourcePath), JsonOptions);
            if (theme is null)
            {
                error = "文件内容不是有效的主题。";
                return null;
            }

            var baseId = SanitizeId(
                string.IsNullOrWhiteSpace(theme.Name) ? Path.GetFileNameWithoutExtension(sourcePath) : theme.Name);

            var id = baseId;
            var n = 2;
            while (All.Any(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            {
                id = $"{baseId}-{n++}";
            }

            var saved = theme with { Id = id, BuiltIn = false };
            Save(saved);
            return saved;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    internal static void Reload() => _cache = null;

    private static string SanitizeId(string id)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = id.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var cleaned = new string(chars).Trim();
        return cleaned.Length == 0 ? "theme" : cleaned;
    }

    private sealed class ColorJsonConverter : JsonConverter<Color>
    {
        public override Color Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var s = reader.GetString();
            if (string.IsNullOrWhiteSpace(s))
            {
                return Color.Empty;
            }

            s = s.TrimStart('#');
            if (s.Length == 8)
            {
                var a = Convert.ToInt32(s[..2], 16);
                var r = Convert.ToInt32(s.Substring(2, 2), 16);
                var g = Convert.ToInt32(s.Substring(4, 2), 16);
                var b = Convert.ToInt32(s.Substring(6, 2), 16);
                return Color.FromArgb(a, r, g, b);
            }

            if (s.Length == 6)
            {
                var r = Convert.ToInt32(s[..2], 16);
                var g = Convert.ToInt32(s.Substring(2, 2), 16);
                var b = Convert.ToInt32(s.Substring(4, 2), 16);
                return Color.FromArgb(255, r, g, b);
            }

            return ColorTranslator.FromHtml("#" + s);
        }

        public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options)
            => writer.WriteStringValue($"#{value.A:X2}{value.R:X2}{value.G:X2}{value.B:X2}");
    }
}
