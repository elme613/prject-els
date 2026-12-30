using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>デバッグ表示（左上）と操作ガイド（右上）。F2 でまとめて表示を切り替える。</summary>
[GlobalClass]
public partial class DebugHud : CanvasLayer
{
    private const string Guide =
        "←→ : 移動    ←←・→→ : ダッシュ(地上/空中)\n" +
        "↑・C・Space : ジャンプ(押しっぱなしで連続)    ↓ : 急降下(上昇が緩んでから・空中攻撃中は出したままいつでも)・足場降り\n" +
        "地上 : ZZZZ(2,3段目は逆キーでキャンセル) / ZZX(打ち上げ) / XXX / XXZ(打ち上げ) / →→Z・→→X\n" +
        "空中(着地まで判定が続く) : Z・X    空中ダッシュ中 : ZZZ(浮き→吹き飛ばし) / XX(2段目で急降下)\n" +
        "ヒット後 →→ : ダッシュキャンセル    ZZX・XXZ・→→X ヒット後 ジャンプ : 追撃\n" +
        "スキル(通常攻撃をいつでもキャンセル) : A 突進(SA) / S 打ち上げ / D 急降下(空中可) / F 2連斬り\n" +
        "F1 : 判定表示    F2 : この表示    F3 : 着せ替え    B : 敵AI ON/OFF    R : 全リセット    T : 敵を呼出    M : 音ON/OFF";

    private Label _label = null!;

    public override void _Ready()
    {
        _label = AddPanel(Control.LayoutPreset.TopLeft, 14);

        // 画面下端は戦闘HUDが使うので、操作ガイドは空にあたる右上へ置く。
        AddPanel(Control.LayoutPreset.TopRight, 12).Text = Guide;
    }

    private Label AddPanel(Control.LayoutPreset preset, int fontSize)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", ViewParts.CreatePanelStyle());
        AddChild(panel);

        var label = new Label();
        label.AddThemeFontSizeOverride("font_size", fontSize);
        panel.AddChild(label);

        // 文字を入れた後の大きさに合わせ、基準の辺から内側へ広がるようにする。
        panel.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize, 12);
        panel.GrowHorizontal = preset == Control.LayoutPreset.TopLeft ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        panel.GrowVertical = Control.GrowDirection.End;
        return label;
    }

    /// <param name="target">最寄りの敵。いなければ null。</param>
    public void Render(in FighterState state, FighterSpec spec, FighterState? target, in WorldState world, bool muted)
    {
        if (!Visible)
        {
            return;
        }

        var move = state.ActiveMove == MoveId.None ? null : spec.Moves[state.ActiveMove];
        var moveText = move is null ? "-" : $"{move.Name} ({state.MoveTick}/{move.TotalTicks}F)";
        var targetText = target is { } t
            ? $"{t.Locomotion} / HP {t.Hp} / KD {t.Kd:0}/{spec.KdMax:0}\n    Invincible: {(t.IsInvincible ? $"Yes ({t.InvincibleTimer}F)" : "No")}"
            : "-";
        _label.Text =
            $"Combo: {state.ComboCount} HIT\n" +
            $"Move: {moveText}\n" +
            $"Hitstop: {state.HitstopTimer}F    MP: {state.Mp:0}/{spec.MaxMp:0}\n" +
            $"SuperArmor: {state.IsSuperArmor}    Invincible: {state.InvincibleTimer}F\n" +
            $"SkillFreeze: {world.SkillFreezeTicks}F ({world.SkillFreezeMove})\n" +
            $"Enemy: {targetText}\n\n" +
            $"State: {state.Locomotion} ({state.StateTicks}F)\n" +
            $"S / Y: {state.S:0.00} / {state.Y:0.00}\nVelS / VelY: {state.VelS:0.00} / {state.VelY:0.00}\n" +
            $"Grounded: {state.Grounded}\nDashMomentum: {state.DashMomentum}\nFastFall: {state.IsFastFalling}\n" +
            $"Tick: {state.Tick}\nInput: {state.PrevButtons}\nSound: {(muted ? "OFF" : "ON")}";
    }
}
