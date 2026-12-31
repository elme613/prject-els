namespace Els.Sim;

/// <summary>恒久強化の種類。</summary>
public enum MetaUpgradeKind : byte
{
    Hp,
    Attack,
    Mp,
    Reroll,
}

/// <summary>恒久強化のレベル。</summary>
public readonly record struct MetaUpgrades
{
    /// <summary>最大HP・攻撃力・初期MPの最大レベル。</summary>
    public const int MaxStatLevel = 5;
    public const int MaxRerollLevel = 2;

    public int HpLevel { get; init; }
    public int AttackLevel { get; init; }
    public int MpLevel { get; init; }
    public int RerollLevel { get; init; }

    public int this[MetaUpgradeKind kind] => kind switch
    {
        MetaUpgradeKind.Hp => HpLevel,
        MetaUpgradeKind.Attack => AttackLevel,
        MetaUpgradeKind.Mp => MpLevel,
        MetaUpgradeKind.Reroll => RerollLevel,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static int GetMaxLevel(MetaUpgradeKind kind) => kind == MetaUpgradeKind.Reroll ? MaxRerollLevel : MaxStatLevel;

    internal MetaUpgrades Increment(MetaUpgradeKind kind) => kind switch
    {
        MetaUpgradeKind.Hp => this with { HpLevel = HpLevel + 1 },
        MetaUpgradeKind.Attack => this with { AttackLevel = AttackLevel + 1 },
        MetaUpgradeKind.Mp => this with { MpLevel = MpLevel + 1 },
        MetaUpgradeKind.Reroll => this with { RerollLevel = RerollLevel + 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}

/// <summary>ランをまたいで残る成長の全状態。値型で、保存するときはプロパティをそのまま書き出せる。</summary>
public readonly record struct MetaProgress
{
    public MetaProgress()
    {
    }

    public int Level { get; init; } = 1;

    /// <summary>今のレベルになってから溜めた経験値。</summary>
    public int Exp { get; init; }
    public int Shards { get; init; }
    public MetaUpgrades Upgrades { get; init; }
    public UnlockSet Unlocks { get; init; }

    // --- 記録 ---
    public int TotalRuns { get; init; }
    public int ClearCount { get; init; }

    /// <summary>最速クリアのティック数。未クリアなら 0。</summary>
    public int BestClearTicks { get; init; }
    public int BestCombo { get; init; }
    public int BestFloor { get; init; }
}
