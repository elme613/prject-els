using System;
using Els.Game.View;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトル・拠点・カード選択・リザルトで揃える、文字とボタンと枠の見た目。</summary>
internal static class MenuUi
{
    public static readonly Color Gold = new("ffd166");
    public static readonly Color Sky = new("8fd0ff");
    public static readonly Color Hint = new("b8c4d4");
    public static readonly Color Good = new("8fe07a");
    public static readonly Color Warning = new("ff8a7a");

    private static readonly Color OutlineColor = new(0.02f, 0.03f, 0.07f, 0.85f);

    /// <param name="outline">背景に埋もれないよう付ける、縁取りの太さ。パネルの上では 0 でよい。</param>
    public static Label AddLabel(Control parent, string text, int size, Color? color = null, int outline = 0)
    {
        var label = OptionsHud.AddLabel(parent, text, size);
        label.AddThemeColorOverride("font_color", color ?? Colors.White);
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (outline > 0)
        {
            label.AddThemeConstantOverride("outline_size", outline);
            label.AddThemeColorOverride("font_outline_color", OutlineColor);
        }

        return label;
    }

    /// <summary>幅に合わせて折り返す説明文。</summary>
    public static Label AddParagraph(Control parent, string text, int size, Color? color = null)
    {
        var label = AddLabel(parent, text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return label;
    }

    /// <summary>目立たせたい操作に使う、色の付いた大きなボタン。</summary>
    public static Button AddButton(Control parent, string text, int size, Vector2 minimumSize, Color accent, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = minimumSize };
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", Colors.White);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
        button.AddThemeColorOverride("font_disabled_color", new Color(1f, 1f, 1f, 0.38f));
        button.AddThemeConstantOverride("outline_size", 5);
        button.AddThemeColorOverride("font_outline_color", accent.Darkened(0.72f) with { A = 0.8f });
        button.AddThemeStyleboxOverride("normal", CreateStyle(accent.Darkened(0.42f) with { A = 0.92f }, accent, 2, 10));
        button.AddThemeStyleboxOverride("hover", CreateStyle(accent.Darkened(0.2f) with { A = 0.96f }, accent.Lightened(0.5f), 2, 10));
        button.AddThemeStyleboxOverride("pressed", CreateStyle(accent.Darkened(0.55f), accent, 2, 10));
        button.AddThemeStyleboxOverride("disabled", CreateStyle(new Color(0.16f, 0.18f, 0.24f, 0.8f), new Color(0.4f, 0.45f, 0.55f, 0.4f), 2, 10));
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    /// <summary>押し込まれている間、色が付くボタン。タブや武器の選択に使う。</summary>
    public static Button AddToggle(Control parent, string text, int size, Vector2 minimumSize, Action pressed)
    {
        var accent = new Color("4a90d9");
        var button = AddButton(parent, text, size, minimumSize, accent, pressed);
        button.ToggleMode = true;
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.AddThemeColorOverride("font_color", new Color("a9b8cc"));
        button.AddThemeColorOverride("font_pressed_color", Gold);
        button.AddThemeColorOverride("font_hover_pressed_color", Gold);
        button.AddThemeStyleboxOverride("normal", CreateStyle(new Color(0.1f, 0.13f, 0.2f, 0.85f), accent with { A = 0.35f }, 1, 8));
        button.AddThemeStyleboxOverride("hover", CreateStyle(accent with { A = 0.35f }, accent with { A = 0.8f }, 1, 8));
        foreach (var state in (ReadOnlySpan<string>)["pressed", "hover_pressed"])
        {
            button.AddThemeStyleboxOverride(state, CreateStyle(accent.Darkened(0.5f) with { A = 0.95f }, Gold, 2, 8));
        }

        return button;
    }

    public static StyleBoxFlat CreateStyle(Color background, Color border, int borderWidth, int radius, float margin = 10f)
    {
        var style = new StyleBoxFlat { BgColor = background, BorderColor = border };
        style.SetBorderWidthAll(borderWidth);
        style.SetCornerRadiusAll(radius);
        style.SetContentMarginAll(margin);
        return style;
    }

    /// <summary>一段明るい地の、角丸の枠。中身は縦に並べる。</summary>
    public static VBoxContainer AddCard(Control parent, int separation = 6)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", CreateStyle(new Color(0.13f, 0.17f, 0.26f, 0.75f), new Color(0.45f, 0.62f, 0.85f, 0.28f), 1, 8, 12f));
        parent.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", separation);
        panel.AddChild(rows);
        return rows;
    }

    public static HBoxContainer AddRow(Control parent, int separation = 8)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", separation);
        parent.AddChild(row);
        return row;
    }

    /// <summary>画面全体を覆う幕の中央に、中身を縦に並べる入れ物を置く。</summary>
    public static (ColorRect Shade, VBoxContainer Rows) AddCenteredOverlay(CanvasLayer layer, float alpha)
    {
        var shade = new ColorRect { Name = "Shade", Color = new Color(0.02f, 0.03f, 0.07f, alpha) };
        layer.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer { Name = "Center", MouseFilter = Control.MouseFilterEnum.Ignore };
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var rows = new VBoxContainer { Name = "Rows", MouseFilter = Control.MouseFilterEnum.Ignore };
        center.AddChild(rows);
        return (shade, rows);
    }

    public static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            // 解放はフレームの終わりなので、新しい中身と並んで見えないよう先に外す。
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
