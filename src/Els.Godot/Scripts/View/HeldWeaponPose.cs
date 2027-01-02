using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 技を出していない間の、手に持った武器の向き。位置は手のひらに合わせるので、ここでは向きだけを決める。
/// 体の前傾を除いた座標（-Z が正面、+Y が真上）で表し、体が傾いても床との角度が変わらないようにする。
/// </summary>
/// <param name="Degrees">武器のモデルの -Y（大剣の切っ先・杖の飾り・弓の下端）が向く角度。0 が正面、90 が真上、180 が真後ろ。</param>
/// <param name="Outward">-Y の側を、持つ手の外側へ開く角度。</param>
/// <param name="Twist">武器の長い軸まわりにひねる角度。90 で刃の面が上を向く。</param>
internal readonly record struct HeldWeaponPose(float Degrees, float Outward, float Twist = 0f)
{
    /// <summary>弓は左手、大剣と杖は右手で持つ。</summary>
    public static int GetSide(WeaponKind weapon) => weapon == WeaponKind.Bow ? -1 : 1;

    public static HeldWeaponPose Get(WeaponKind weapon, FighterLocomotionState state) => weapon switch
    {
        WeaponKind.Bow => GetBow(state),
        WeaponKind.Staff => GetStaff(state),
        _ => GetSword(state),
    };

    /// <summary>タイトルと準備エリアのメニューでは、正面からも武器の形が見えるよう外へ開いて持つ。</summary>
    public static HeldWeaponPose GetShowcase(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Bow => new(235f, -10f, 40f),
        WeaponKind.Staff => new(75f, 22f),
        _ => new(212f, 48f),
    };

    /// <summary>刃を体の外側の後ろへ流す片手持ち。速いほど水平に近づける。</summary>
    private static HeldWeaponPose GetSword(FighterLocomotionState state) => state switch
    {
        FighterLocomotionState.Walk => new(200f, 16f),
        FighterLocomotionState.Dash => new(184f, 16f),
        FighterLocomotionState.Jump => new(212f, 22f),
        FighterLocomotionState.DashJump => new(190f, 32f),
        FighterLocomotionState.AirDash => new(180f, 16f),
        FighterLocomotionState.Fall => new(196f, 28f),
        FighterLocomotionState.FastFall => new(160f, 30f),
        FighterLocomotionState.Hitstun => new(200f, 30f),
        FighterLocomotionState.Launch => new(200f, 45f),
        FighterLocomotionState.Down => new(180f, 55f, 90f),
        FighterLocomotionState.Roll => new(195f, 30f),
        _ => new(206f, 16f),
    };

    /// <summary>星の飾りを斜め前の上へ掲げ、面を横のカメラへ向ける。顔を隠さないよう、手が顔の横へ上がる空中では後ろ上へ流す。</summary>
    private static HeldWeaponPose GetStaff(FighterLocomotionState state) => state switch
    {
        FighterLocomotionState.Walk => new(30f, 12f, 90f),
        FighterLocomotionState.Dash => new(22f, 12f, 90f),
        FighterLocomotionState.Jump => new(130f, 24f, 90f),
        FighterLocomotionState.DashJump => new(30f, 14f, 90f),
        FighterLocomotionState.AirDash => new(160f, 18f, 90f),
        FighterLocomotionState.Fall => new(135f, 28f, 90f),
        FighterLocomotionState.FastFall => new(120f, 30f, 90f),
        FighterLocomotionState.Hitstun => new(20f, 20f, 90f),
        FighterLocomotionState.Launch => new(125f, 30f, 90f),
        FighterLocomotionState.Down => new(180f, 55f),
        FighterLocomotionState.Roll => new(15f, 20f, 90f),
        _ => new(36f, 14f, 90f),
    };

    /// <summary>弦を体の側へ向け、顔より低く斜めに寝かせて持つ。手が顔の横へ上がる空中では、上端を後ろへ逃がして立てる。</summary>
    private static HeldWeaponPose GetBow(FighterLocomotionState state) => state switch
    {
        FighterLocomotionState.Walk => new(208f, 6f),
        FighterLocomotionState.Dash => new(174f, 10f),
        FighterLocomotionState.Jump => new(288f, 8f),
        FighterLocomotionState.DashJump => new(174f, 12f),
        FighterLocomotionState.AirDash => new(165f, 10f),
        FighterLocomotionState.Fall => new(285f, 8f),
        FighterLocomotionState.FastFall => new(290f, 8f),
        FighterLocomotionState.Hitstun => new(180f, 20f),
        FighterLocomotionState.Launch => new(180f, 30f),
        FighterLocomotionState.Down => new(180f, 30f, 90f),
        FighterLocomotionState.Roll => new(190f, 20f),
        _ => new(215f, 6f),
    };

    public Basis ToBasis(WeaponKind weapon)
    {
        var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(Degrees));
        var tip = new Vector3(0f, sin, -cos);
        var edge = new Vector3(0f, cos, sin);

        // 大剣と杖は刃の面を、弓は弦と反対の側を、振る面に合わせる。
        var basis = weapon == WeaponKind.Bow ? new Basis(Vector3.Right, -tip, -edge) : new Basis(edge, -tip, Vector3.Right);
        var side = GetSide(weapon);
        return new Basis(tip.Cross(Vector3.Right), Mathf.DegToRad(Outward) * side) * basis * new Basis(Vector3.Up, Mathf.DegToRad(Twist) * side);
    }
}
