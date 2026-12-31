namespace Els.Sim;

/// <summary>1ランの戦績。報酬の計算に使う。</summary>
public readonly record struct RunResult
{
    public WeaponKind Weapon { get; init; }

    /// <summary>エリアボスを撃破してクリアしたか。</summary>
    public bool Cleared { get; init; }

    /// <summary>到達したステージの通し番号（1〜<see cref="RunRules.FloorCount"/>）。</summary>
    public int FloorReached { get; init; }
    public int EnemiesDefeated { get; init; }
    public int MaxCombo { get; init; }

    /// <summary>ラン中のイベントで得たシャード。</summary>
    public int BonusShards { get; init; }
    public int DamageTaken { get; init; }
    public int ElapsedTicks { get; init; }

    /// <summary>クリア評価。クリアしていなければ意味を持たない。</summary>
    public DungeonRank Rank { get; init; }
}

/// <summary>ランの報酬と、それを受け取った後の成長の状態。</summary>
public readonly record struct RunReward
{
    public int ExpGained { get; init; }
    public int ShardsGained { get; init; }
    public int LevelsGained { get; init; }

    /// <summary>このランの実績で新しく解放されたもの。</summary>
    public UnlockSet NewUnlocks { get; init; }

    public MetaProgress After { get; init; }
}

/// <summary>ランの報酬・レベルアップ・シャードの使い道を決める純粋関数。</summary>
public static class MetaRules
{
    public const int MaxLevel = 50;

    /// <summary>報酬に数えるコンボ数の上限。</summary>
    private const int RewardComboCap = 50;

    /// <summary>次のレベルに必要な経験値。最大レベルでは 0。</summary>
    public static int GetExpToNextLevel(int level) => level >= MaxLevel ? 0 : 100 + ((level - 1) * 50);

    /// <summary>次のレベルへ強化するのに必要なシャード。最大レベルなら null。</summary>
    public static int? GetUpgradeCost(MetaUpgradeKind kind, int currentLevel) =>
        currentLevel >= MetaUpgrades.GetMaxLevel(kind) ? null
        : (kind == MetaUpgradeKind.Reroll ? 100 : 30) * (currentLevel + 1);

    /// <summary>
    /// 終わったランの報酬をまとめて計算する。敗北でも、到達ステージ・撃破数・最大コンボの分は受け取れる。
    /// 状態を持たないので、<see cref="RunReward.After"/> を保存するのは1ランにつき1回だけにする。
    /// </summary>
    public static RunReward ResolveRunReward(in MetaProgress before, in RunResult result)
    {
        var combo = Math.Min(result.MaxCombo, RewardComboCap);
        var exp = (result.FloorReached * 20) + (result.EnemiesDefeated * 8) + (combo * 2);
        var shards = (result.FloorReached * 6) + (result.EnemiesDefeated * 2) + (combo / 5) + result.BonusShards;
        if (result.Cleared)
        {
            var (rankExp, rankShards) = result.Rank switch
            {
                DungeonRank.S => (100, 20),
                DungeonRank.A => (50, 10),
                DungeonRank.B => (20, 5),
                _ => (0, 0),
            };
            exp += 100 + rankExp;
            shards += 30 + rankShards;
        }

        var level = before.Level;
        var restExp = before.Exp + exp;
        while (level < MaxLevel && restExp >= GetExpToNextLevel(level))
        {
            restExp -= GetExpToNextLevel(level);
            level++;
        }

        var unlocks = before.Unlocks;
        for (var id = UnlockId.HatCrown; id <= UnlockId.WeaponSkinGold; id++)
        {
            if (UnlockCatalog.IsAchieved(id, result, level))
            {
                unlocks = unlocks.With(id);
            }
        }

        var isBestTime = result.Cleared && (before.BestClearTicks == 0 || result.ElapsedTicks < before.BestClearTicks);
        return new RunReward
        {
            ExpGained = exp,
            ShardsGained = shards,
            LevelsGained = level - before.Level,
            NewUnlocks = new UnlockSet(unlocks.Bits & ~before.Unlocks.Bits),
            After = before with
            {
                Level = level,
                Exp = level >= MaxLevel ? 0 : restExp,
                Shards = before.Shards + shards,
                Unlocks = unlocks,
                TotalRuns = before.TotalRuns + 1,
                ClearCount = before.ClearCount + (result.Cleared ? 1 : 0),
                BestClearTicks = isBestTime ? result.ElapsedTicks : before.BestClearTicks,
                BestCombo = Math.Max(before.BestCombo, result.MaxCombo),
                BestFloor = Math.Max(before.BestFloor, result.FloorReached),
            },
        };
    }

    /// <summary>シャードを払って恒久強化を1レベル上げる。</summary>
    /// <returns>シャードが足りないか、最大レベルなら false で、何も変えない。</returns>
    public static bool TryBuyUpgrade(ref MetaProgress meta, MetaUpgradeKind kind)
    {
        if (GetUpgradeCost(kind, meta.Upgrades[kind]) is not { } cost || meta.Shards < cost)
        {
            return false;
        }

        meta = meta with { Shards = meta.Shards - cost, Upgrades = meta.Upgrades.Increment(kind) };
        return true;
    }

    /// <summary>シャードを払ってレアパーツを解放する。</summary>
    /// <returns>シャードが足りないか、解放済みなら false で、何も変えない。</returns>
    public static bool TryBuyUnlock(ref MetaProgress meta, UnlockId id)
    {
        var cost = UnlockCatalog.Get(id).ShardCost;
        if (meta.Unlocks.Contains(id) || meta.Shards < cost)
        {
            return false;
        }

        meta = meta with { Shards = meta.Shards - cost, Unlocks = meta.Unlocks.With(id) };
        return true;
    }
}
