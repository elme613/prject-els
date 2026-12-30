using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.Data;

/// <summary>
/// オプションで変えた内容（音量・ミュート、着せ替え、武器、練習・デバッグのスイッチ）の保存。
/// キー割り当ては <see cref="KeyBindings"/>、スキル配置は <see cref="SkillLoadouts"/> が別に持つ。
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
    public WeaponKind Weapon { get; set; } = WeaponKind.Greatsword;

    /// <summary>保存済みの着せ替え。まだ保存されていなければ null（そのときはランダムな見た目で始める）。</summary>
    public ChibiAppearance? Appearance { get; set; }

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
        Weapon = (WeaponKind)config.GetValue("player", "weapon", (int)Weapon).AsInt32();
        if (config.HasSectionKey("appearance", "hat"))
        {
            Appearance = new ChibiAppearance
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
        config.SetValue("player", "weapon", (int)Weapon);
        if (Appearance is { } look)
        {
            config.SetValue("appearance", "hat", (int)look.Hat);
            config.SetValue("appearance", "hair", (int)look.Hair);
            config.SetValue("appearance", "outfit", (int)look.Outfit);
            config.SetValue("appearance", "glove", (int)look.Glove);
            config.SetValue("appearance", "face", (int)look.Face);
            SaveColor(config, "skin", look.SkinColor);
            SaveColor(config, "hair_color", look.HairColor);
            SaveColor(config, "hat_color", look.HatColor);
            SaveColor(config, "hat_accent", look.HatAccentColor);
            SaveColor(config, "top", look.TopColor);
            SaveColor(config, "bottom", look.BottomColor);
            SaveColor(config, "shoe", look.ShoeColor);
            SaveColor(config, "shoe_accent", look.ShoeAccentColor);
            SaveColor(config, "lace", look.LaceColor);
            SaveColor(config, "glove_color", look.GloveColor);
        }

        if (config.Save(ConfigPath) is var error and not Error.Ok)
        {
            GD.PushWarning($"オプションを保存できませんでした: {error}");
        }
    }

    private static Color LoadColor(ConfigFile config, string key) =>
        Color.FromHtml(config.GetValue("appearance", key, "ffffff").AsString());

    private static void SaveColor(ConfigFile config, string key, Color color) =>
        config.SetValue("appearance", key, color.ToHtml());
}
