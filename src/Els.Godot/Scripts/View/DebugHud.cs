using System;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>デバッグ表示と、音量などの操作パネル（左上）。F2 で表示を切り替える。</summary>
/// <remarks>戦闘しながら使えるよう、ボタンもスライダーも一切フォーカスを取らない（矢印キーやSpaceがUIに吸われない）。</remarks>
[GlobalClass]
public partial class DebugHud : CanvasLayer
{
    private const int ControlFontSize = 12;

    private Label _label = null!;
    private HSlider _bgmSlider = null!;
    private HSlider _seSlider = null!;
    private Button _muteButton = null!;
    private Button _infiniteButton = null!;

    /// <summary>BGMの音量（0〜1）が操作された。</summary>
    public event Action<float>? BgmVolumeChanged;

    /// <summary>効果音の音量（0〜1）が操作された。</summary>
    public event Action<float>? SeVolumeChanged;

    public event Action? MuteToggled;

    public event Action? CooldownResetRequested;

    public event Action? InfiniteHpMpToggled;

    public override void _Ready()
    {
        var panel = new PanelContainer { Name = "Panel" };
        panel.AddThemeStyleboxOverride("panel", ViewParts.CreatePanelStyle());
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft, Control.LayoutPresetMode.Minsize, 12);

        // 操作部は、行数の変わる文字より上に置いて位置を固定する。
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 5);
        panel.AddChild(rows);

        _bgmSlider = AddVolumeRow(rows, "BGM", volume => BgmVolumeChanged?.Invoke(volume));
        _seSlider = AddVolumeRow(rows, "SE", volume => SeVolumeChanged?.Invoke(volume));

        var buttons = new HBoxContainer();
        rows.AddChild(buttons);
        _muteButton = AddButton(buttons, "ミュート(M)", () => MuteToggled?.Invoke(), toggle: true);
        AddButton(buttons, "CDリセット(F4)", () => CooldownResetRequested?.Invoke(), toggle: false);
        _infiniteButton = AddButton(buttons, "HP/MP無限(F5)", () => InfiniteHpMpToggled?.Invoke(), toggle: true);

        _label = new Label();
        _label.AddThemeFontSizeOverride("font_size", 14);
        rows.AddChild(_label);
    }

    /// <summary>今の音量（0〜1）を、スライダーの初期位置へ反映する。</summary>
    public void Setup(float bgmVolume, float seVolume)
    {
        _bgmSlider.Value = bgmVolume * 100f;
        _seSlider.Value = seVolume * 100f;
    }

    /// <summary>「見出し スライダー 現在%」の行。</summary>
    private static HSlider AddVolumeRow(Control parent, string title, Action<float> changed)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        AddRowLabel(row, title, 34f);
        var slider = new HSlider
        {
            MinValue = 0,
            MaxValue = 100,
            Step = 1,
            Value = 100,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(150f, 0f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        row.AddChild(slider);
        var percent = AddRowLabel(row, "100%", 40f);
        percent.HorizontalAlignment = HorizontalAlignment.Right;
        slider.ValueChanged += value =>
        {
            percent.Text = $"{value:0}%";
            changed((float)value / 100f);
        };
        return slider;
    }

    private static Label AddRowLabel(Control parent, string text, float width)
    {
        var label = new Label { Text = text, CustomMinimumSize = new Vector2(width, 0f) };
        label.AddThemeFontSizeOverride("font_size", ControlFontSize);
        parent.AddChild(label);
        return label;
    }

    /// <param name="toggle">ONの間、押し込まれた見た目にするボタンか。</param>
    private static Button AddButton(Control parent, string text, Action pressed, bool toggle)
    {
        var button = new Button { Text = text, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", ControlFontSize);
        if (toggle)
        {
            // 既定の見た目ではONが分かりにくいので、文字色でも示す。
            var onColor = new Color("ffd166");
            button.AddThemeColorOverride("font_pressed_color", onColor);
            button.AddThemeColorOverride("font_hover_pressed_color", onColor);
        }

        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    /// <param name="target">最寄りの敵。いなければ null。</param>
    /// <param name="infiniteHpMp">プレイヤーのHP・MP無限がONか。</param>
    public void Render(
        in FighterState state, FighterSpec spec, FighterState? target, in WorldState world, bool muted, bool infiniteHpMp)
    {
        if (!Visible)
        {
            return;
        }

        // キーで切り替えた場合も、ボタンの見た目を実際の状態に合わせる。
        _muteButton.SetPressedNoSignal(muted);
        _infiniteButton.SetPressedNoSignal(infiniteHpMp);

        var move = state.ActiveMove == MoveId.None ? null : spec.Moves[state.ActiveMove];
        var moveText = move is null ? "-" : $"{move.Name} ({state.MoveTick}/{move.TotalTicks}F)";
        var targetText = target is { } t
            ? $"{t.Locomotion} / HP {t.Hp} / KD {t.Kd:0}/{spec.KdMax:0}\n    Invincible: {(t.IsInvincible ? $"Yes ({t.InvincibleTimer}F)" : "No")}"
            : "-";
        _label.Text =
            $"Combo: {state.ComboCount} HIT\n" +
            $"Move: {moveText}\n" +
            $"Hitstop: {state.HitstopTimer}F    MP: {state.Mp:0}/{spec.MaxMp:0}\n" +
            $"Infinite HP/MP: {(infiniteHpMp ? "ON" : "OFF")}\n" +
            $"SuperArmor: {state.IsSuperArmor}    Invincible: {state.InvincibleTimer}F\n" +
            $"SkillFreeze: {world.SkillFreezeTicks}F ({world.SkillFreezeMove})\n" +
            $"Enemy: {targetText}\n\n" +
            $"State: {state.Locomotion} ({state.StateTicks}F)\n" +
            $"S / Y: {state.S:0.00} / {state.Y:0.00}\nVelS / VelY: {state.VelS:0.00} / {state.VelY:0.00}\n" +
            $"Grounded: {state.Grounded}\nDashMomentum: {state.DashMomentum}\nFastFall: {state.IsFastFalling}\n" +
            $"Tick: {state.Tick}\nInput: {state.PrevButtons}\nSound: {(muted ? "OFF" : "ON")}";
    }
}
