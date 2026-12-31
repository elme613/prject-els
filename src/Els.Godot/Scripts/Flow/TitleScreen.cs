using System;
using Els.Game.Update;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトル画面のロゴとメニュー。背景は <see cref="Showcase3D"/> が受け持つ。</summary>
public partial class TitleScreen : CanvasLayer
{
    /// <summary>セーブデータがあるか。ボタンの文字を「つづきから」にする。</summary>
    public bool HasSave { get; init; }

    /// <summary>手前の画面が開いていて、キーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; init; }

    public event Action? StartRequested;
    public event Action? OptionsRequested;
    public event Action? QuitRequested;

    public override void _Ready()
    {
        // 文字の載る左側だけ、背景を少し暗くする。
        var gradient = new Gradient { Offsets = [0f, 0.55f, 1f], Colors = [new Color(0.03f, 0.06f, 0.11f, 0.78f), new Color(0.03f, 0.06f, 0.11f, 0.3f), new Color(0.03f, 0.06f, 0.11f, 0f)] };
        var shade = new TextureRect
        {
            Name = "Shade", Texture = new GradientTexture2D { Gradient = gradient, Width = 256, Height = 4 }, MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        AddChild(shade);
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        shade.AnchorRight = 0.7f;

        var rows = new VBoxContainer { Name = "Menu", Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(rows);
        rows.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        (rows.OffsetLeft, rows.OffsetRight) = (92f, 660f);
        rows.AddThemeConstantOverride("separation", 12);

        MenuUi.AddLabel(rows, "森の遺跡ローグライトアクション", 18, MenuUi.Gold, 6);
        var logo = MenuUi.AddLabel(rows, "PROJECT ELS", 84, Colors.White, 18);
        logo.AddThemeColorOverride("font_outline_color", new Color("1d3d66"));
        logo.AddThemeConstantOverride("shadow_offset_y", 6);
        logo.AddThemeConstantOverride("shadow_outline_size", 20);
        logo.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.35f));
        rows.AddChild(new ColorRect { Color = MenuUi.Gold, CustomMinimumSize = new Vector2(120f, 4f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, MouseFilter = Control.MouseFilterEnum.Ignore });
        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 26f), MouseFilter = Control.MouseFilterEnum.Ignore });

        AddMenuButton(rows, HasSave ? "つづきから" : "ゲーム開始", new Color("e08a2e"), () => StartRequested?.Invoke());
        AddMenuButton(rows, "オプション", new Color("4a7fb8"), () => OptionsRequested?.Invoke());
        AddMenuButton(rows, "終了", new Color("5f6b80"), () => QuitRequested?.Invoke());

        var version = MenuUi.AddLabel(rows, $"v{AppVersion.Current}", 13, MenuUi.Hint, 4);
        version.CustomMinimumSize = new Vector2(0f, 40f);
        version.VerticalAlignment = VerticalAlignment.Bottom;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false } && @event.IsActionPressed("ui_accept") && IsBlocked?.Invoke() != true)
        {
            GetViewport().SetInputAsHandled();
            StartRequested?.Invoke();
        }
    }

    private static void AddMenuButton(Control parent, string text, Color accent, Action pressed) =>
        MenuUi.AddButton(parent, text, 24, new Vector2(320f, 58f), accent, pressed).SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
}
