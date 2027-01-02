namespace Els.Sim;

/// <summary>強化カード1種類の定義（不変）。効果の数値は <see cref="BuildModifiers.Create"/> が持つ。</summary>
public sealed record UpgradeCardDef
{
    public required UpgradeId Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public required UpgradeRarity Rarity { get; init; }

    /// <summary>この武器のときだけ抽選に出る。null なら共通カード。</summary>
    public WeaponKind? Weapon { get; init; }

    /// <summary>1ラン中に重ねて取れる枚数。</summary>
    public int MaxStacks { get; init; } = 1;
}

/// <summary>全強化カードと、3択の抽選。</summary>
public static class UpgradeCatalog
{
    /// <summary>1回の抽選で並ぶカードの枚数。</summary>
    public const int DraftSize = 3;

    /// <summary>武器特化カードの重みに足す分。種類の少ない特化カードも自然に混ざるようにする。</summary>
    private const int WeaponCardWeightBonus = 4;

    /// <summary>並びは <see cref="UpgradeId"/> の順（<see cref="UpgradeId.None"/> は含まない）。</summary>
    private static readonly UpgradeCardDef[] Cards =
    [
        new() { Id = UpgradeId.PowerCrest, DisplayName = "剛力の紋章", Description = "与ダメージ +20%", Rarity = UpgradeRarity.Common, MaxStacks = 3 },
        new() { Id = UpgradeId.ManaSpring, DisplayName = "魔力の湧水", Description = "MP自然回復 +1.2/秒、MP回収 +25%", Rarity = UpgradeRarity.Common, MaxStacks = 3 },
        new() { Id = UpgradeId.GaleFeather, DisplayName = "疾風の羽根", Description = "移動・ダッシュ速度 +12%、スキルCD -15%", Rarity = UpgradeRarity.Common, MaxStacks = 2 },
        new() { Id = UpgradeId.GuardCrystal, DisplayName = "守護の結晶", Description = "最大HP +60（即時回復）、被ダメージ -15%", Rarity = UpgradeRarity.Common, MaxStacks = 3 },
        new() { Id = UpgradeId.ArmorBreaker, DisplayName = "アーマーブレイカー", Description = "スーパーアーマー中の敵への与ダメージ +50%", Rarity = UpgradeRarity.Rare, MaxStacks = 2 },
        new() { Id = UpgradeId.ComboMastery, DisplayName = "連撃の極意", Description = "10コンボ以上で与ダメージ +35%", Rarity = UpgradeRarity.Rare, MaxStacks = 2 },
        new() { Id = UpgradeId.VampiricEdge, DisplayName = "吸血の刃", Description = "敵の撃破でHP 25回復、15コンボごとにHP 10回復", Rarity = UpgradeRarity.Rare, MaxStacks = 2 },
        new() { Id = UpgradeId.SkyWalker, DisplayName = "スカイウォーカー", Description = "空中ジャンプ回数 +1、空中攻撃の与ダメージ +25%", Rarity = UpgradeRarity.Rare, MaxStacks = 2 },
        new() { Id = UpgradeId.Overdrive, DisplayName = "オーバードライブ", Description = "全スキルCD -30%、スキルの与ダメージ +30%", Rarity = UpgradeRarity.Epic },
        new() { Id = UpgradeId.IronGreatsword, DisplayName = "剛剣の構え", Description = "地上の強攻撃にスーパーアーマー付与、強攻撃の与ダメージ +25%", Rarity = UpgradeRarity.Rare, Weapon = WeaponKind.Greatsword },
        new() { Id = UpgradeId.WideSlash, DisplayName = "斬撃波増幅", Description = "Z4・X3・スキルの判定幅 +30%、与ダメージ +30%", Rarity = UpgradeRarity.Epic, Weapon = WeaponKind.Greatsword },
        new() { Id = UpgradeId.TripleShot, DisplayName = "トリプルショット", Description = "強攻撃の矢が上下±10°の3方向へ同時に飛ぶ", Rarity = UpgradeRarity.Epic, Weapon = WeaponKind.Bow },
        new() { Id = UpgradeId.PiercingPrecision, DisplayName = "精密貫通", Description = "全ての矢が貫通、射程 +4m、レールスティンガーの溜め速度2倍", Rarity = UpgradeRarity.Rare, Weapon = WeaponKind.Bow },
        new() { Id = UpgradeId.TwinFire, DisplayName = "ツインファイア", Description = "強攻撃のファイアボールが2連発になり、射程 +3m", Rarity = UpgradeRarity.Epic, Weapon = WeaponKind.Staff },
        new() { Id = UpgradeId.DeepMeditation, DisplayName = "深淵の瞑想", Description = "集中モードが0.7秒で発動しMP回復5倍、テレポート直後3秒間 与ダメージ +40%", Rarity = UpgradeRarity.Rare, Weapon = WeaponKind.Staff },
    ];

    public static IReadOnlyList<UpgradeCardDef> All { get; } = Array.AsReadOnly(Cards);

    public static UpgradeCardDef Get(UpgradeId id) =>
        id is > UpgradeId.None && (int)id <= Cards.Length
            ? Cards[(int)id - 1]
            : throw new ArgumentOutOfRangeException(nameof(id), id, null);

    /// <summary>
    /// 武器に合う特化カードと共通カードから、重複のない3枚を抽選する。結果は引数だけで決まる。
    /// 上限まで取ったカードは出ない。候補が足りない枠は <see cref="UpgradeId.None"/> になる。
    /// </summary>
    /// <param name="minimumRarity">これより希少度の低いカードは出さない。</param>
    public static void RollDraft(
        uint seed, WeaponKind weapon, in UpgradeStackCounts owned, out UpgradeId c0, out UpgradeId c1, out UpgradeId c2,
        UpgradeRarity minimumRarity = UpgradeRarity.Common)
    {
        Span<int> weights = stackalloc int[Cards.Length];
        var total = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] = Cards[i].Rarity >= minimumRarity ? GetWeight(Cards[i], weapon, owned) : 0;
            total += weights[i];
        }

        c0 = Draw(ref seed, weights, ref total);
        c1 = Draw(ref seed, weights, ref total);
        c2 = Draw(ref seed, weights, ref total);
    }

    /// <summary>抽選に出せるカードが1枚でも残っているか。</summary>
    public static bool HasAvailable(WeaponKind weapon, in UpgradeStackCounts owned)
    {
        foreach (var card in Cards)
        {
            if (GetWeight(card, weapon, owned) > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static int GetWeight(UpgradeCardDef card, WeaponKind weapon, in UpgradeStackCounts owned)
    {
        if ((card.Weapon is { } required && required != weapon) || owned[card.Id] >= card.MaxStacks)
        {
            return 0;
        }

        var weight = card.Rarity switch
        {
            UpgradeRarity.Common => 10,
            UpgradeRarity.Rare => 7,
            _ => 4,
        };
        return card.Weapon is null ? weight : weight + WeaponCardWeightBonus;
    }

    /// <summary>重みに従って1枚引き、次からは出ないよう重みを 0 にする。</summary>
    private static UpgradeId Draw(ref uint seed, Span<int> weights, ref int total)
    {
        if (total <= 0)
        {
            return UpgradeId.None;
        }

        var roll = (int)(NextRandom(ref seed) % (uint)total);
        var index = 0;
        while (roll >= weights[index])
        {
            roll -= weights[index++];
        }

        total -= weights[index];
        weights[index] = 0;
        return Cards[index].Id;
    }

    /// <summary>SplitMix32。どの環境でも同じ列になる。</summary>
    internal static uint NextRandom(ref uint state)
    {
        state += 0x9E3779B9;
        return Mix(state);
    }

    /// <summary>近い値同士でも、結果が似ないようによく混ぜる。</summary>
    internal static uint Mix(uint value)
    {
        value = (value ^ (value >> 16)) * 0x85EBCA6B;
        value = (value ^ (value >> 13)) * 0xC2B2AE35;
        return value ^ (value >> 16);
    }
}
