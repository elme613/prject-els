namespace Els.Sim;

/// <summary>ダンジョンの進行状態。値型なので、<see cref="FighterState"/> の列や <see cref="WorldState"/> と一緒にコピーすれば巻き戻せる。</summary>
public record struct DungeonState
{
    public DungeonPhase Phase;

    /// <summary>今の段階に入ってからの経過ティック。</summary>
    public int PhaseTicks;

    /// <summary>開始からクリア・敗北までの経過ティック。決着後は進まない。</summary>
    public int ElapsedTicks;

    /// <summary>今のエリアで移動できる範囲の左右の端。</summary>
    public float ActiveMinS;
    public float ActiveMaxS;

    /// <summary>今のウェーブで残っている敵の数。撃破されても、倒れて消えるまでは数える。</summary>
    public int WaveEnemiesAlive;

    public int TotalEnemiesDefeated;
    public int MaxCombo;
    public int DamageTaken;

    /// <summary>ボス戦で、ボスのHPが半分以下になって怒っているか。</summary>
    public bool IsBossEnraged;

    /// <summary>クリア評価。<see cref="DungeonPhase.StageClear"/> になったときに決まる。</summary>
    public DungeonRank Rank;

    /// <summary>クリアか敗北で決着したか。</summary>
    public readonly bool IsFinished => Phase is DungeonPhase.StageClear or DungeonPhase.GameOver;

    /// <summary>今いるエリアの番号（1〜3）。3 はボスエリア。決着後は、決着したエリアを保つ。</summary>
    public readonly int Area => ActiveMinS >= DungeonRules.BossAreaMinS ? 3
        : ActiveMinS >= DungeonRules.Area2MinS ? 2
        : 1;
}
