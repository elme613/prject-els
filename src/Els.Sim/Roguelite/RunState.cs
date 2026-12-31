namespace Els.Sim;

/// <summary>ランの進行段階。</summary>
public enum RunPhase : byte
{
    /// <summary>今のフロアの敵と戦っている（ボス戦を含む）。</summary>
    Combat,

    /// <summary>フロアを突破し、強化カードを選ぶのを待っている。戦闘は止まる。</summary>
    Draft,

    /// <summary>ボスの登場演出。互いに行動できない。</summary>
    BossIntro,
    StageClear,
    GameOver,
}

/// <summary>ランの進行状態。値型なので、<see cref="FighterState"/> の列などと一緒にコピーすれば巻き戻せる。</summary>
public record struct RunState
{
    /// <summary>カード抽選の種。同じ種と同じ操作なら、同じカードが並ぶ。</summary>
    public uint Seed;

    public RunPhase Phase;

    /// <summary>今のフロア（1〜<see cref="RunRules.FloorCount"/>）。カードを選んでいる間は、突破したフロア。</summary>
    public int Floor;

    /// <summary>今の段階に入ってからの経過ティック。カードを選んでいる間は進まない。</summary>
    public int PhaseTicks;

    /// <summary>戦闘の合計ティック。カードを選んでいる間と決着後は進まない。</summary>
    public int ElapsedTicks;

    /// <summary>今のフロアで移動できる範囲の左右の端。</summary>
    public float ActiveMinS;
    public float ActiveMaxS;

    /// <summary>残っている敵の数。撃破されても、倒れて消えるまでは数える。</summary>
    public int EnemiesAlive;

    public int TotalEnemiesDefeated;
    public int MaxCombo;
    public int DamageTaken;

    /// <summary>ボス戦で、ボスのHPが半分以下になって怒っているか。</summary>
    public bool IsBossEnraged;

    /// <summary>クリア評価。<see cref="RunPhase.StageClear"/> になったときに決まる。</summary>
    public DungeonRank Rank;

    /// <summary>このランで取得したカード。</summary>
    public UpgradeStackCounts Cards;

    /// <summary>残りの引き直し回数と、このランで引き直した回数。</summary>
    public int RerollsLeft;
    public int RerollsUsed;

    /// <summary>並んでいる3枚。<see cref="RunPhase.Draft"/> の間だけ有効で、それ以外は <see cref="UpgradeId.None"/>。</summary>
    public UpgradeId Draft0;
    public UpgradeId Draft1;
    public UpgradeId Draft2;

    /// <summary>強化カードの選択を待っているか。</summary>
    public readonly bool IsAwaitingDraft => Phase == RunPhase.Draft;

    /// <summary>クリアか敗北で決着したか。</summary>
    public readonly bool IsFinished => Phase is RunPhase.StageClear or RunPhase.GameOver;

    /// <summary>並んでいるカード（0〜2）。範囲外なら <see cref="UpgradeId.None"/>。</summary>
    public readonly UpgradeId GetDraftCard(int slot) => slot switch
    {
        0 => Draft0,
        1 => Draft1,
        2 => Draft2,
        _ => UpgradeId.None,
    };
}

/// <summary>ある時点のランの全状態。<see cref="CopyFrom"/> で保存も復元もできる。</summary>
public sealed class RunSnapshot
{
    public FighterState[] Fighters { get; } = new FighterState[RunRules.FighterCount];

    public ProjectileState[] Projectiles { get; } = new ProjectileState[CombatWorld.MaxProjectiles];

    public EnemyAiState[] MinionAi { get; } = new EnemyAiState[RunRules.MinionCount];

    public BossAiState BossAi;
    public WorldState World = new();
    public RunState Run;

    /// <summary>全状態を写し取る。</summary>
    public void CopyFrom(RunSnapshot source)
    {
        source.Fighters.CopyTo(Fighters, 0);
        source.Projectiles.CopyTo(Projectiles, 0);
        source.MinionAi.CopyTo(MinionAi, 0);
        BossAi = source.BossAi;
        World = source.World;
        Run = source.Run;
    }

    /// <summary>全状態から求めたチェックサム（FNV-1a 32bit）。</summary>
    public uint ComputeChecksum()
    {
        var hasher = new StateHasher();
        foreach (ref readonly var fighter in Fighters.AsSpan())
        {
            hasher.Add(fighter);
        }

        foreach (ref readonly var projectile in Projectiles.AsSpan())
        {
            hasher.Add(projectile);
        }

        foreach (ref readonly var ai in MinionAi.AsSpan())
        {
            hasher.Add(ai);
        }

        hasher.Add(BossAi);
        hasher.Add(World);
        hasher.Add(Run);
        return hasher.Value;
    }
}
