using System;
using System.Collections.Generic;
using Els.Game.Update;
using Els.Game.View;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトル画面のロゴとメニュー。背景は <see cref="Showcase3D"/> が受け持つ。</summary>
public partial class TitleScreen : CanvasLayer
{
    /// <summary>手前の画面が開いていて、キーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; init; }

    /// <summary>メニューの中心の横位置と、ロゴとボタンの大きさ。縦は画面の中央を基準に置く。</summary>
    private const float MenuCenterX = 303f;
    private static readonly Vector2 LogoSize = new(440f, 210f);
    private static readonly Vector2 ButtonSize = new(292f, 50f);

    /// <summary>画面の中央から測った、ロゴの上端と一番上のボタンの高さ、ボタンの間隔。</summary>
    private const float LogoTop = -244f;
    private const float FirstButtonTop = 10f;
    private const float ButtonSpacing = 63f;

    private readonly List<(TitleMenuButton Button, Action Action)> _items = [];

    /// <summary>Enter で決定する項目。キーかマウスで移り、マウスが離れてもそのまま残る。</summary>
    private int _selected;

    public event Action? SoloRequested;
    public event Action? MultiplayerRequested;
    public event Action? OptionsRequested;
    public event Action? QuitRequested;

    public override void _Ready()
    {
        // 文字の載る左側だけ、背景をわずかに暗くする。
        var shadeColor = new Color(0.04f, 0.13f, 0.15f);
        var gradient = new Gradient
        {
            InterpolationMode = Gradient.InterpolationModeEnum.Cubic, Offsets = [0f, 0.5f, 1f],
            Colors = [shadeColor with { A = 0.42f }, shadeColor with { A = 0.24f }, shadeColor with { A = 0f }],
        };
        var shade = new TextureRect
        {
            Name = "Shade", Texture = new GradientTexture2D { Gradient = gradient, Width = 256, Height = 4 }, MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        AddChild(shade);
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        shade.AnchorRight = 0.52f;

        var menu = new Control { Name = "Menu", MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(menu);
        menu.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterLeft);
        menu.AddChild(new TitleLogo { Name = "Logo", Size = LogoSize, Position = new Vector2(MenuCenterX - (LogoSize.X * 0.5f), LogoTop) });
        AddItem(menu, "ソロプレイ", () => SoloRequested?.Invoke());
        AddItem(menu, "マルチプレイ", () => MultiplayerRequested?.Invoke());
        AddItem(menu, "オプション", () => OptionsRequested?.Invoke());
        AddItem(menu, "ゲーム終了", () => QuitRequested?.Invoke());

        var version = new Label { Name = "Version", Text = $"v{AppVersion.Current}", MouseFilter = Control.MouseFilterEnum.Ignore };
        HudStyle.ApplyText(version, 15, HudStyle.Ivory with { A = 0.85f });
        AddChild(version);
        version.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 16);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } || IsBlocked?.Invoke() == true)
        {
            return;
        }

        var step = @event.IsActionPressed("ui_down") ? 1 : @event.IsActionPressed("ui_up") ? -1 : 0;
        if (step != 0)
        {
            GetViewport().SetInputAsHandled();
            Select((_selected + step + _items.Count) % _items.Count);
        }
        else if (@event.IsActionPressed("ui_accept"))
        {
            GetViewport().SetInputAsHandled();
            _items[_selected].Action();
        }
    }

    private void AddItem(Control parent, string text, Action action)
    {
        var index = _items.Count;
        var button = new TitleMenuButton
        {
            Name = $"Item{index + 1}", Text = text, IsSelected = index == _selected, Size = ButtonSize,
            Position = new Vector2(MenuCenterX - (ButtonSize.X * 0.5f), FirstButtonTop + (index * ButtonSpacing)),
        };
        button.Pressed += action;
        button.MouseEntered += () => Select(index);
        parent.AddChild(button);
        _items.Add((button, action));
    }

    private void Select(int index)
    {
        _selected = index;
        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Button.IsSelected = i == index;
        }
    }
}
