using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 技ごとの大剣の振り方。角度は体の正面を0°・真上を90°とする縦の円で表し、<paramref name="RollDegrees"/> で円ごと横へ倒す。
/// </summary>
/// <param name="From">振りかぶりの角度。</param>
/// <param name="To">振り切りの角度。体の傾きも加わるので、大剣を大きく描く技ほど、床に埋まって見えなくならないよう高めに止める。</param>
/// <param name="LeanDegrees">振り切ったときの体の傾き（負が前傾）。</param>
internal readonly record struct SwingPose(float From, float To, float RollDegrees, float LeanDegrees, Color Color)
{
    private static readonly Color Light = new("6fdcff");
    private static readonly Color Finish = new("b49bff");
    private static readonly Color Launcher = new("ffd24a");
    private static readonly Color Heavy = new("ff8a3c");
    private static readonly Color Rush = new("35f0ff");
    private static readonly Color Rising = new("ffd940");
    private static readonly Color Meteor = new("ff6a1f");
    private static readonly Color Cross = new("ff3f9f");
    private static readonly Color EnemySwing = new("e8c9a0");
    private static readonly Color HeavyFinish = new("ff4f3a");
    private static readonly Color BossSwing = new("ffb04a");
    private static readonly Color BossRush = new("ff5a34");
    private static readonly Color BossSlam = new("ff9a2e");
    private static readonly Color BossTitan = new("ff7a1e");

    // --- 弓と杖 ---
    private static readonly Color Kick = new("7dffb2");
    private static readonly Color Shot = new("8ff0c0");
    private static readonly Color Rail = new("5affd8");
    private static readonly Color Assault = new("a8ff4a");
    private static readonly Color Rain = new("6cc4ff");
    private static readonly Color Phoenix = new("ff7a24");
    private static readonly Color Magic = new("ff9ae0");
    private static readonly Color Fire = new("ff8a30");
    private static readonly Color Arcane = new("b98aff");
    private static readonly Color Flame = new("ff5a24");
    private static readonly Color Giga = new("d060ff");

    /// <summary>振り上げ技の <see cref="WindupPull"/>。刃を下（床の中）へ通さず、頭上から背中側へ担いで溜める。</summary>
    private const float Shoulder = -0.25f;

    /// <summary>判定の出始めから振り切るまでのティック数。判定がそれより長く続く技（空中技）は、振り切ったまま構えを保つ。</summary>
    public int SwingTicks { get; init; } = 6;

    /// <summary>振り切った後も判定が続く間、弧をどれだけ残すか（0〜1）。</summary>
    public float HeldArc { get; init; } = 0.4f;

    /// <summary>振り切った後、斬撃の弧が消えるまでのティック数。長いほど残光が尾を引く。</summary>
    public float SlashFadeTicks { get; init; } = 5f;

    /// <summary>弧の外側へにじむ光の幅（届く距離に対する割合）。</summary>
    public float Halo { get; init; }

    /// <summary>斬撃の弧の内径（届く距離に対する割合）。小さいほど太い三日月になり、決め技ほど太くする。</summary>
    public float ArcInner { get; init; } = 0.45f;

    /// <summary>斬撃の弧を残す最大の角度（ラジアン）。</summary>
    public float ArcSpan { get; init; } = 2.8f;

    /// <summary>大剣を描く大きさの倍率。X系は 1.22〜1.35 倍に強調する。</summary>
    public float SwordScale { get; init; } = 1f;

    /// <summary>振りかぶりで反対側へ反る量（<see cref="LeanDegrees"/> に対する割合）。</summary>
    public float WindupLean { get; init; } = 0.6f;

    /// <summary>構え始めの刃の位置（軌道に対する割合）。大きいほど前方から大きく引き、負なら軌道の外側（振りかぶりのさらに後ろ）から入る。</summary>
    public float WindupPull { get; init; } = 0.3f;

    /// <summary>判定の何ティック前から振り始めるか。短いほど、ぎりぎりまで溜めてから一気に振る。</summary>
    public float SwingLead { get; init; } = 3.5f;

    /// <summary>振り抜きの緩急。大きいほど出だしが速く、振り切りで重く止まる。</summary>
    public float Snap { get; init; } = 2.2f;

    /// <summary>斬撃の弧を描くか。矢や魔法を放つだけの技では描かない。</summary>
    public bool ShowsArc { get; init; } = true;

    /// <param name="hitIndex">何段目の振りか（0始まり）。</param>
    public static SwingPose Get(MoveId id, int hitIndex = 0) => id switch
    {
        MoveId.Z1 => new(125f, -20f, 15f, -12f, Light),
        MoveId.Z2 => new(-35f, 130f, -20f, -4f, Light),
        MoveId.Z3 => new(160f, -20f, 50f, -16f, Light),
        MoveId.Z4 => new(215f, -20f, 35f, -24f, Finish),
        MoveId.ZZX => new(-40f, 150f, 0f, 14f, Launcher),
        MoveId.X1 => Big(new(182f, 12f, 14f, -26f, Heavy), 1.22f, 0.24f),
        MoveId.X2 => Big(new(-165f, 160f, 38f, 14f, Heavy), 1.25f, 0.22f) with { WindupPull = Shoulder },
        MoveId.X3 => Big(new(195f, 20f, 18f, -36f, HeavyFinish), 1.35f, 0.14f) with { WindupLean = 0.6f, SwingLead = 3.5f, Snap = 3.2f },
        MoveId.XXZ => Big(new(-155f, 162f, -14f, 26f, Launcher), 1.3f, 0.14f) with { WindupPull = Shoulder, Snap = 2.4f },
        MoveId.DashZ => new(150f, -20f, 55f, -26f, Light),
        MoveId.DashZ2 => new(-150f, 160f, 55f, -26f, Light),
        MoveId.DashZ3 => Big(new(170f, -30f, 60f, -30f, Heavy), 1.2f, 0.2f),
        MoveId.DashX => Big(new(-160f, 160f, 14f, 20f, Launcher), 1.25f, 0.2f) with { WindupPull = Shoulder, Snap = 2.4f },

        // 空中技は振り切ったまま着地まで判定が続く。体の傾き(LeanDegrees)と合わせて、刃が前方の判定の中に収まる角度で止める。
        MoveId.JumpZ => new(320f, -10f, 15f, -14f, Light) { SwingTicks = 3 },
        MoveId.JumpX => Big(new(210f, 6f, 0f, -36f, Heavy), 1.25f, 0.2f) with { SwingTicks = 5 },

        // 斬り下ろし → 斬り返し → 横倒しの大回転、と1段ごとに軌道を変える。
        MoveId.DashJumpZ1 => new(190f, -5f, 28f, -28f, Light) { SwingTicks = 3 },
        MoveId.DashJumpZ2 => new(-140f, 32f, -30f, 6f, Light) { SwingTicks = 3 },
        MoveId.DashJumpZ3 => new(330f, 5f, 32f, -26f, Finish) { ArcInner = 0.2f, SwingTicks = 3 },

        // かち上げで構え、刃を斜め下へ突き出したまま落ちる。
        MoveId.DashJumpX1 => Big(new(-200f, 14f, 14f, 18f, Heavy), 1.25f, 0.24f) with { WindupPull = Shoulder, SwingTicks = 5 },
        MoveId.DashJumpX2 => Big(new(205f, 8f, 0f, -46f, HeavyFinish), 1.22f, 0.16f) with { HeldArc = 1f },

        // 刃を前へ突き出したまま体ごと前転するので、弧も体と一緒に回って車輪のように見える。回転は ActionPose が決める。
        MoveId.DashJumpXZ => Big(new(225f, 10f, 0f, -12f, Heavy), 1.2f, 0.2f) with { SwingTicks = 4, HeldArc = 0.95f, Halo = 0.12f },
        MoveId.WakeupAttack => Big(new(-160f, 160f, 14f, 20f, Launcher), 1.4f, 0.15f) with { WindupPull = Shoulder, Snap = 2.4f, SwingTicks = 8, HeldArc = 0.9f, Halo = 0.18f },
        MoveId.DashJumpLandingShockwave => Big(new(200f, -20f, 0f, -30f, HeavyFinish), 1.5f, 0.12f) with { SwingTicks = 5, HeldArc = 0.9f, Halo = 0.18f },

        // スキルは弧を特大に描く。暗転のある技は、溜め切ってから一気に振り抜き、残光を長く引く。
        MoveId.SkillRush => Big(new(200f, -4f, 36f, -34f, Rush), 1.4f, 0.1f) with { SwingLead = 4f, SwingTicks = 3, HeldArc = 0.8f },
        MoveId.SkillRising => Big(new(-150f, 165f, 0f, 26f, Rising), 2f, 0.05f) with
        {
            WindupPull = Shoulder, WindupLean = 1.1f, HeldArc = 1f, SlashFadeTicks = 10f, Halo = 0.22f,
        },

        // 刃を振りかぶったまま落ち、着地の瞬間に叩きつける。
        MoveId.SkillMeteor => Big(new(178f, 32f, 0f, -42f, Meteor), 2f, 0.06f) with
        {
            SwingLead = 2.5f, SwingTicks = 3, HeldArc = 1f, SlashFadeTicks = 10f, Halo = 0.22f,
        },

        // 横薙ぎ → 大上段で溜める → 縦の叩き割り、で十字を描く。
        MoveId.SkillGrandCross when hitIndex == 0 => Big(new(200f, -30f, 90f, -4f, Cross), 1.7f, 0.08f) with { HeldArc = 0.9f, SlashFadeTicks = 8f, Halo = 0.14f },
        MoveId.SkillGrandCross => Big(new(138f, 28f, 0f, -38f, Cross), 2.2f, 0.03f) with { WindupLean = 0.6f, HeldArc = 1f, SlashFadeTicks = 12f, Halo = 0.28f },
        MoveId.SkillMegaSlash => Big(new(190f, -10f, 0f, -20f, new Color("ffd940")), 2f, 0.05f) with { WindupLean = 0.5f, HeldArc = 1f, SlashFadeTicks = 10f, Halo = 0.22f },
        MoveId.SkillTripleGeyser => Big(new(150f, 20f, 0f, -50f, new Color("ff8a2a")), 1.5f, 0.1f) with { HeldArc = 0.8f, Halo = 0.15f },
        MoveId.SkillCounter => Big(new(-160f, 160f, 14f, 20f, new Color("cfe8ff")), 1.25f, 0.2f) with { WindupPull = Shoulder, Snap = 2.4f },
        MoveId.SkillArmageddonBlade => Big(new(120f, 40f, 0f, -60f, new Color("ff5a2a")), 2.6f, 0.02f) with { WindupLean = 0.7f, HeldArc = 1f, SlashFadeTicks = 14f, Halo = 0.32f },

        MoveId.EnemySlash => new(140f, -10f, 24f, -16f, EnemySwing) { SwingTicks = 4 },
        MoveId.EnemyHeavySa => Big(new(142f, 0f, 10f, -34f, HeavyFinish), 1.35f, 0.14f) with { WindupPull = 0.7f },

        // ボスは大剣を担ぐ構えから、横薙ぎ・切っ先を向けた突進・大上段の叩きつけに分ける。
        MoveId.BossCleaver => Big(new(200f, -8f, 42f, -30f, BossSwing), 1f, 0.16f) with { WindupLean = 1.25f, HeldArc = 0.6f, SlashFadeTicks = 8f, Halo = 0.1f },
        // 突進は反らずに、溜めの間から深く前へかがむ（WindupLean が負）。
        MoveId.BossCharge => Big(new(168f, 2f, 10f, -38f, BossRush), 1f, 0.2f) with { WindupPull = 0.2f, WindupLean = -0.95f, HeldArc = 0.7f, Halo = 0.12f },

        // 低い位置から頭上まで振り上げ、掲げたまま跳んで叩きつける。
        MoveId.BossQuake => Big(new(112f, -14f, 0f, -44f, BossSlam), 1f, 0.08f) with
        {
            WindupPull = 0.9f, WindupLean = 0.5f,
            SwingLead = 2.5f, SwingTicks = 3, HeldArc = 0.8f, SlashFadeTicks = 9f, Halo = 0.2f,
        },

        // 両手で真上まで振り上げて長く溜め、一気に地面へ叩き込んだまま、2段目の衝撃波が走り切るまで残す。
        MoveId.LargeBossSlam => Big(new(106f, -16f, 0f, -46f, BossTitan), 1f, 0.3f) with
        {
            WindupPull = 0.75f, WindupLean = 0.7f,
            SwingLead = 3f, SwingTicks = 3, HeldArc = 0.6f, SlashFadeTicks = 9f, Halo = 0.16f, Snap = 3.4f,
        },

        // --- 弓の蹴り。弧は足先の軌道に沿わせる。体の動きは ActionPose が決める ---
        MoveId.BowZ1 => new(-75f, 8f, 8f, 9f, Kick) { SwingTicks = 3 },
        MoveId.BowZ2 => new(165f, -15f, 64f, 7f, Kick) { SwingTicks = 5 },
        MoveId.BowZ3 when hitIndex == 0 => new(-70f, 0f, 8f, 6f, Kick) { SwingTicks = 2, SwingLead = 3f },
        MoveId.BowZ3 => new(-60f, 35f, -20f, 12f, Kick) { SwingTicks = 3, SwingLead = 3f },
        MoveId.BowZ4 => new(-85f, 215f, 0f, 0f, Finish) { SwingTicks = 9, ArcInner = 0.3f, ArcSpan = 3.6f, Snap = 1.6f },
        MoveId.BowZZX => new(-85f, 80f, 0f, 14f, Launcher) { SwingTicks = 4 },
        MoveId.BowDashZ => new(-40f, 4f, 0f, 24f, Kick) { SwingTicks = 4, HeldArc = 0.7f },
        MoveId.BowJumpZ => new(-80f, -8f, 0f, 14f, Kick) { SwingTicks = 3 },
        MoveId.BowDashJumpZ1 => new(-75f, 4f, 0f, 12f, Kick) { SwingTicks = 3 },
        MoveId.BowDashJumpZ2 => new(190f, -15f, 66f, 4f, Kick) { SwingTicks = 5 },
        MoveId.BowDashJumpZ3 => new(210f, -35f, 0f, 0f, Finish) { SwingTicks = 6, ArcInner = 0.25f, ArcSpan = 3.4f },
        MoveId.BowSkillAssaultKick => new(190f, -15f, 60f, 5f, Assault) { SwingTicks = 4, Halo = 0.12f, HeldArc = 0.8f },
        MoveId.BowSkillAssaultKickFinish => new(-85f, 190f, 0f, 0f, Assault) { SwingTicks = 10, ArcInner = 0.12f, ArcSpan = 4f, HeldArc = 0.9f, SlashFadeTicks = 9f, Halo = 0.2f, Snap = 1.7f },

        // --- 弓の射撃。狙いを保ったまま、反動でわずかに反る ---
        MoveId.BowSkillRailStinger => Aim(Rail, 8f),
        MoveId.BowSkillArrowRain => Aim(Rain, 10f),
        MoveId.BowSkillPhoenixStrike => Aim(Phoenix, 10f),
        MoveId.BowX1 or MoveId.BowJumpX or MoveId.BowDashJumpX1 or MoveId.BowDashJumpX2 => Aim(Shot, 3f),
        MoveId.BowX2 or MoveId.BowX3 or MoveId.BowXXZ or MoveId.BowDashX or MoveId.BowDashJumpX3 => Aim(Heavy, 6f),

        // --- 杖の殴り。小さな振り幅で、軽く跳ねるように止める ---
        MoveId.StaffZ1 => new(112f, 2f, 40f, -7f, Magic) { SwingTicks = 3 },
        MoveId.StaffZ2 => new(-30f, 98f, -38f, -2f, Magic) { SwingTicks = 3 },
        MoveId.StaffZ3 => new(150f, 0f, 68f, -5f, Magic) { SwingTicks = 5 },
        MoveId.StaffZ4 => new(158f, 4f, 8f, -18f, Finish) { SwingTicks = 4, WindupLean = 0.9f, ArcInner = 0.3f },
        MoveId.StaffZZX => new(-45f, 128f, 0f, 10f, Launcher) { SwingTicks = 4 },
        MoveId.StaffDashZ => new(38f, 2f, 0f, -20f, Magic) { SwingTicks = 3, WindupLean = 0.2f },
        MoveId.StaffJumpZ => new(135f, -12f, 14f, -12f, Magic) { SwingTicks = 3 },
        MoveId.StaffDashJumpZ1 => new(130f, -10f, 24f, -14f, Magic) { SwingTicks = 3 },
        MoveId.StaffDashJumpZ2 => new(-65f, 62f, -24f, 4f, Magic) { SwingTicks = 3 },
        MoveId.StaffDashJumpZ3 => new(255f, 0f, 24f, -18f, Finish) { SwingTicks = 4, ArcInner = 0.25f },

        // --- 杖の魔法。振りかぶってから、杖先を飛ばす向きへ突き出す ---
        MoveId.StaffX1 or MoveId.StaffX2 or MoveId.StaffDashX => Cast(4f, -10f, Fire),
        MoveId.StaffX3 => Cast(4f, -16f, Flame) with { WindupLean = 1f },
        MoveId.StaffXXZ => new(-50f, 105f, 0f, 12f, Fire) { ShowsArc = false },
        MoveId.StaffJumpX => Cast(4f, -12f, Fire),
        MoveId.StaffDashJumpX1 or MoveId.StaffDashJumpX2 => Cast(-22f, -12f, Fire),
        MoveId.StaffDashJumpX3 => Cast(-22f, -20f, Flame),
        MoveId.StaffSkillTeleport => Cast(6f, -8f, Arcane),
        MoveId.StaffSkillManaPillar => new(-55f, 108f, 0f, 14f, Flame) { ShowsArc = false, WindupLean = 1.2f },
        MoveId.StaffSkillMeteorDrop => Cast(-25f, -24f, Meteor) with { WindupLean = 0.9f },
        MoveId.StaffSkillGigaFlare => Cast(4f, -16f, Giga) with { WindupLean = 1f },
        _ => new(90f, 0f, 0f, 0f, Light),
    };

    /// <summary>弓で狙う構え。</summary>
    private static SwingPose Aim(Color color, float recoilDegrees) =>
        new(0f, 0f, 0f, recoilDegrees, color) { ShowsArc = false, WindupLean = 0.4f, SwingLead = 0.5f, SwingTicks = 3 };

    /// <summary>杖を立てて唱え、<paramref name="to"/> の角度へ突き出す。</summary>
    private static SwingPose Cast(float to, float leanDegrees, Color color) =>
        new(112f, to, 0f, leanDegrees, color) { ShowsArc = false, SwingLead = 3f, SwingTicks = 2 };

    /// <summary>X系の大振り。大剣と弧を大きく描き、深く反って振りかぶってから、一気に振り抜く。</summary>
    private static SwingPose Big(SwingPose pose, float swordScale, float arcInner) => pose with
    {
        SwordScale = swordScale,
        ArcInner = arcInner,
        ArcSpan = 4f,
        WindupLean = 0.8f,
        WindupPull = 0.45f,
        SwingLead = 3f,
        Snap = 3f,
    };

    /// <summary>振り切るティック。</summary>
    public float GetSwingEnd(in HitboxDef hitbox) => Mathf.Min(hitbox.EndTick, hitbox.StartTick + SwingTicks);

    /// <summary>振りの進み具合。0 で振りかぶり切り、<see cref="GetSwingEnd"/> で 1（振り切り）になり、以降は 1 のまま。負は構え中。</summary>
    /// <param name="windupStart">構え始めるティック。2段目の振りでは、1段目が終わったティックを渡す。</param>
    public float GetProgress(in HitboxDef hitbox, float moveTime, float windupStart = 0f)
    {
        var swingStart = GetSwingStart(hitbox);
        var swingEnd = GetSwingEnd(hitbox);
        return moveTime < swingStart
            ? ((moveTime - windupStart) / (swingStart - windupStart)) - 1f
            : Mathf.Min((moveTime - swingStart) / (swingEnd - swingStart), 1f);
    }

    /// <summary>判定が出るティックには刃が相手に届いて見えるよう、少し前から振り始める。</summary>
    private float GetSwingStart(in HitboxDef hitbox) => hitbox.StartTick - SwingLead;

    /// <summary>刃の届く距離。攻撃判定の先端に合わせる。</summary>
    public static float GetReach(in HitboxDef hitbox) => hitbox.OffsetS + (hitbox.Width * 0.5f);

    /// <summary>振りの進み具合に応じた斬撃の弧を描く。</summary>
    /// <param name="hitActive">まだ判定が出ているか。</param>
    public void DrawArc(SlashArc3D slash, in HitboxDef hitbox, float moveTime, float progress, bool hitActive)
    {
        // 振り切った後の弧は消えていくが、判定が続いている間は刃に沿って残し、まだ当たることを示す。
        var fade = 1f - Mathf.Clamp((moveTime - GetSwingEnd(hitbox)) / SlashFadeTicks, 0f, 1f);
        if (hitActive)
        {
            fade = Mathf.Max(fade, HeldArc);
        }

        var angle = GetAngle(progress);
        var from = Mathf.DegToRad(From);
        var span = Mathf.Min(Mathf.Abs(angle - from), ArcSpan) * fade;
        var reach = GetReach(hitbox);
        slash.Basis = new Basis(Vector3.Forward, Mathf.DegToRad(RollDegrees));
        slash.Draw(angle, angle + (Mathf.Sign(from - angle) * span), reach * ArcInner, reach, Color, progress >= 0f ? fade : 0f, Halo);
    }

    /// <summary>進み具合に応じた刃の角度（ラジアン）。</summary>
    public float GetAngle(float progress)
    {
        if (progress < 0f)
        {
            // 構え: 軌道の途中から振りかぶりの位置まで引く。
            return Mathf.DegToRad(Mathf.Lerp(Mathf.Lerp(From, To, WindupPull), From, GetDraw(progress)));
        }

        return Mathf.DegToRad(Mathf.Lerp(From, To, 1f - Mathf.Pow(1f - progress, Snap)));
    }

    /// <summary>進み具合に応じた体の傾き（ラジアン）。振りかぶりで反対側へ反り、振り抜きで一気に体を入れる。</summary>
    public float GetLean(float progress)
    {
        var windup = -LeanDegrees * WindupLean;
        return Mathf.DegToRad(progress < 0f
            ? windup * GetDraw(progress)
            : Mathf.Lerp(windup, LeanDegrees, Mathf.Min(progress * 1.6f, 1f)));
    }

    /// <summary>構え中（<paramref name="progress"/> が負）に、どこまで振りかぶったか（0〜1）。素早く引いて、振る直前は溜める。</summary>
    private static float GetDraw(float progress) => 1f - (progress * progress);
}
