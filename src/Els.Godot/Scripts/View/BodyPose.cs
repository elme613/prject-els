using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 走り以外の、状態ごとの体の姿勢。手足は足元を原点とする立ち姿勢の座標（-Z が正面）で、
/// 手首は腰と一緒に動く。
/// </summary>
internal readonly record struct BodyPose
{
    public BodyPose()
    {
    }

    /// <summary>立ち姿勢からの腰のずれ。</summary>
    public Vector3 Hip { get; init; }

    public float TorsoPitch { get; init; }
    public Vector3 LeftHand { get; init; }
    public Vector3 RightHand { get; init; }
    public Vector3 LeftFoot { get; init; }
    public Vector3 RightFoot { get; init; }
    public float LeftFootPitch { get; init; }
    public float RightFootPitch { get; init; }

    /// <summary>つま先を外へ開く角度（ラジアン）。</summary>
    public float ToeOut { get; init; } = 0.15f;

    /// <summary>足を床に残す度合い。1 なら体を傾けても足は動かず、0 なら体と一緒に傾く。</summary>
    public float Plant { get; init; }

    /// <summary>床に倒れている度合い。</summary>
    public float Lying { get; init; }

    /// <summary>足を肩幅より広く開き、つま先をハの字にした待機。大きな靴を土台に、頭へ向けてすぼまる A の字に見せる。</summary>
    public static BodyPose Idle { get; } = new()
    {
        Hip = new(0f, -0.034f, 0f),
        LeftHand = new(-0.17f, 0.715f, -0.05f),
        RightHand = new(0.17f, 0.715f, -0.05f),
        LeftFoot = new(-0.158f, 0f, -0.015f),
        RightFoot = new(0.158f, 0f, 0.015f),
        ToeOut = 0.38f,
        Plant = 1f,
    };

    /// <summary>片膝を胸へ引きつけ、もう片方のかかとを後ろへ跳ね上げる。</summary>
    private static readonly BodyPose Jump = new()
    {
        LeftHand = new(-0.25f, 0.865f, -0.09f),
        RightHand = new(0.26f, 0.895f, 0f),
        LeftFoot = new(-0.12f, 0.24f, -0.17f),
        RightFoot = new(0.12f, 0.17f, 0.2f),
        LeftFootPitch = -0.25f,
        RightFootPitch = -1.05f,
    };

    /// <summary>落下では両膝を軽くたたみ、腕を羽のように広げる。</summary>
    private static readonly BodyPose Fall = new()
    {
        LeftHand = new(-0.27f, 0.935f, -0.05f),
        RightHand = new(0.27f, 0.935f, -0.02f),
        LeftFoot = new(-0.125f, 0.17f, -0.1f),
        RightFoot = new(0.125f, 0.14f, 0.15f),
        LeftFootPitch = -0.2f,
        RightFootPitch = -0.7f,
    };

    /// <summary>両脚をそろえて後ろへたたみ、胸を張って滑空する。</summary>
    private static readonly BodyPose AirDash = new()
    {
        TorsoPitch = 0.1f,
        LeftHand = new(-0.24f, 0.785f, 0.11f),
        RightHand = new(0.14f, 0.885f, -0.2f),
        LeftFoot = new(-0.115f, 0.25f, 0.2f),
        RightFoot = new(0.12f, 0.27f, -0.11f),
        LeftFootPitch = -1.2f,
        RightFootPitch = -0.6f,
    };

    /// <summary>片足で踏みつける姿勢。</summary>
    private static readonly BodyPose FastFall = new()
    {
        LeftHand = new(-0.25f, 0.985f, 0.02f),
        RightHand = new(0.25f, 0.985f, 0.02f),
        LeftFoot = new(-0.11f, 0.06f, -0.04f),
        RightFoot = new(0.125f, 0.25f, 0f),
        LeftFootPitch = 0.05f,
        RightFootPitch = -0.45f,
    };

    /// <summary>大剣を振るときの、足を前後に大きく開いて腰を落とした踏ん張り。</summary>
    private static readonly BodyPose GroundAttack = Idle with
    {
        Hip = new(0f, -0.085f, 0f),
        LeftFoot = new(-0.14f, 0f, -0.2f),
        RightFoot = new(0.15f, 0f, 0.19f),
        RightFootPitch = -0.35f,
    };

    private static readonly BodyPose AirAttack = Jump with
    {
        LeftFoot = new(-0.125f, 0.22f, -0.16f),
        RightFoot = new(0.125f, 0.17f, 0.19f),
    };

    /// <summary>前転する間の、膝を抱え込んで背中を丸めた姿勢。</summary>
    public static BodyPose Tuck { get; } = new()
    {
        Hip = new(0f, 0.02f, 0.03f),
        TorsoPitch = -0.4f,
        LeftHand = new(-0.2f, 0.75f, -0.18f),
        RightHand = new(0.2f, 0.75f, -0.18f),
        LeftFoot = new(-0.11f, 0.33f, -0.13f),
        RightFoot = new(0.11f, 0.29f, -0.07f),
        LeftFootPitch = -0.45f,
        RightFootPitch = -0.6f,
    };

    private static readonly BodyPose Hitstun = Idle with
    {
        Hip = new(0f, -0.06f, 0f),
        LeftHand = new(-0.21f, 0.845f, -0.15f),
        RightHand = new(0.23f, 0.805f, -0.14f),
        LeftFoot = new(-0.14f, 0f, -0.13f),
        RightFoot = new(0.14f, 0f, 0.12f),
        LeftFootPitch = 0.25f,
    };

    private static readonly BodyPose Launch = new()
    {
        LeftHand = new(-0.22f, 0.925f, -0.14f),
        RightHand = new(0.24f, 0.865f, -0.12f),
        LeftFoot = new(-0.12f, 0.18f, -0.18f),
        RightFoot = new(0.125f, 0.1f, -0.02f),
        LeftFootPitch = -0.2f,
        RightFootPitch = -0.5f,
    };

    private static readonly BodyPose Down = new()
    {
        LeftHand = new(-0.26f, 0.805f, 0.03f),
        RightHand = new(0.25f, 0.925f, 0.02f),
        LeftFoot = new(-0.125f, 0.13f, -0.12f),
        RightFoot = new(0.135f, 0.01f, 0.02f),
        LeftFootPitch = -0.35f,
        RightFootPitch = -0.2f,
        Lying = 1f,
    };

    /// <summary>しゃがんだ状態から立ち上がる。</summary>
    private static readonly BodyPose Wakeup = Idle with
    {
        Hip = new(0f, -0.2f, 0.03f),
        TorsoPitch = -0.2f,
        LeftFoot = new(-0.15f, 0f, -0.1f),
        RightFoot = new(0.15f, 0f, 0.07f),
        RightFootPitch = -0.4f,
    };

    public static BodyPose Get(in FighterState state) => state.Locomotion switch
    {
        FighterLocomotionState.Jump or FighterLocomotionState.DashJump => Jump,
        FighterLocomotionState.AirDash => AirDash,
        FighterLocomotionState.Fall => Fall,
        FighterLocomotionState.FastFall => FastFall,
        FighterLocomotionState.Attack => state.Grounded ? GroundAttack : AirAttack,
        FighterLocomotionState.Hitstun => Hitstun,
        FighterLocomotionState.Launch => Launch,
        FighterLocomotionState.Down => Down,
        FighterLocomotionState.Wakeup => Wakeup,
        FighterLocomotionState.Roll => Tuck,
        _ => Idle,
    };

    public static BodyPose Lerp(in BodyPose from, in BodyPose to, float weight) => new()
    {
        Hip = from.Hip.Lerp(to.Hip, weight),
        TorsoPitch = Mathf.Lerp(from.TorsoPitch, to.TorsoPitch, weight),
        LeftHand = from.LeftHand.Lerp(to.LeftHand, weight),
        RightHand = from.RightHand.Lerp(to.RightHand, weight),
        LeftFoot = from.LeftFoot.Lerp(to.LeftFoot, weight),
        RightFoot = from.RightFoot.Lerp(to.RightFoot, weight),
        LeftFootPitch = Mathf.Lerp(from.LeftFootPitch, to.LeftFootPitch, weight),
        RightFootPitch = Mathf.Lerp(from.RightFootPitch, to.RightFootPitch, weight),
        ToeOut = Mathf.Lerp(from.ToeOut, to.ToeOut, weight),
        Plant = Mathf.Lerp(from.Plant, to.Plant, weight),
        Lying = Mathf.Lerp(from.Lying, to.Lying, weight),
    };
}
