using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>技の進行に合わせて、演出や音を出すタイミングを求める。</summary>
internal static class MoveCue
{
    /// <summary>判定が出る何ティック前に溜めを解き放ち、振り始めるか。</summary>
    private const int SwingLeadTicks = 3;

    /// <summary>2段技の溜め直しで、暗転を 1 としてどれだけカメラを寄せて画面を暗くするか。1段目が出た瞬間から、2段目の直前へ向けて強める。</summary>
    private const float RechargeFocusStart = 0.5f;
    private const float RechargeFocusEnd = 0.9f;

    /// <summary>2段技の1段目の、演出上の重さの上限。溜めの間ずっと相手を縫い止める長いヒットストップで、決め手の2段目より派手になるのを防ぐ。</summary>
    private const int MaxOpeningHitWeight = 22;

    /// <summary>2段の間隔がこれ以上ある技だけを、溜め直しのある技とみなす。続けて当てる連撃は含めない。</summary>
    private const int MinRechargeTicks = 30;

    /// <summary>1段目の後に、2段目へ向けて長く溜め直す暗転スキルか。</summary>
    public static bool HasRecharge(MoveDef move) =>
        move.SkillFreezeTicks > 0 && move.SecondHitbox is { } second && second.StartTick - move.Hitbox.EndTick >= MinRechargeTicks;

    /// <summary>このティックで技が <paramref name="tick"/> に達したか。着地で経過ティックが飛ぶ技も取りこぼさない。</summary>
    public static bool Reached(in FighterState previous, in FighterState current, int tick)
    {
        var from = previous.AttackInstanceId == current.AttackInstanceId ? previous.MoveTick : 0;
        return current.ActiveMove != MoveId.None && from < tick && current.MoveTick >= tick;
    }

    /// <summary>暗転付きスキルの、最後の一撃が炸裂するティック。暗転中に判定が出る技は、暗転が明けた瞬間に合わせる。</summary>
    public static int GetBurstTick(MoveDef move) =>
        Mathf.Max((move.SecondHitbox ?? move.Hitbox).StartTick, move.SkillFreezeTicks + 1);

    /// <summary>暗転付きスキルの溜めの進み具合（0〜1）。発動から振り始め（急降下は落ち始め）までと、1段目から2段目までの間で 0 から 1 へ上がり、それ以外は 0。</summary>
    public static float GetCharge(MoveDef move, float moveTime)
    {
        if (move.SkillFreezeTicks == 0)
        {
            return 0f;
        }

        var (start, end) = IsRecharging(move, moveTime)
            ? (move.Hitbox.EndTick, move.SecondHitbox!.Value.StartTick - SwingLeadTicks)
            : (0, move.DiveStartTick > 0 ? move.DiveStartTick : move.Hitbox.StartTick - SwingLeadTicks);
        return moveTime < end ? Mathf.Clamp((moveTime - start) / (end - start), 0f, 1f) : 0f;
    }

    /// <summary>2段技の溜め直しで見せ場へ寄る強さ（0〜1）。1段目の判定が出てから2段目が炸裂するまで途切れず、それ以外は 0。</summary>
    public static float GetRechargeFocus(MoveDef move, int moveTick) =>
        HasRecharge(move) && move.SecondHitbox is { } second && moveTick >= move.Hitbox.StartTick && moveTick < second.StartTick
            ? Mathf.Remap(moveTick, move.Hitbox.StartTick, second.StartTick, RechargeFocusStart, RechargeFocusEnd)
            : 0f;

    /// <summary>当たりの重さ（ティック数）。閃光と画面の揺れの大きさに使う。</summary>
    /// <param name="hitIndex">何回目の当たりか（0始まり）。多段ヒットの技では、<see cref="MoveDef.TryGetHitboxAt"/> の数え方に従う。</param>
    public static int GetHitWeight(MoveDef move, int hitIndex) =>
        move.SecondHitbox is { } second && move.IsSecondHit(hitIndex) ? second.EffectiveTargetHitstopTicks
        : move.SecondHitbox is null ? move.Hitbox.EffectiveTargetHitstopTicks
        : Mathf.Min(move.Hitbox.EffectiveTargetHitstopTicks, MaxOpeningHitWeight);

    /// <summary>1段目を振り終え、2段目へ向けて溜め直しているか。</summary>
    private static bool IsRecharging(MoveDef move, float moveTime) =>
        HasRecharge(move) && move.SecondHitbox is { } second && moveTime > move.Hitbox.EndTick && moveTime < second.StartTick;
}
