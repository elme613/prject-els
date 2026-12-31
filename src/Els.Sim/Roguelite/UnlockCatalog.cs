namespace Els.Sim;

/// <summary>解放して使うレアパーツと武器スキン。値は保存に使うので、並びを変えない。</summary>
public enum UnlockId : byte
{
    HatCrown,
    HatWitch,
    HatHalo,
    OutfitMageCloak,
    WeaponSkinCrystal,
    WeaponSkinFlame,
    WeaponSkinGold,
}

public enum UnlockCategory : byte
{
    Hat,
    Outfit,
    WeaponSkin,
}

/// <summary>解放済みの <see cref="UnlockId"/> の集合。1種類1ビットの値型で、保存では <see cref="Bits"/> だけを書き出す。</summary>
public readonly record struct UnlockSet(uint Bits)
{
    public bool Contains(UnlockId id) => (Bits & (1u << (int)id)) != 0;

    public UnlockSet With(UnlockId id) => new(Bits | (1u << (int)id));
}

/// <summary>解放対象1件の定義（不変）。実績の達成か、シャードの消費のどちらかで解放する。</summary>
public sealed record UnlockDef
{
    public required UnlockId Id { get; init; }
    public required UnlockCategory Category { get; init; }
    public required string DisplayName { get; init; }

    /// <summary>実績の条件の説明。</summary>
    public required string Condition { get; init; }
    public required int ShardCost { get; init; }
}

/// <summary>解放対象の一覧と、実績の判定。ここにない既存の着せ替えパーツは最初から使える。</summary>
public static class UnlockCatalog
{
    public const int HaloCombo = 25;
    public const int GoldSkinLevel = 5;

    /// <summary>並びは <see cref="UnlockId"/> の順。</summary>
    private static readonly UnlockDef[] Defs =
    [
        new() { Id = UnlockId.HatCrown, Category = UnlockCategory.Hat, DisplayName = "王冠", Condition = "エリアボスを初めて撃破する", ShardCost = 120 },
        new() { Id = UnlockId.HatWitch, Category = UnlockCategory.Hat, DisplayName = "魔女帽", Condition = "杖で1-3に到達する", ShardCost = 100 },
        new() { Id = UnlockId.HatHalo, Category = UnlockCategory.Hat, DisplayName = "天使の輪", Condition = "25コンボを達成する", ShardCost = 100 },
        new() { Id = UnlockId.OutfitMageCloak, Category = UnlockCategory.Outfit, DisplayName = "魔法マント", Condition = "Sランクでクリアする", ShardCost = 150 },
        new() { Id = UnlockId.WeaponSkinCrystal, Category = UnlockCategory.WeaponSkin, DisplayName = "クリスタル", Condition = "1-2に初めて到達する", ShardCost = 60 },
        new() { Id = UnlockId.WeaponSkinFlame, Category = UnlockCategory.WeaponSkin, DisplayName = "炎", Condition = "弓でエリアボスを撃破する", ShardCost = 120 },
        new() { Id = UnlockId.WeaponSkinGold, Category = UnlockCategory.WeaponSkin, DisplayName = "黄金", Condition = "レベル5に到達する", ShardCost = 180 },
    ];

    public static IReadOnlyList<UnlockDef> All { get; } = Array.AsReadOnly(Defs);

    public static UnlockDef Get(UnlockId id) =>
        (int)id < Defs.Length ? Defs[(int)id] : throw new ArgumentOutOfRangeException(nameof(id), id, null);

    /// <summary>このランの結果で、実績の条件を満たしたか。</summary>
    /// <param name="level">ランの経験値を加えた後のレベル。</param>
    public static bool IsAchieved(UnlockId id, in RunResult result, int level) => id switch
    {
        UnlockId.HatCrown => result.Cleared,
        UnlockId.HatWitch => result.Weapon == WeaponKind.Staff && result.FloorReached >= 3,
        UnlockId.HatHalo => result.MaxCombo >= HaloCombo,
        UnlockId.OutfitMageCloak => result is { Cleared: true, Rank: DungeonRank.S },
        UnlockId.WeaponSkinCrystal => result.FloorReached >= 2,
        UnlockId.WeaponSkinFlame => result is { Weapon: WeaponKind.Bow, Cleared: true },
        UnlockId.WeaponSkinGold => level >= GoldSkinLevel,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };
}
