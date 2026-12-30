namespace Els.Sim;

/// <summary>ファイター個人に属さない、ワールド共通の状態。<see cref="FighterState"/> の列と一緒にコピーすれば巻き戻せる。</summary>
public record struct WorldState
{
    /// <summary>スキル暗転の残りティック。0 より大きい間は、発動者以外の時間が止まる。</summary>
    public int SkillFreezeTicks;

    /// <summary>暗転を起こしたファイターの番号。暗転していなければ -1。</summary>
    public int SkillFreezeOwnerIndex = -1;

    /// <summary>暗転を起こしたスキル。</summary>
    public MoveId SkillFreezeMove;

    public WorldState()
    {
    }

    public readonly bool IsSkillFreezing => SkillFreezeTicks > 0;

    /// <summary>暗転によって、このファイターの時間が止まっているか。</summary>
    public readonly bool IsTimeStopped(int fighterIndex) => IsSkillFreezing && fighterIndex != SkillFreezeOwnerIndex;
}
