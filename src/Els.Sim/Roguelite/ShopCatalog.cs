namespace Els.Sim;

/// <summary>ショップの時間帯。チャプターで決まり、品揃えと価格が変わる。</summary>
public enum ShopTimeOfDay : byte
{
    /// <summary>CH.1。通常営業。</summary>
    Day,

    /// <summary>CH.2。全品割引のセール。</summary>
    Evening,

    /// <summary>CH.3 以降。高価だが、高レアのカードと一括強化だけが並ぶ。</summary>
    Night,
}

/// <summary>ショップの商品の種別。</summary>
public enum ShopItemKind : byte
{
    UpgradeCard,
    SkillUpgrade,
    Heal,
}

/// <summary>ショップに並ぶ商品1つ（不変）。</summary>
public sealed record ShopItemDef
{
    /// <summary>棚の位置（0〜<see cref="ShopCatalog.SlotCount"/>-1）。<see cref="RunState.ShopPurchasedMask"/> のビットの位置でもある。</summary>
    public required int Slot { get; init; }
    public required ShopItemKind Kind { get; init; }

    /// <summary>時間帯の倍率を掛けた、実際に払うコイン。</summary>
    public required int Price { get; init; }

    /// <summary>昼の価格。</summary>
    public required int OriginalPrice { get; init; }

    /// <summary><see cref="ShopItemKind.UpgradeCard"/> のカード。それ以外は <see cref="UpgradeId.None"/>。</summary>
    public UpgradeId CardId { get; init; }

    /// <summary><see cref="ShopItemKind.SkillUpgrade"/> の対象のスキル枠（0〜3）。それ以外は -1。</summary>
    public int SkillSlot { get; init; } = -1;

    /// <summary><see cref="ShopItemKind.SkillUpgrade"/> で上がるレベル。</summary>
    public int SkillLevels { get; init; }

    public bool IsDiscounted => Price < OriginalPrice;
}

/// <summary>ショップの品揃えと価格。結果は引数だけで決まる。</summary>
public static class ShopCatalog
{
    /// <summary>棚の数と、カード以外の商品の位置。カードは 0 から <see cref="UpgradeCatalog.DraftSize"/> 枚並ぶ。</summary>
    public const int SlotCount = UpgradeCatalog.DraftSize + 2;
    public const int SkillUpgradeSlot = UpgradeCatalog.DraftSize;
    public const int HealSlot = UpgradeCatalog.DraftSize + 1;

    /// <summary>スキル強化1レベルと回復の、昼の価格。</summary>
    public const int SkillLevelPrice = 40;
    public const int HealPrice = 20;

    /// <summary>突破報酬のカード抽選と、同じ並びにならないようにする値。</summary>
    private const uint SeedSalt = 0x53484F50;

    public static ShopTimeOfDay GetTimeOfDay(int chapter) => chapter switch
    {
        <= 1 => ShopTimeOfDay.Day,
        2 => ShopTimeOfDay.Evening,
        _ => ShopTimeOfDay.Night,
    };

    /// <summary>昼の価格に対する割合（%）。</summary>
    public static int GetPricePercent(ShopTimeOfDay time) => time switch
    {
        ShopTimeOfDay.Evening => 60,
        ShopTimeOfDay.Night => 150,
        _ => 100,
    };

    /// <summary>カードの昼の価格。</summary>
    public static int GetCardPrice(UpgradeRarity rarity) => rarity switch
    {
        UpgradeRarity.Common => 20,
        UpgradeRarity.Rare => 40,
        _ => 60,
    };

    /// <summary>今のショップに並んでいる商品。買った物も含み、買い物をしても並びは変わらない。</summary>
    public static ShopItemDef[] GetStock(in RunState run, WeaponKind weapon)
    {
        Span<byte> levels = stackalloc byte[SkillTable.SlotCount];
        for (var slot = 0; slot < levels.Length; slot++)
        {
            levels[slot] = (byte)run.GetShopEntrySkillLevel(slot);
        }

        return GetStock(run.Seed, run.Floor, run.Chapter, weapon, run.ShopEntryCards, levels);
    }

    /// <summary>
    /// カード3枚・スキル強化・回復を、棚の順に並べる。カードの候補が足りない棚と、全スキルが上限のときの強化の棚は、空けて飛ばす。
    /// </summary>
    /// <param name="ownedCards">入店した時点で持っているカード。</param>
    /// <param name="skillLevels">入店した時点の、スキル枠ごとの強化レベル。</param>
    public static ShopItemDef[] GetStock(
        uint seed, int floor, int chapter, WeaponKind weapon, in UpgradeStackCounts ownedCards, ReadOnlySpan<byte> skillLevels)
    {
        var time = GetTimeOfDay(chapter);
        var shopSeed = UpgradeCatalog.Mix(seed + UpgradeCatalog.Mix(SeedSalt + (uint)floor));
        var items = new List<ShopItemDef>(SlotCount);

        var minimumRarity = time == ShopTimeOfDay.Night ? UpgradeRarity.Rare : UpgradeRarity.Common;
        Span<UpgradeId> cards = stackalloc UpgradeId[UpgradeCatalog.DraftSize];
        UpgradeCatalog.RollDraft(shopSeed, weapon, ownedCards, out cards[0], out cards[1], out cards[2], minimumRarity);
        for (var i = 0; i < cards.Length; i++)
        {
            if (cards[i] != UpgradeId.None)
            {
                items.Add(Create(i, ShopItemKind.UpgradeCard, GetCardPrice(UpgradeCatalog.Get(cards[i]).Rarity), time) with { CardId = cards[i] });
            }
        }

        var (skillSlot, gain) = PickSkill(UpgradeCatalog.Mix(shopSeed + 1), skillLevels, time == ShopTimeOfDay.Night ? 2 : 1);
        if (gain > 0)
        {
            items.Add(Create(SkillUpgradeSlot, ShopItemKind.SkillUpgrade, SkillLevelPrice * gain, time) with { SkillSlot = skillSlot, SkillLevels = gain });
        }

        items.Add(Create(HealSlot, ShopItemKind.Heal, HealPrice, time));
        return [.. items];
    }

    /// <summary>買うと何かが変わるか。HPもMPも満タンのときの回復と、スキルを付けていない枠の強化は、コインの無駄になるので売らない。</summary>
    public static bool IsUseful(ShopItemDef item, FighterSpec spec, in FighterState player) => item.Kind switch
    {
        ShopItemKind.SkillUpgrade => spec.Skills[item.SkillSlot] is not null,
        ShopItemKind.Heal => player.Hp < spec.MaxHp || player.Mp < spec.MaxMp,
        _ => true,
    };

    private static ShopItemDef Create(int slot, ShopItemKind kind, int basePrice, ShopTimeOfDay time) => new()
    {
        Slot = slot,
        Kind = kind,
        Price = basePrice * GetPricePercent(time) / 100,
        OriginalPrice = basePrice,
    };

    /// <summary>上がるレベルが最も多い枠の中から、1つを選ぶ。全枠が上限なら、上がるレベルは 0。</summary>
    private static (int Slot, int Gain) PickSkill(uint random, ReadOnlySpan<byte> levels, int maxGain)
    {
        Span<int> candidates = stackalloc int[levels.Length];
        var (count, best) = (0, 0);
        for (var slot = 0; slot < levels.Length; slot++)
        {
            var gain = Math.Min(RunState.MaxSkillUpgradeLevel - levels[slot], maxGain);
            if (gain > best)
            {
                (count, best) = (0, gain);
            }

            if (gain > 0 && gain == best)
            {
                candidates[count++] = slot;
            }
        }

        return count == 0 ? (-1, 0) : (candidates[(int)(random % (uint)count)], best);
    }
}
