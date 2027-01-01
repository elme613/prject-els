using Godot;

namespace Els.Game.View;

/// <summary>
/// 子ごと、常に画面の正面を向く入れ物。複数の板や文字で組んだゲージを、左右の位置関係を保ったままカメラへ向けるときに使う
/// （マテリアル側のビルボードでは、板が1枚ずつ自分の中心で回ってずれる）。+Z が手前、+X が画面右になる。
/// </summary>
public partial class CameraFacing3D : Node3D
{
    /// <summary>カメラは他のノードの更新の中で動くので、必ずその後に向きを合わせて、1フレームの遅れを出さない。</summary>
    private const int AfterCamera = 1000;

    public CameraFacing3D() => ProcessPriority = AfterCamera;

    public override void _Process(double delta)
    {
        // カメラのない間（切り替えの途中など）は、直前の向きのまま待つ。
        if (IsVisibleInTree() && GetViewport()?.GetCamera3D() is { } camera)
        {
            GlobalBasis = camera.GlobalBasis.Orthonormalized();
        }
    }
}
