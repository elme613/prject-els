using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>技の間の、武器の構え方。</summary>
internal enum WeaponHold
{
    /// <summary>両手で握って振る（大剣）。</summary>
    TwoHanded,

    /// <summary>右手だけで握り、左手は空ける（杖）。</summary>
    OneHanded,

    /// <summary>左手で弓を構え、右手で弦を引く。</summary>
    Drawn,

    /// <summary>片手に提げたまま、足で戦う（弓の蹴り）。</summary>
    Carried,
}

/// <summary>大剣の前転斬りと、大剣以外の技の全身の動き。武器の振りと体の傾きは <see cref="SwingPose"/> が決める。</summary>
internal readonly record struct ActionPose(WeaponHold Hold)
{
    /// <summary>蹴る足の軌道を決める、膝をたたんだときの足の位置。</summary>
    private static readonly Vector3 Chamber = new(0.09f, 0.36f, -0.2f);

    /// <summary>手足の姿勢。null なら <see cref="BodyPose.Get"/> の姿勢のまま。</summary>
    public BodyPose? Body { get; init; }

    /// <summary>縦の軸で回る角度と、宙返りの角度（ラジアン、正が後方）。</summary>
    public float Spin { get; init; }
    public float Flip { get; init; }

    /// <summary>着地しても回転を打ち切らず、床の上で残りを回り切って起き上がるか。</summary>
    public bool RollsOut { get; init; }

    /// <summary>体を浮かせる高さ(m)。</summary>
    public float Lift { get; init; }

    /// <summary>上半身をひねる角度（正で体の左を向く）。</summary>
    public float Twist { get; init; }

    /// <summary>弓で狙う角度（ラジアン、上が正）と、弦を引いた量（0〜1）。</summary>
    public float Aim { get; init; }
    public float Pull { get; init; }

    /// <summary>蹴り終えてから、両足を着いて構え直すまでのティック数。</summary>
    private const float SettleTicks = 6f;

    /// <summary>前転の1周にかけるティック数と、回り始めの加速にかけるティック数。急降下は短いので、着地までに半分以上回る速さにする。</summary>
    private const float RollTicks = 12f;
    private const float RollEaseTicks = 2f;

    /// <summary>技の姿勢を求める。地上の蹴りは、蹴り終えたら足を下ろして構え直す。</summary>
    /// <param name="time">技の経過ティック。空中技では、着地を待つ間は最後のティックで止まる。</param>
    /// <param name="elapsed">技を出してからのティック数。着地を待つ間も進む。</param>
    /// <param name="progress"><see cref="SwingPose.GetProgress"/> の進み具合。</param>
    /// <param name="hitIndex">何段目の振りか（0始まり）。</param>
    public static ActionPose Get(MoveDef move, float time, float elapsed, float progress, int hitIndex, bool grounded)
    {
        var action = GetStrike(move, time, elapsed, progress, hitIndex, grounded);
        if (!grounded || action is not { Hold: WeaponHold.Carried, Body: { } body })
        {
            return action;
        }

        // 跳んで蹴る技は、着地したらすぐに両足を着く。
        var hitbox = hitIndex > 0 ? move.SecondHitbox!.Value : move.Hitbox;
        var hops = move.Id is MoveId.BowZ4 or MoveId.BowDashZ or MoveId.BowSkillAssaultKickFinish;
        var end = hops ? SwingPose.Get(move, hitIndex).GetSwingEnd(hitbox) : hitbox.EndTick + 1f;
        var settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((time - end) / SettleTicks, 0f, 1f));
        return action with { Body = BodyPose.Lerp(body, BodyPose.Idle, settle), Twist = action.Twist * (1f - settle) };
    }

    private static ActionPose GetStrike(MoveDef move, float time, float elapsed, float progress, int hitIndex, bool grounded)
    {
        switch (move.Id)
        {
            // グラビティスラッシュ。引き寄せた敵の中で、刃を寝かせたまま回り続ける。
            case MoveId.SkillMegaSlash when move.Evolution == SkillEvolution.GravitySlash && hitIndex == 0:
                return default(ActionPose) with { Spin = Turn(progress) * 3f };
            case MoveId.WakeupAttack:
                return default(ActionPose) with { Spin = Turn(progress) };
            case MoveId.DashJumpXZ:
                return Roll(elapsed - (move.Hitbox.StartTick - SwingPose.Get(move.Id).SwingLead));
            case < MoveId.BowZ1:
                return default;

            // --- 弓の蹴り ---
            case MoveId.BowZ1:
                return Kick(progress, new Vector3(0.05f, 0.62f, -0.66f), 1.1f, true, grounded);
            case MoveId.BowZ2:
                return Kick(progress, new Vector3(0.12f, 0.78f, -0.62f), 1.35f, false, grounded) with { Spin = -Turn(progress) };
            case MoveId.BowZ3 when hitIndex == 0:
                return Kick(progress, new Vector3(0.05f, 0.5f, -0.64f), 1f, true, grounded);
            case MoveId.BowZ3:
                return Kick(progress, new Vector3(0.05f, 0.92f, -0.58f), 1.7f, false, grounded) with { Lift = Hop(progress, 0.16f) };
            case MoveId.BowZ4:
                return Kick(progress, new Vector3(0.06f, 0.55f, -0.66f), 1.1f, true, false) with { Flip = Turn(progress), Lift = Hop(progress, 0.42f) };
            case MoveId.BowZZX:
                return Kick(progress, new Vector3(0.04f, 1.25f, -0.4f), 2.1f, true, grounded);
            case MoveId.BowDashZ:
                return Kick(progress, new Vector3(0.05f, 0.5f, -0.68f), 1.05f, true, false) with { Lift = Hop(progress * 0.75f, 0.24f) };
            case MoveId.BowJumpZ:
                return Kick(progress, new Vector3(0.05f, 0.42f, -0.62f), 0.85f, true, false);
            case MoveId.BowDashJumpZ1:
                return Kick(progress, new Vector3(0.05f, 0.5f, -0.66f), 1f, true, false);
            case MoveId.BowDashJumpZ2:
                return Kick(progress, new Vector3(0.12f, 0.68f, -0.62f), 1.3f, false, false) with { Spin = -Turn(progress) };
            case MoveId.BowDashJumpZ3:
                return Kick(progress, new Vector3(0.05f, 0.36f, -0.64f), 0.75f, true, false) with { Flip = -Turn(progress) };
            case MoveId.BowSkillAssaultKick:
                return Kick(progress, new Vector3(0.12f, 0.72f, -0.66f), 1.3f, false, grounded) with { Spin = -Turn(progress) };
            case MoveId.BowSkillAssaultKickFinish:
                return Kick(progress, new Vector3(0.04f, 1.2f, -0.45f), 2f, true, false) with { Flip = Turn(progress), Lift = Hop(progress, 0.7f) };

            // --- 弓の射撃 ---
            case <= MoveId.BowSkillPhoenixStrike:
                return Shoot(move, time, grounded);

            // --- 杖 ---
            case MoveId.StaffZ3:
                return new ActionPose(WeaponHold.OneHanded) { Spin = Turn(progress) };
            default:
                return new ActionPose(WeaponHold.OneHanded);
        }
    }

    /// <summary>体を丸め、着地するまで前へ回り続ける。</summary>
    /// <param name="ticks">回り始めてからのティック数。</param>
    private static ActionPose Roll(float ticks)
    {
        var turning = Mathf.Max(ticks, 0f);
        return new ActionPose(WeaponHold.TwoHanded)
        {
            Body = BodyPose.Tuck,
            Flip = -Mathf.Tau / RollTicks * (turning * turning / (turning + RollEaseTicks)),
            RollsOut = true,
        };
    }

    /// <summary>膝をたたんでから、足を一気に蹴り出す。軸足の側へ体を残し、腕を開いて釣り合いを取る。</summary>
    /// <param name="reach">蹴り切った足の位置（右足で蹴る場合）。</param>
    /// <param name="pitch">蹴り切ったときのつま先の角度。脚が水平なら約1.6で足首が直角になる。</param>
    private static ActionPose Kick(float progress, Vector3 reach, float pitch, bool rightLeg, bool grounded)
    {
        var fold = progress < 0f ? 1f - (progress * progress) : 1f;
        var extend = progress < 0f ? 0f : 1f - Mathf.Pow(1f - progress, 3f);
        var idle = BodyPose.Idle;
        var body = new BodyPose
        {
            Hip = new Vector3(0f, grounded ? -0.02f : 0f, -0.05f * extend),
            TorsoPitch = 0.22f * extend,
            LeftHand = new Vector3(-0.27f, 0.88f, Mathf.Lerp(-0.14f, 0.1f, extend)),
            RightHand = new Vector3(0.27f, 0.82f, Mathf.Lerp(-0.14f, 0.16f, extend)),
            RightFoot = idle.RightFoot.Lerp(Chamber, fold).Lerp(reach, extend),
            RightFootPitch = Mathf.Lerp(-0.5f * fold, pitch, extend),
            LeftFoot = grounded ? new Vector3(-0.09f, 0f, 0.03f) : new Vector3(-0.12f, 0.3f, 0.12f),
            LeftFootPitch = grounded ? 0f : -1f,
        };
        return new ActionPose(WeaponHold.Carried)
        {
            Body = rightLeg ? body : Mirror(body),
            Twist = (rightLeg ? 0.4f : -0.4f) * extend,
        };
    }

    private static ActionPose Shoot(MoveDef move, float time, bool grounded)
    {
        var shot = move.Projectile!;
        var stance = grounded
            ? BodyPose.Idle with
            {
                Hip = new Vector3(0f, -0.07f, 0.02f),
                LeftFoot = new Vector3(-0.12f, 0f, -0.2f),
                RightFoot = new Vector3(0.15f, 0f, 0.19f),
            }
            : new BodyPose
            {
                LeftFoot = new Vector3(-0.12f, 0.16f, -0.16f),
                RightFoot = new Vector3(0.12f, 0.26f, 0.2f),
                LeftFootPitch = -0.3f,
                RightFootPitch = -1f,
            };

        // 矢の雨は、弾が降る向きではなく空へ向けて射る。
        var aim = move.Id == MoveId.BowSkillArrowRain ? Mathf.DegToRad(72f) : Mathf.Atan2(shot.VelY, shot.VelS);
        return new ActionPose(WeaponHold.Drawn) { Body = stance, Twist = -0.55f, Aim = aim, Pull = GetPull(shot, time) };
    }

    /// <summary>弦を引いた量。発射の瞬間に 0 へ戻り、連射では次の1発へ向けて引き直す。</summary>
    private static float GetPull(ProjectileSpawnDef shot, float time)
    {
        if (time < shot.SpawnTick)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp(time / (shot.SpawnTick * 0.75f), 0f, 1f));
        }

        return shot.IntervalTicks > 0 && time < shot.LastSpawnTick
            ? Mathf.PosMod(time - shot.SpawnTick, shot.IntervalTicks) / shot.IntervalTicks
            : 0f;
    }

    /// <summary>振り抜きの間にちょうど1周する角度。</summary>
    private static float Turn(float progress) => progress <= 0f ? 0f : Mathf.Tau * (1f - Mathf.Pow(1f - progress, 2f));

    /// <summary>振り抜きの間に跳んで戻る高さ。</summary>
    private static float Hop(float progress, float height) => progress <= 0f ? 0f : Mathf.Sin(progress * Mathf.Pi) * height;

    private static BodyPose Mirror(in BodyPose pose) => pose with
    {
        LeftHand = MirrorX(pose.RightHand),
        RightHand = MirrorX(pose.LeftHand),
        LeftFoot = MirrorX(pose.RightFoot),
        RightFoot = MirrorX(pose.LeftFoot),
        LeftFootPitch = pose.RightFootPitch,
        RightFootPitch = pose.LeftFootPitch,
    };

    private static Vector3 MirrorX(Vector3 point) => point with { X = -point.X };
}
