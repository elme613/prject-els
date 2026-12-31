using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.Data;

/// <summary>
/// オプションで変えた内容（音量・ミュート、練習・デバッグのスイッチ）の保存。
/// キー割り当ては <see cref="KeyBindings"/>、スキル配置は <see cref="SkillLoadouts"/>、武器と見た目は <see cref="SaveManager"/> が別に持つ。
/// </summary>
public sealed class GameOptions
{
    private const string ConfigPath = "user://options.cfg";

    public float BgmVolume { get; set; } = 1f;
    public float SeVolume { get; set; } = 1f;
    public bool Muted { get; set; }
    public bool ZeroCooldowns { get; set; }
    public bool InfiniteHpMp { get; set; }
    public bool EnemyAiEnabled { get; set; } = true;

    // --- セーブデータを分ける前の版が、ここに保存していた武器と見た目。引き継ぐために読むだけで、もう書き出さない ---
    public WeaponKind LegacyWeapon { get; private set; } = WeaponKind.Greatsword;

    /// <summary>以前の版で保存した見た目。なければ null。</summary>
    public ChibiAppearance? LegacyAppearance { get; private set; }

    public void Load()
    {
        var config = new ConfigFile();
        if (config.Load(ConfigPath) != Error.Ok)
        {
            return;
        }

        BgmVolume = (float)config.GetValue("audio", "bgm_volume", BgmVolume).AsDouble();
        SeVolume = (float)config.GetValue("audio", "se_volume", SeVolume).AsDouble();
        Muted = config.GetValue("audio", "muted", Muted).AsBool();
        ZeroCooldowns = config.GetValue("practice", "zero_cooldowns", ZeroCooldowns).AsBool();
        InfiniteHpMp = config.GetValue("practice", "infinite_hp_mp", InfiniteHpMp).AsBool();
        EnemyAiEnabled = config.GetValue("practice", "enemy_ai", EnemyAiEnabled).AsBool();
        LegacyWeapon = (WeaponKind)Mathf.Clamp(config.GetValue("player", "weapon", 0).AsInt32(), 0, (int)WeaponKind.Staff);
        if (config.HasSectionKey("appearance", "hat"))
        {
            LegacyAppearance = new ChibiAppearance
            {
                Hat = (HatStyle)config.GetValue("appearance", "hat", 0).AsInt32(),
                Hair = (HairStyle)config.GetValue("appearance", "hair", 0).AsInt32(),
                Outfit = (OutfitStyle)config.GetValue("appearance", "outfit", 0).AsInt32(),
                Glove = (GloveStyle)config.GetValue("appearance", "glove", 0).AsInt32(),
                Face = (FaceStyle)config.GetValue("appearance", "face", 0).AsInt32(),
                SkinColor = LoadColor(config, "skin"),
                HairColor = LoadColor(config, "hair_color"),
                HatColor = LoadColor(config, "hat_color"),
                HatAccentColor = LoadColor(config, "hat_accent"),
                TopColor = LoadColor(config, "top"),
                BottomColor = LoadColor(config, "bottom"),
                ShoeColor = LoadColor(config, "shoe"),
                ShoeAccentColor = LoadColor(config, "shoe_accent"),
                LaceColor = LoadColor(config, "lace"),
                GloveColor = LoadColor(config, "glove_color"),
            };
        }
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("audio", "bgm_volume", BgmVolume);
        config.SetValue("audio", "se_volume", SeVolume);
        config.SetValue("audio", "muted", Muted);
        config.SetValue("practice", "zero_cooldowns", ZeroCooldowns);
        config.SetValue("practice", "infinite_hp_mp", InfiniteHpMp);
        config.SetValue("practice", "enemy_ai", EnemyAiEnabled);
        if (config.Save(ConfigPath) is var error and not Error.Ok)
        {
            GD.PushWarning($"オプションを保存できませんでした: {error}");
        }
    }

    private static Color LoadColor(ConfigFile config, string key) =>
        Color.FromHtml(config.GetValue("appearance", key, "ffffff").AsString());
}
