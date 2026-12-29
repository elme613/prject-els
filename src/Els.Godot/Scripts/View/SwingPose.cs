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
    private static readonly Color HeavyFinish = new("ff4f3a");

    /// <summary>振り上げ技の <see cref="WindupPull"/>。刃を下（床の中）へ通さず、頭上から背中側へ担いで溜める。</summary>
    private const float Shoulder = -0.25f;

    /// <summary>判定の出始めから振り切るまでのティック数。判定がそれより長く続く技（空中技）は、振り切ったまま構えを保つ。</summary>
    public int SwingTicks { get; init; } = 6;

    /// <summary>振り切った後も判定が続く間、弧をどれだけ残すか（0〜1）。</summary>
    public float HeldArc { get; init; } = 0.4f;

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

    public static SwingPose Get(MoveId id) => id switch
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
        _ => new(90f, 0f, 0f, 0f, Light),
    };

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
    public float GetSwingEnd(MoveDef move) => Mathf.Min(move.Hitbox.EndTick, move.Hitbox.StartTick + SwingTicks);

    /// <summary>振りの進み具合。0 で振りかぶり切り、<see cref="GetSwingEnd"/> で 1（振り切り）になり、以降は 1 のまま。負は構え中。</summary>
    public float GetProgress(MoveDef move, float moveTime)
    {
        var swingStart = GetSwingStart(move);
        var swingEnd = GetSwingEnd(move);
        return moveTime < swingStart
            ? (moveTime / swingStart) - 1f
            : Mathf.Min((moveTime - swingStart) / (swingEnd - swingStart), 1f);
    }

    /// <summary>判定が出るティックには刃が相手に届いて見えるよう、少し前から振り始める。</summary>
    private float GetSwingStart(MoveDef move) => move.Hitbox.StartTick - SwingLead;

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
