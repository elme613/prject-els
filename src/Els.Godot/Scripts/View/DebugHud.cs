using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>デバッグ表示（左上）と操作ガイド（下端）。</summary>
[GlobalClass]
public partial class DebugHud : CanvasLayer
{
    private const string Guide =
        "←→ : 移動    ←←・→→ : ダッシュ(地上/空中)\n" +
        "↑・C・Space : ジャンプ(押しっぱなしで連続)    ↓ : 急降下(上昇が緩んでから・空中攻撃中は出したままいつでも)・足場降り\n" +
        "地上 : ZZZZ(2,3段目は逆キーでキャンセル) / ZZX(打ち上げ) / XXX / XXZ(打ち上げ) / →→Z・→→X\n" +
        "空中(着地まで判定が続く) : Z・X    空中ダッシュ中 : ZZZ(浮き→吹き飛ばし) / XX(2段目で急降下)\n" +
        "ヒット後 →→ : ダッシュキャンセル    ZZX・XXZ・→→X ヒット後 ジャンプ : 追撃\n" +
        "F1 : 判定表示    R : 全リセット    T : カカシ呼出    M : 音ON/OFF";

    private Label _label = null!;

    public override void _Ready()
    {
        _label = AddPanel(Control.LayoutPreset.TopLeft, 14);

        // 操作ガイドは戦闘に重ならないよう、地面の下にあたる画面下端へ置く。
        AddPanel(Control.LayoutPreset.CenterBottom, 13).Text = Guide;
    }

    private Label AddPanel(Control.LayoutPreset preset, int fontSize)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.07f, 0.1f, 0.6f),
            ContentMarginLeft = 12f,
            ContentMarginRight = 12f,
            ContentMarginTop = 8f,
            ContentMarginBottom = 8f,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        });
        AddChild(panel);

        var label = new Label();
        label.AddThemeFontSizeOverride("font_size", fontSize);
        panel.AddChild(label);

        // 文字を入れた後の大きさに合わせ、基準の辺から内側へ広がるようにする。
        panel.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize, 12);
        panel.GrowHorizontal = preset == Control.LayoutPreset.TopLeft ? Control.GrowDirection.End : Control.GrowDirection.Both;
        panel.GrowVertical = preset == Control.LayoutPreset.TopLeft ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        return label;
    }

    /// <param name="target">最寄りのカカシ。いなければ null。</param>
    public void Render(in FighterState state, FighterSpec spec, FighterState? target, bool muted)
    {
        var move = state.ActiveMove == MoveId.None ? null : spec.Moves[state.ActiveMove];
        var moveText = move is null ? "-" : $"{move.Name} ({state.MoveTick}/{move.TotalTicks}F)";
        var targetText = target is { } t
            ? $"{t.Locomotion} / KD {t.Kd:0}/{spec.KdMax:0}\n    Invincible: {(t.IsInvincible ? $"Yes ({t.InvincibleTimer}F)" : "No")}"
            : "-";
        _label.Text =
            $"Combo: {state.ComboCount} HIT\n" +
            $"Move: {moveText}\n" +
            $"Hitstop: {state.HitstopTimer}F    MP: {state.Mp:0}/{spec.MaxMp:0}\n" +
            $"Dummy: {targetText}\n\n" +
            $"State: {state.Locomotion} ({state.StateTicks}F)\n" +
            $"S / Y: {state.S:0.00} / {state.Y:0.00}\nVelS / VelY: {state.VelS:0.00} / {state.VelY:0.00}\n" +
            $"Grounded: {state.Grounded}\nDashMomentum: {state.DashMomentum}\nFastFall: {state.IsFastFalling}\n" +
            $"Tick: {state.Tick}\nInput: {state.PrevButtons}\nSound: {(muted ? "OFF" : "ON")}";
    }
}
