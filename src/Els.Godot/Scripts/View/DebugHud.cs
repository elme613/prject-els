using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>画面左上のデバッグ表示。</summary>
[GlobalClass]
public partial class DebugHud : CanvasLayer
{
    private const string Guide =
        "←→ : 移動    ←←・→→ : ダッシュ(地上/空中)\n" +
        "↑・C・Space : ジャンプ    ↓ : 急降下・足場降り\n" +
        "F1 : 当たり判定表示    R : 位置リセット";

    private Label _label = null!;

    public override void _Ready()
    {
        var panel = new PanelContainer { Position = new Vector2(16f, 16f) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.07f, 0.1f, 0.72f),
            ContentMarginLeft = 14f,
            ContentMarginRight = 14f,
            ContentMarginTop = 10f,
            ContentMarginBottom = 10f,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        });
        AddChild(panel);

        _label = new Label();
        _label.AddThemeFontSizeOverride("font_size", 15);
        panel.AddChild(_label);
    }

    public void Render(in FighterState state)
    {
        _label.Text =
            $"State: {state.Locomotion} ({state.StateTicks}F)\n" +
            $"S / Y: {state.S:0.00} / {state.Y:0.00}\n" +
            $"VelS / VelY: {state.VelS:0.00} / {state.VelY:0.00}\n" +
            $"Grounded: {state.Grounded}\n" +
            $"DashMomentum: {state.DashMomentum}\n" +
            $"FastFall: {state.IsFastFalling}\n" +
            $"Tick: {state.Tick}\n" +
            $"Input: {state.PrevButtons}\n\n" +
            Guide;
    }
}
