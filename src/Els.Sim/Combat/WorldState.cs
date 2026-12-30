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

    /// <summary>デバッグ用。スキルの再使用待ちを常になくすか。</summary>
    public bool ZeroCooldowns;

    /// <summary>デバッグ用。プレイヤー陣営のHPとMPを常に最大に保つか。</summary>
    public bool InfiniteHpMp;

    public WorldState()
    {
    }

    public readonly bool IsSkillFreezing => SkillFreezeTicks > 0;

    /// <summary>暗転を解く。デバッグ用の設定は残す。</summary>
    public void EndSkillFreeze()
    {
        SkillFreezeTicks = 0;
        SkillFreezeOwnerIndex = -1;
        SkillFreezeMove = MoveId.None;
    }

    /// <summary>暗転によって、このファイターの時間が止まっているか。</summary>
    public readonly bool IsTimeStopped(int fighterIndex) => IsSkillFreezing && fighterIndex != SkillFreezeOwnerIndex;
}
