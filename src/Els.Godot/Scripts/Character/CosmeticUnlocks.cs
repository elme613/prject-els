using System;
using Els.Sim;

namespace Els.Game.Character;

/// <summary>着せ替えパーツ・武器スキンと、解放対象（<see cref="UnlockId"/>）の対応。対応のないパーツは最初から使える。</summary>
public static class CosmeticUnlocks
{
    /// <summary>すべて解放した状態。練習用の一時解放に使う。</summary>
    public static readonly UnlockSet All = CreateAll();

    public static UnlockId? Find(HatStyle hat) => hat switch
    {
        HatStyle.Crown => UnlockId.HatCrown,
        HatStyle.Witch => UnlockId.HatWitch,
        HatStyle.Halo => UnlockId.HatHalo,
        _ => null,
    };

    public static UnlockId? Find(OutfitStyle outfit) => outfit == OutfitStyle.MageCloak ? UnlockId.OutfitMageCloak : null;

    public static UnlockId? Find(WeaponSkin skin) => skin switch
    {
        WeaponSkin.Crystal => UnlockId.WeaponSkinCrystal,
        WeaponSkin.Flame => UnlockId.WeaponSkinFlame,
        WeaponSkin.Gold => UnlockId.WeaponSkinGold,
        _ => null,
    };

    /// <summary>解放対象を身に着ける。</summary>
    public static ChibiAppearance Equip(ChibiAppearance look, UnlockId id) => id switch
    {
        UnlockId.HatCrown => look with { Hat = HatStyle.Crown },
        UnlockId.HatWitch => look with { Hat = HatStyle.Witch },
        UnlockId.HatHalo => look with { Hat = HatStyle.Halo },
        UnlockId.OutfitMageCloak => look with { Outfit = OutfitStyle.MageCloak },
        UnlockId.WeaponSkinCrystal => look with { WeaponSkin = WeaponSkin.Crystal },
        UnlockId.WeaponSkinFlame => look with { WeaponSkin = WeaponSkin.Flame },
        UnlockId.WeaponSkinGold => look with { WeaponSkin = WeaponSkin.Gold },
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };

    public static bool IsEquipped(ChibiAppearance look, UnlockId id) =>
        Find(look.Hat) == id || Find(look.Outfit) == id || Find(look.WeaponSkin) == id;

    public static bool IsAvailable(ChibiAppearance look, UnlockSet unlocks) =>
        IsAvailable(Find(look.Hat), unlocks) && IsAvailable(Find(look.Outfit), unlocks) && IsAvailable(Find(look.WeaponSkin), unlocks);

    /// <summary>まだ解放していないパーツを、最初から使えるものに置き換える。</summary>
    public static ChibiAppearance RemoveLocked(ChibiAppearance look, UnlockSet unlocks) => look with
    {
        Hat = IsAvailable(Find(look.Hat), unlocks) ? look.Hat : HatStyle.None,
        Outfit = IsAvailable(Find(look.Outfit), unlocks) ? look.Outfit : OutfitStyle.FlareDress,
        WeaponSkin = IsAvailable(Find(look.WeaponSkin), unlocks) ? look.WeaponSkin : WeaponSkin.Default,
    };

    private static bool IsAvailable(UnlockId? id, UnlockSet unlocks) => id is not { } required || unlocks.Contains(required);

    private static UnlockSet CreateAll()
    {
        var unlocks = default(UnlockSet);
        foreach (var def in UnlockCatalog.All)
        {
            unlocks = unlocks.With(def.Id);
        }

        return unlocks;
    }
}
