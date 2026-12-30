using System;
using System.Collections.Generic;
using Els.Game.Data;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ESC で開閉する、画面中央のオプションウインドウ（音量とキー設定）。開閉は <see cref="OpenChanged"/> で伝え、ゲームの一時停止は受け取った側が行う。
/// </summary>
/// <remarks>一時停止中も操作できるよう常に動く。ボタンもスライダーもフォーカスを取らず、キー入力は割り当ての変更にだけ使う。</remarks>
[GlobalClass]
public partial class OptionsHud : CanvasLayer
{
    /// <summary>他のどのHUDよりも手前に出す。</summary>
    private const int FrontLayer = 50;

    private const float PanelWidth = 640f;
    private const float KeyTitleWidth = 104f;
    private const float KeyLabelWidth = 96f;
    private const int FontSize = 15;
    private const string IdleHint = "「変更」を押してから、割り当てたいキーを押してください。";

    private static readonly StringName ToggleAction = "toggle_options";
    private static readonly StringName MuteAction = "toggle_mute";
    private static readonly Color HeadingColor = new("8fd0ff");
    private static readonly Color HighlightColor = new("ffd166");
    private static readonly Color HintColor = new("b8c4d4");

    private readonly Dictionary<StringName, (Label Key, Button Change)> _keyRows = [];
    private KeyBindings _bindings = null!;
    private HSlider _bgmSlider = null!;
    private HSlider _seSlider = null!;
    private Button _muteButton = null!;
    private Label _keyHeading = null!;
    private Label _hint = null!;

    /// <summary>新しいキーの入力を待っている操作。待っていなければ null。</summary>
    private StringName? _waitingAction;

    /// <summary>ウインドウが開いた（true）・閉じた（false）。</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>BGMの音量（0〜1）が操作された。</summary>
    public event Action<float>? BgmVolumeChanged;

    /// <summary>効果音の音量（0〜1）が操作された。</summary>
    public event Action<float>? SeVolumeChanged;

    public event Action? MuteToggled;

    public override void _Ready()
    {
        Layer = FrontLayer;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        // 背景の幕は、奥のHUDへマウス操作が抜けるのも防ぐ。
        var overlay = new ColorRect { Name = "Overlay", Color = new Color(0.01f, 0.02f, 0.05f, 0.6f) };
        AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer { Name = "Center" };
        overlay.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(PanelWidth, 0f) };
        panel.AddThemeStyleboxOverride("panel", CreateWindowStyle());
        center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        panel.AddChild(rows);

        AddLabel(rows, "オプション", 24).HorizontalAlignment = HorizontalAlignment.Center;
        BuildAudioSection(rows);
        rows.AddChild(new HSeparator());
        BuildKeySection(rows);
        rows.AddChild(new HSeparator());

        var footer = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        rows.AddChild(footer);
        AddButton(footer, "閉じる (ESC)", () => SetOpen(false)).CustomMinimumSize = new Vector2(180f, 36f);
    }

    /// <summary>キー設定と、今の音量（0〜1）・ミュートの状態を画面へ反映する。</summary>
    public void Setup(KeyBindings bindings, float bgmVolume, float seVolume, bool muted)
    {
        _bindings = bindings;
        _bindings.Changed += RefreshKeys;
        _bgmSlider.Value = bgmVolume * 100f;
        _seSlider.Value = seVolume * 100f;
        SetMuted(muted);
        RefreshKeys();
    }

    /// <summary>キーなど、このウインドウの外で切り替わったミュートの状態を合わせる。</summary>
    public void SetMuted(bool muted)
    {
        _muteButton.SetPressedNoSignal(muted);
        _muteButton.Text = $"ミュート (M) : {(muted ? "ON" : "OFF")}";
    }

    /// <summary>GUIや他の処理より先に受け取り、キー入力待ちの間はどのキーも割り当てにだけ使う。</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (_waitingAction is { } action)
        {
            CaptureKey(action, key);
        }
        else if (key.IsActionPressed(ToggleAction))
        {
            SetOpen(!Visible);
        }
        else if (Visible && key.IsActionPressed(MuteAction))
        {
            // 閉じている間の M は、ゲーム側が受け付ける。
            MuteToggled?.Invoke();
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    private void SetOpen(bool open)
    {
        if (Visible == open)
        {
            return;
        }

        StopWaiting(IdleHint);
        Visible = open;
        OpenChanged?.Invoke(open);
    }

    private void CaptureKey(StringName action, InputEventKey key)
    {
        if (key.IsActionPressed(ToggleAction))
        {
            StopWaiting("キーの変更をキャンセルしました。");
            return;
        }

        // 物理キーの分からない入力（IMEなど）は無視して、待ち続ける。
        var pressed = key.PhysicalKeycode;
        if (pressed == Key.None)
        {
            return;
        }

        if (_bindings.TryRebind(action, pressed))
        {
            StopWaiting(IdleHint);
        }
        else
        {
            _hint.Text = $"[{KeyBindings.GetKeyLabel(pressed)}] は別の機能で使用中です。他のキーを押してください（ESC でキャンセル）。";
        }
    }

    private void StartWaiting(StringName action)
    {
        _waitingAction = action;
        _hint.Text = "新しいキーを押してください（ESC でキャンセル）。";
        _hint.Modulate = HighlightColor;
        RefreshKeys();
    }

    private void StopWaiting(string hint)
    {
        _waitingAction = null;
        _hint.Text = hint;
        _hint.Modulate = HintColor;
        RefreshKeys();
    }

    private void RefreshKeys()
    {
        _keyHeading.Text = $"操作設定（{_bindings.SchemeName}）";
        foreach (var (action, row) in _keyRows)
        {
            var waiting = action == _waitingAction;
            row.Key.Text = waiting ? "入力待ち…" : _bindings.GetLabel(action);
            row.Key.Modulate = waiting ? HighlightColor : Colors.White;
            row.Change.Disabled = waiting;
        }
    }

    private void BuildAudioSection(Control parent)
    {
        AddLabel(parent, "オーディオ設定", 17).Modulate = HeadingColor;
        _bgmSlider = AddVolumeRow(parent, "BGM 音量", volume => BgmVolumeChanged?.Invoke(volume));
        _seSlider = AddVolumeRow(parent, "SE 音量", volume => SeVolumeChanged?.Invoke(volume));
        _muteButton = AddButton(parent, string.Empty, () => MuteToggled?.Invoke());
        _muteButton.ToggleMode = true;
        _muteButton.CustomMinimumSize = new Vector2(180f, 0f);
        _muteButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _muteButton.AddThemeColorOverride("font_pressed_color", HighlightColor);
        _muteButton.AddThemeColorOverride("font_hover_pressed_color", HighlightColor);
    }

    private void BuildKeySection(Control parent)
    {
        _keyHeading = AddLabel(parent, "操作設定", 17);
        _keyHeading.Modulate = HeadingColor;
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 32);
        grid.AddThemeConstantOverride("v_separation", 6);
        parent.AddChild(grid);
        foreach (var (action, title) in KeyBindings.Actions)
        {
            var row = new HBoxContainer { Name = action.ToString(), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            grid.AddChild(row);
            AddLabel(row, title, FontSize).CustomMinimumSize = new Vector2(KeyTitleWidth, 0f);
            var key = AddLabel(row, string.Empty, FontSize);
            key.CustomMinimumSize = new Vector2(KeyLabelWidth, 0f);
            key.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            key.HorizontalAlignment = HorizontalAlignment.Center;
            _keyRows[action] = (key, AddButton(row, "変更", () => StartWaiting(action)));
        }

        var footer = new HBoxContainer();
        parent.AddChild(footer);
        _hint = AddLabel(footer, IdleHint, 13);
        _hint.Modulate = HintColor;
        _hint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        AddButton(footer, "初期設定に戻す", () =>
        {
            _bindings.ResetToDefaults();
            StopWaiting("初期設定に戻しました。");
        });
    }

    /// <summary>「見出し スライダー 現在%」の行。</summary>
    private static HSlider AddVolumeRow(Control parent, string title, Action<float> changed)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);
        AddLabel(row, title, FontSize).CustomMinimumSize = new Vector2(80f, 0f);
        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 100,
            Step = 1,
            Value = 100,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        row.AddChild(slider);
        var percent = AddLabel(row, "100%", FontSize);
        percent.CustomMinimumSize = new Vector2(52f, 0f);
        percent.HorizontalAlignment = HorizontalAlignment.Right;
        slider.ValueChanged += value =>
        {
            percent.Text = $"{value:0}%";
            changed((float)value / 100f);
        };
        return slider;
    }

    private static Label AddLabel(Control parent, string text, int fontSize)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        parent.AddChild(label);
        return label;
    }

    private static Button AddButton(Control parent, string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", FontSize);

        // 既定のボタンは濃いパネルに溶け込むので、明るい地と枠で押せる場所を示す。
        button.AddThemeStyleboxOverride("normal", CreateButtonStyle(0.16f));
        button.AddThemeStyleboxOverride("hover", CreateButtonStyle(0.3f));
        button.AddThemeStyleboxOverride("pressed", CreateButtonStyle(0.42f));
        button.AddThemeStyleboxOverride("disabled", CreateButtonStyle(0.06f));
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    private static StyleBoxFlat CreateButtonStyle(float strength)
    {
        var accent = new Color(0.45f, 0.62f, 0.85f);
        var style = new StyleBoxFlat
        {
            BgColor = accent with { A = strength },
            BorderColor = accent with { A = 0.3f + strength },
            ContentMarginLeft = 12f,
            ContentMarginRight = 12f,
            ContentMarginTop = 3f,
            ContentMarginBottom = 3f,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        return style;
    }

    /// <summary>奥の画面と混ざらないよう、HUDのパネルより濃くして枠を付ける。</summary>
    private static StyleBoxFlat CreateWindowStyle()
    {
        var style = ViewParts.CreatePanelStyle();
        style.BgColor = new Color(0.06f, 0.08f, 0.13f, 0.96f);
        style.BorderColor = new Color(0.45f, 0.62f, 0.85f, 0.8f);
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(10);
        style.SetContentMarginAll(22f);
        return style;
    }
}
