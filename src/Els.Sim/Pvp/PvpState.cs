namespace Els.Sim;

/// <summary>対戦の進行状態。値型なので、<see cref="FighterState"/> の列や <see cref="WorldState"/> と一緒にコピーすれば巻き戻せる。</summary>
public record struct PvpState
{
    public PvpPhase Phase;

    /// <summary>今の段階に入ってからの経過ティック。</summary>
    public int PhaseTicks;

    /// <summary>戦闘開始から決着までの経過ティック。決着後は進まない。</summary>
    public int ElapsedTicks;

    /// <summary>勝った陣営。決着前と引き分けは -1。</summary>
    public int WinnerTeam = -1;

    /// <summary>勝ったプレイヤーの番号。決着前と引き分け、味方のいる陣営が勝ったときは -1。</summary>
    public int WinnerPlayerIndex = -1;

    public PvpState()
    {
    }

    public readonly bool IsFinished => Phase == PvpPhase.Finished;

    public readonly bool IsDraw => IsFinished && WinnerTeam < 0;

    /// <summary>開始の合図が終わるまでの残りティック。戦闘が始まった後は 0。</summary>
    public readonly int CountdownRemainingTicks =>
        Phase == PvpPhase.Countdown ? Math.Max(PvpRules.CountdownTicks - PhaseTicks, 0) : 0;
}
