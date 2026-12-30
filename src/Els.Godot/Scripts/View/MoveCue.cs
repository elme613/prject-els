using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>技の進行に合わせて、演出や音を1回だけ出すタイミングを求める。</summary>
internal static class MoveCue
{
    /// <summary>このティックで技が <paramref name="tick"/> に達したか。着地で経過ティックが飛ぶ技も取りこぼさない。</summary>
    public static bool Reached(in FighterState previous, in FighterState current, int tick)
    {
        var from = previous.AttackInstanceId == current.AttackInstanceId ? previous.MoveTick : 0;
        return current.ActiveMove != MoveId.None && from < tick && current.MoveTick >= tick;
    }

    /// <summary>暗転付きスキルの、最後の一撃が炸裂するティック。暗転中に判定が出る技は、暗転が明けた瞬間に合わせる。</summary>
    public static int GetBurstTick(MoveDef move) =>
        Mathf.Max((move.SecondHitbox ?? move.Hitbox).StartTick, move.SkillFreezeTicks + 1);
}
