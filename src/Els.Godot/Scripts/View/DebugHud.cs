using System;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>デバッグ情報と、検証用のスイッチ（右上）。起動時は隠れていて、F12 で表示を切り替える。</summary>
/// <remarks>戦闘しながら使えるよう、ボタンは一切フォーカスを取らない（矢印キーやSpaceがUIに吸われない）。</remarks>
[GlobalClass]
public partial class DebugHud : CanvasLayer
{
    private const int ControlFontSize = 12;

    /// <summary>文字の幅。画面上中央のボスHPバーに重ならない広さにし、長い行は折り返す。</summary>
    private const float TextWidth = 280f;
    private const float CoinPanelHeight = 42f;

    private Label _label = null!;
    private Button _infiniteButton = null!;

    public event Action? CooldownResetRequested;

    public event Action? InfiniteHpMpToggled;

    public override void _Ready()
    {
        Visible = false;
        var panel = new PanelContainer { Name = "Panel" };
        panel.AddThemeStyleboxOverride("panel", ViewParts.CreatePanelStyle());
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 12);

        // 右上の角は、ラン中のコイン表示に空けておく。
        panel.OffsetTop += CoinPanelHeight;
        panel.OffsetBottom += CoinPanelHeight;
        panel.GrowHorizontal = Control.GrowDirection.Begin;

        // 操作部は、行数の変わる文字より上に置いて位置を固定する。
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 5);
        panel.AddChild(rows);

        var buttons = new HBoxContainer();
        rows.AddChild(buttons);
        AddButton(buttons, "CDリセット(F3)", () => CooldownResetRequested?.Invoke(), toggle: false);
        _infiniteButton = AddButton(buttons, "HP/MP無限(F5)", () => InfiniteHpMpToggled?.Invoke(), toggle: true);

        _label = new Label { CustomMinimumSize = new Vector2(TextWidth, 0f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _label.AddThemeFontSizeOverride("font_size", 13);
        rows.AddChild(_label);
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
    public void Render(in FighterState state, FighterSpec spec, FighterState? target, in WorldState world)
    {
        if (!Visible)
        {
            return;
        }

        // キーで切り替えた場合も、ボタンの見た目を実際の状態に合わせる。
        _infiniteButton.SetPressedNoSignal(world.InfiniteHpMp);

        var move = state.ActiveMove == MoveId.None ? null : spec.Moves[state.ActiveMove];
        var moveText = move is null ? "-" : $"{move.Name} ({state.MoveTick}/{move.TotalTicks}F)";
        var targetText = target is { } t
            ? $"{t.Locomotion} / HP {t.Hp} / KD {t.Kd:0}/{spec.KdMax:0}\n    Invincible: {(t.IsInvincible ? $"Yes ({t.InvincibleTimer}F)" : "No")}"
            : "-";
        _label.Text =
            $"Combo: {state.ComboCount} HIT\n" +
            $"Move: {moveText}\n" +
            $"Hitstop: {state.HitstopTimer}F    MP: {state.Mp:0}/{spec.MaxMp:0}\n" +
            $"Infinite HP/MP: {(world.InfiniteHpMp ? "ON" : "OFF")}    Zero CD: {(world.ZeroCooldowns ? "ON" : "OFF")}\n" +
            $"SuperArmor: {state.IsSuperArmor}    Invincible: {state.InvincibleTimer}F\n" +
            $"SkillFreeze: {world.SkillFreezeTicks}F ({world.SkillFreezeMove})\n" +
            $"Enemy: {targetText}\n\n" +
            $"State: {state.Locomotion} ({state.StateTicks}F)\n" +
            $"S / Y: {state.S:0.00} / {state.Y:0.00}\nVelS / VelY: {state.VelS:0.00} / {state.VelY:0.00}\n" +
            $"Grounded: {state.Grounded}\nDashMomentum: {state.DashMomentum}\nFastFall: {state.IsFastFalling}\n" +
            $"Tick: {state.Tick}\nInput: {state.PrevButtons}";
    }
}
