using System;
using Els.Game.Character;
using Els.Sim;
using Godot;
using Godot.Collections;

namespace Els.Game.Data;

/// <summary>
/// ランをまたいで残るセーブデータ（成長・選択中の武器・見た目）。読み込んだ値はすべて範囲を確かめ、壊れていれば初期データで始める。
/// 音量などの設定は <see cref="GameOptions"/> が別に持つ。
/// </summary>
public sealed class SaveManager
{
    private const string SavePath = "user://save_data.json";

    /// <summary>書いている途中で落ちても元のデータが残るよう、先にこちらへ書いてから置き換える。</summary>
    private const string TemporaryPath = "user://save_data.tmp";

    /// <summary>読めなかったデータの退避先。</summary>
    private const string BrokenPath = "user://save_data.broken.json";
    private const int Version = 1;

    private SaveManager()
    {
    }

    public MetaProgress Meta { get; set; } = new();
    public WeaponKind Weapon { get; set; } = WeaponKind.Greatsword;
    public ChibiAppearance Appearance { get; set; } = ChibiPresets.Default;

    /// <summary>保存済みのデータがあるか。</summary>
    public bool HasSave { get; private set; }

    /// <summary>練習用に、レアパーツをすべて使えるようにするか。保存はしない。</summary>
    public bool UnlockAllCosmetics { get; private set; }

    /// <summary>今使えるレアパーツ。</summary>
    public UnlockSet Unlocks => UnlockAllCosmetics ? CosmeticUnlocks.All : Meta.Unlocks;

    /// <summary>
    /// セーブデータを読み込む。まだなければ、以前の版がオプションに保存していた武器と見た目を引き継ぎ、それもなければランダムな見た目で始める。
    /// </summary>
    public static SaveManager Load(GameOptions options)
    {
        var save = new SaveManager();
        if (FileAccess.FileExists(SavePath))
        {
            if (save.TryRead(FileAccess.GetFileAsString(SavePath)))
            {
                save.HasSave = true;
                return save;
            }

            // 次の保存で上書きして失わないよう、読めなかったデータを残しておく。
            GD.PushWarning($"セーブデータを読めなかったため、初期データで始めます。元のデータ: {ProjectSettings.GlobalizePath(BrokenPath)}");
            DirAccess.CopyAbsolute(SavePath, BrokenPath);
            save = new SaveManager();
        }

        save.Appearance = ChibiAppearance.CreateRandom(new Random(), save.Meta);
        if (options.LegacyAppearance is { } appearance)
        {
            save.Appearance = appearance;
            save.Weapon = options.LegacyWeapon;
            save.Save();
        }

        return save;
    }

    /// <summary>レアパーツの一時解放を切り替える。戻すときは、未解放のパーツを外した見た目に直す。</summary>
    public void SetUnlockAllCosmetics(bool unlockAll)
    {
        UnlockAllCosmetics = unlockAll;
        Appearance = CosmeticUnlocks.RemoveLocked(Appearance, Unlocks);
    }

    public void Save()
    {
        var data = new Dictionary
        {
            ["version"] = Version,
            ["meta"] = new Dictionary
            {
                ["level"] = Meta.Level,
                ["exp"] = Meta.Exp,
                ["shards"] = Meta.Shards,
                ["hp_level"] = Meta.Upgrades.HpLevel,
                ["attack_level"] = Meta.Upgrades.AttackLevel,
                ["mp_level"] = Meta.Upgrades.MpLevel,
                ["reroll_level"] = Meta.Upgrades.RerollLevel,
                ["unlocks"] = Meta.Unlocks.Bits,
                ["total_runs"] = Meta.TotalRuns,
                ["clear_count"] = Meta.ClearCount,
                ["best_clear_ticks"] = Meta.BestClearTicks,
                ["best_combo"] = Meta.BestCombo,
                ["best_floor"] = Meta.BestFloor,
            },
            ["weapon"] = (int)Weapon,
            ["appearance"] = WriteAppearance(Appearance),
        };

        using (var file = FileAccess.Open(TemporaryPath, FileAccess.ModeFlags.Write))
        {
            if (file is null || !file.StoreString(Json.Stringify(data, "  ")))
            {
                GD.PushWarning($"セーブデータを書き込めませんでした: {FileAccess.GetOpenError()}");
                return;
            }
        }

        if (DirAccess.RenameAbsolute(TemporaryPath, SavePath) is var error and not Error.Ok)
        {
            GD.PushWarning($"セーブデータを保存できませんでした: {error}");
            return;
        }

        HasSave = true;
    }

    private bool TryRead(string text)
    {
        using var json = new Json();
        if (json.Parse(text) != Error.Ok || json.Data.VariantType != Variant.Type.Dictionary)
        {
            return false;
        }

        var data = json.Data.AsGodotDictionary();
        if (ReadInt(data, "version") != Version
            || !TryGetDictionary(data, "meta", out var meta)
            || !TryGetDictionary(data, "appearance", out var appearance))
        {
            return false;
        }

        var level = Math.Clamp(ReadInt(meta, "level"), 1, MetaRules.MaxLevel);
        Meta = new MetaProgress
        {
            Level = level,
            Exp = Math.Clamp(ReadInt(meta, "exp"), 0, Math.Max(MetaRules.GetExpToNextLevel(level) - 1, 0)),
            Shards = ReadCount(meta, "shards"),
            Upgrades = new MetaUpgrades
            {
                HpLevel = Math.Clamp(ReadInt(meta, "hp_level"), 0, MetaUpgrades.MaxStatLevel),
                AttackLevel = Math.Clamp(ReadInt(meta, "attack_level"), 0, MetaUpgrades.MaxStatLevel),
                MpLevel = Math.Clamp(ReadInt(meta, "mp_level"), 0, MetaUpgrades.MaxStatLevel),
                RerollLevel = Math.Clamp(ReadInt(meta, "reroll_level"), 0, MetaUpgrades.MaxRerollLevel),
            },
            Unlocks = new UnlockSet((uint)ReadCount(meta, "unlocks") & CosmeticUnlocks.All.Bits),
            TotalRuns = ReadCount(meta, "total_runs"),
            ClearCount = ReadCount(meta, "clear_count"),
            BestClearTicks = ReadCount(meta, "best_clear_ticks"),
            BestCombo = ReadCount(meta, "best_combo"),
            BestFloor = Math.Clamp(ReadInt(meta, "best_floor"), 0, RunRules.FloorCount),
        };
        Weapon = ReadEnum<WeaponKind>(data, "weapon");
        Appearance = CosmeticUnlocks.RemoveLocked(ReadAppearance(appearance), Meta.Unlocks);
        return true;
    }

    private static Dictionary WriteAppearance(ChibiAppearance look) => new()
    {
        ["hat"] = (int)look.Hat,
        ["hair"] = (int)look.Hair,
        ["outfit"] = (int)look.Outfit,
        ["glove"] = (int)look.Glove,
        ["face"] = (int)look.Face,
        ["weapon_skin"] = (int)look.WeaponSkin,
        ["skin_color"] = look.SkinColor.ToHtml(false),
        ["hair_color"] = look.HairColor.ToHtml(false),
        ["hat_color"] = look.HatColor.ToHtml(false),
        ["hat_accent_color"] = look.HatAccentColor.ToHtml(false),
        ["top_color"] = look.TopColor.ToHtml(false),
        ["bottom_color"] = look.BottomColor.ToHtml(false),
        ["shoe_color"] = look.ShoeColor.ToHtml(false),
        ["shoe_accent_color"] = look.ShoeAccentColor.ToHtml(false),
        ["lace_color"] = look.LaceColor.ToHtml(false),
        ["glove_color"] = look.GloveColor.ToHtml(false),
    };

    private static ChibiAppearance ReadAppearance(Dictionary data)
    {
        var fallback = ChibiPresets.Default;
        return new ChibiAppearance
        {
            Hat = ReadEnum<HatStyle>(data, "hat"),
            Hair = ReadEnum<HairStyle>(data, "hair"),
            Outfit = ReadEnum<OutfitStyle>(data, "outfit"),
            Glove = ReadEnum<GloveStyle>(data, "glove"),
            Face = ReadEnum<FaceStyle>(data, "face"),
            WeaponSkin = ReadEnum<WeaponSkin>(data, "weapon_skin"),
            SkinColor = ReadColor(data, "skin_color", fallback.SkinColor),
            HairColor = ReadColor(data, "hair_color", fallback.HairColor),
            HatColor = ReadColor(data, "hat_color", fallback.HatColor),
            HatAccentColor = ReadColor(data, "hat_accent_color", fallback.HatAccentColor),
            TopColor = ReadColor(data, "top_color", fallback.TopColor),
            BottomColor = ReadColor(data, "bottom_color", fallback.BottomColor),
            ShoeColor = ReadColor(data, "shoe_color", fallback.ShoeColor),
            ShoeAccentColor = ReadColor(data, "shoe_accent_color", fallback.ShoeAccentColor),
            LaceColor = ReadColor(data, "lace_color", fallback.LaceColor),
            GloveColor = ReadColor(data, "glove_color", fallback.GloveColor),
        };
    }

    // --- 型の違う値は、ないものとして扱う ---
    private static bool TryGetDictionary(Dictionary data, string key, out Dictionary value)
    {
        var found = data.TryGetValue(key, out var variant) && variant.VariantType == Variant.Type.Dictionary;
        value = found ? variant.AsGodotDictionary() : [];
        return found;
    }

    private static int ReadInt(Dictionary data, string key) =>
        data.TryGetValue(key, out var value) && value.VariantType is Variant.Type.Float or Variant.Type.Int
            ? (int)Math.Clamp(value.AsDouble(), int.MinValue, int.MaxValue)
            : 0;

    private static int ReadCount(Dictionary data, string key) => Math.Max(ReadInt(data, key), 0);

    private static T ReadEnum<T>(Dictionary data, string key)
        where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var index = ReadInt(data, key);
        return index >= 0 && index < values.Length ? values[index] : default;
    }

    private static Color ReadColor(Dictionary data, string key, Color fallback) =>
        data.TryGetValue(key, out var value) && value.VariantType == Variant.Type.String && Color.HtmlIsValid(value.AsString())
            ? Color.FromHtml(value.AsString())
            : fallback;
}
