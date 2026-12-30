using System;
using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.Data;

/// <summary>武器ごとのスキル配置。保存と、スキル表への反映を受け持つ。</summary>
public sealed class SkillLoadouts
{
    private const string ConfigPath = "user://skills.cfg";
    // 配置の詰め方が変わったので、旧形式の保存値は読まない。
    private const string Section = "loadouts2";

    private readonly Dictionary<WeaponKind, SkillLoadout> _loadouts = new()
    {
        [WeaponKind.Greatsword] = SkillLoadout.Default,
        [WeaponKind.Bow] = SkillLoadout.Default,
        [WeaponKind.Staff] = SkillLoadout.Default,
    };

    /// <summary>配置が変わった。引数は武器種。</summary>
    public event Action<WeaponKind>? Changed;

    /// <summary>保存済みの配置を読み込む。</summary>
    public void Load()
    {
        var config = new ConfigFile();
        if (config.Load(ConfigPath) != Error.Ok)
        {
            return;
        }

        foreach (var weapon in _loadouts.Keys)
        {
            var saved = config.GetValue(Section, weapon.ToString(), SkillLoadout.Default.Packed);
            if (saved.VariantType == Variant.Type.Int)
            {
                _loadouts[weapon] = SkillLoadout.FromPacked(saved.AsInt32());
            }
        }
    }

    public SkillLoadout Get(WeaponKind weapon) => _loadouts[weapon];

    /// <summary>配置を反映した、その武器のスキル表。</summary>
    public SkillTable TableFor(WeaponKind weapon) => Get(weapon).ApplyTo(SkillTable.ForWeapon(weapon));

    public void Set(WeaponKind weapon, SkillLoadout loadout)
    {
        if (_loadouts[weapon] == loadout)
        {
            return;
        }

        _loadouts[weapon] = loadout;
        Save();
        Changed?.Invoke(weapon);
    }

    public void Reset(WeaponKind weapon) => Set(weapon, SkillLoadout.Default);

    private void Save()
    {
        var config = new ConfigFile();
        foreach (var (weapon, loadout) in _loadouts)
        {
            config.SetValue(Section, weapon.ToString(), loadout.Packed);
        }

        if (config.Save(ConfigPath) is var error and not Error.Ok)
        {
            GD.PushWarning($"スキル配置を保存できませんでした: {error}");
        }
    }
}
