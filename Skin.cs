using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace KZip;

public sealed record Skin
{
    public required string Name { get; init; }

    public required Color Back { get; init; }

    public required Color Text { get; init; }

    public required Color Surface { get; init; }

    public required Color Input { get; init; }

    public required Color Accent { get; init; }

    public required Color OnAccent { get; init; }

    public required Color Muted { get; init; }

    public required Color Danger { get; init; }

    public required Color Success { get; init; }

    public required Color Border { get; init; }

    public Color? WindowBorder { get; init; }

    public Color? CaptionCloseHover { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Color EffectiveCaptionCloseHover => CaptionCloseHover ?? Color.FromArgb(232, 17, 35);

    public int WindowBorderWidth { get; init; } = 1;

    [System.Text.Json.Serialization.JsonIgnore]
    public Color EffectiveWindowBorder => WindowBorder ?? Border;

    public Color? MenuBar { get; init; }

    public Color? ToolBar { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Color EffectiveMenuBar => MenuBar ?? Back;

    [System.Text.Json.Serialization.JsonIgnore]
    public Color EffectiveToolBar => ToolBar ?? Back;

    public ButtonStyle? Button { get; init; }

    public ToolbarStyle? Toolbar { get; init; }

    public Wallpaper? Wallpaper { get; init; }

    public static Color Blend(Color a, Color b, float t) => ArchiveArtwork.Blend(a,b,t);

    public string Id => Name;

    public static Skin Parse(string? id) =>
        BuiltIn.FirstOrDefault(s => s.Name.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? BuiltIn[0];

    public static IReadOnlyList<Skin> BuiltIn { get; } = new[]
    {
        new Skin
        {
            Name = "Default",
            Back = SystemColors.Control,
            Text = SystemColors.ControlText,
            Surface = SystemColors.Window,
            Input = SystemColors.Window,
            Accent = Color.FromArgb(15, 108, 189),
            OnAccent = Color.White,
            Muted = SystemColors.GrayText,
            Danger = Color.Firebrick,
            Success = Color.DarkGreen,
            Border = SystemColors.ActiveBorder,
        },
        new Skin
        {
            Name = "Dark",
            Back = Color.FromArgb(22, 27, 43),
            Text = Color.FromArgb(238, 238, 242),
            Surface = Color.FromArgb(31, 38, 58),
            Input = Color.FromArgb(36, 45, 68),
            Accent = Color.FromArgb(132, 153, 255),
            OnAccent = Color.FromArgb(16,23,49),
            Muted = Color.FromArgb(164, 177, 203),
            Danger = Color.FromArgb(241, 112, 112),
            Success = Color.FromArgb(106, 189, 106),
            Border = Color.FromArgb(50, 62, 86),
        },
        new Skin
        {
            Name = "LightGray",
            Back = Color.FromArgb(245, 245, 247),
            Text = SystemColors.ControlText,
            Surface = Color.FromArgb(252, 252, 253),
            Input = Color.White,
            Accent = Color.FromArgb(90, 100, 112),
            OnAccent = Color.White,
            Muted = Color.FromArgb(120, 120, 126),
            Danger = Color.Firebrick,
            Success = Color.DarkGreen,
            Border = Color.FromArgb(214, 214, 218),
        },

        new Skin
        {
            Name = "Paper",
            Back = Color.FromArgb(243, 241, 234),
            Text = Color.FromArgb(56, 52, 45),
            Surface = Color.FromArgb(250, 248, 243),
            Input = Color.FromArgb(253, 252, 248),
            Accent = Color.FromArgb(122, 106, 74),
            OnAccent = Color.FromArgb(250, 248, 243),
            Muted = Color.FromArgb(128, 120, 106),
            Danger = Color.FromArgb(160, 74, 60),
            Success = Color.FromArgb(94, 122, 74),
            Border = Color.FromArgb(219, 214, 202),
        },
    };
}

public static class SkinApplier
{
    public static void Apply(Control root, Skin skin)
    {
        root.BackColor = skin.Back;
        root.ForeColor = skin.Text;

        foreach (Control child in root.Controls)
        {
            Paint(child, skin);
            Apply(child, skin);
        }
    }

    private static void Paint(Control control, Skin skin)
    {
        if (SkinExclusions.IsExcluded(control)) return;

        switch (control)
        {
            case Button button:

                var primary = button.DialogResult == DialogResult.OK
                              || button.Text is "确定" or "开始" or "开始修复" or "开始恢复" or "保存";
                button.BackColor = primary ? skin.Accent : skin.Surface;
                button.ForeColor = primary ? skin.OnAccent : skin.Text;
                button.FlatStyle = FlatStyle.Flat;
                break;

            case TextBoxBase:
            case ComboBox:
            case NumericUpDown:
                control.BackColor = skin.Input;
                control.ForeColor = skin.Text;
                break;

            case ListView:
            case TreeView:
                control.BackColor = skin.Surface;
                control.ForeColor = skin.Text;
                break;

            case Label label:

                label.ForeColor = label.ForeColor == SystemColors.GrayText ? skin.Muted : skin.Text;
                break;

            case CheckBox or RadioButton:
                control.ForeColor = skin.Text;
                break;

            case GroupBox:
                control.ForeColor = skin.Text;
                break;

            case Panel or TableLayoutPanel or FlowLayoutPanel or SplitContainer:
                control.BackColor = skin.Back;
                break;

            case ProgressBar:
                control.BackColor = skin.Surface;
                control.ForeColor = skin.Accent;
                break;
        }
    }
}
