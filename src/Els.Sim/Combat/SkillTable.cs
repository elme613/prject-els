namespace Els.Sim;

/// <summary>スキル枠の番号から定義を引く不変の表。</summary>
public sealed class SkillTable
{
    public const int SlotCount = 4;

    public static readonly SkillTable Empty = new([]);

    public static readonly SkillTable Default = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.SkillRush, DisplayName = "SONIC RUSH", MpCost = 35f, CooldownTicks = 240, Description = "前方へ高速突進しながら斬り抜ける。スーパーアーマー付き。", },
        new SkillDef { Slot = 1, MoveId = MoveId.SkillRising, DisplayName = "RISING SLASH", MpCost = 100f, CooldownTicks = 420, Description = "暗転のあと踏み込んで大きく振り上げ、相手を高く浮かせる。", },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.SkillMeteor, DisplayName = "METEOR BREAK", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
            Description = "跳び上がって急降下し、着地の衝撃波で吹き飛ばす。空中でも出せる。", },
        new SkillDef { Slot = 3, MoveId = MoveId.SkillGrandCross, DisplayName = "GRAND CROSS", MpCost = 200f, CooldownTicks = 720, Description = "1段目で浮かせて溜め、2段目の叩き割りで高く浮かせる大技。", },
    ]);

    /// <summary>弓のスキル。</summary>
    public static readonly SkillTable Bow = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.BowSkillRailStinger, DisplayName = "RAIL STINGER", MpCost = 35f, CooldownTicks = 240, Description = "ボタンを押している間は狙いを調整できる貫通する強矢。上下キーで角度が変わる。", },
        new SkillDef { Slot = 1, MoveId = MoveId.BowSkillAssaultKick, DisplayName = "ASSAULT KICK", MpCost = 100f, CooldownTicks = 420, Description = "低く跳んで突っ込む蹴り。当たると蹴り上げへ続く。", },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.BowSkillArrowRain, DisplayName = "ARROW RAIN", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
            Description = "矢の雨を降らせて範囲を制圧する。空中でも出せる。", },
        new SkillDef { Slot = 3, MoveId = MoveId.BowSkillPhoenixStrike, DisplayName = "PHOENIX STRIKE", MpCost = 200f, CooldownTicks = 720, Description = "不死鳥の炎をまとった巨大な矢を放つ貫通攻撃。", },
    ]);

    /// <summary>杖のスキル。</summary>
    public static readonly SkillTable Staff = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.StaffSkillTeleport, DisplayName = "TELEPORT", MpCost = 35f, CooldownTicks = 42, AllowAir = true, Description = "入力方向へ瞬間移動する。空中でも出せる。", },
        new SkillDef { Slot = 1, MoveId = MoveId.StaffSkillManaPillar, DisplayName = "MANA PILLAR", MpCost = 100f, CooldownTicks = 1800, Description = "自分と周囲の味方のMP回収量をしばらく増やす。", },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.StaffSkillMeteorDrop, DisplayName = "METEOR DROP", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
            Description = "跳び上がって隕石を投げ落とし、爆発させる。空中でも出せる。", },
        new SkillDef { Slot = 3, MoveId = MoveId.StaffSkillGigaFlare, DisplayName = "GIGA FLARE", MpCost = 200f, CooldownTicks = 720, Description = "巨大な炎の球を放つ貫通攻撃。当たると大きく吹き飛ばす。", },
    ]);

    /// <summary>ボスの大技。間合いと頻度は <see cref="BossAi"/> が決めるので、MPも再使用待ちも使わない。</summary>
    public static readonly SkillTable Boss = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.BossQuake, DisplayName = "GROUND QUAKE", MpCost = 0f, CooldownTicks = 0 },
    ]);

    private readonly SkillDef?[] _skills = new SkillDef?[SlotCount];

    public SkillTable(IEnumerable<SkillDef> skills)
    {
        foreach (var skill in skills)
        {
            if (skill.Slot is < 0 or >= SlotCount || _skills[skill.Slot] is not null)
            {
                throw new ArgumentException($"スキル枠が不正、または重複しています: {skill.Slot}");
            }

            _skills[skill.Slot] = skill;
        }
    }

    /// <summary>武器種に応じたプレイヤーのスキル。</summary>
    public static SkillTable ForWeapon(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Greatsword => Default,
        WeaponKind.Bow => Bow,
        WeaponKind.Staff => Staff,
        _ => throw new ArgumentOutOfRangeException(nameof(weapon), weapon, null),
    };

    /// <summary>枠のスキル。空き枠なら null。</summary>
    public SkillDef? this[int slot] => _skills[slot];

    /// <summary>
    /// 配置に合わせて枠を入れ替えた表。スキルのMP・再使用待ちはスキルについて移動し、
    /// 溜め入力の判定に使う <see cref="SkillDef.Slot"/> も新しい枠に合わせる。
    /// 空き枠のある表（敵・ボス）はそのまま返す。
    /// </summary>
    public SkillTable Rearranged(SkillLoadout loadout)
    {
        if (Array.Exists(_skills, skill => skill is null))
        {
            return this;
        }

        var skills = new SkillDef[SlotCount];
        for (var slot = 0; slot < SlotCount; slot++)
        {
            skills[slot] = _skills[loadout[slot]]! with { Slot = slot };
        }

        return new SkillTable(skills);
    }

    /// <summary>技IDからスキルを探す。スキルでなければ null。</summary>
    public SkillDef? Find(MoveId id)
    {
        foreach (var skill in _skills)
        {
            if (skill?.MoveId == id)
            {
                return skill;
            }
        }

        return null;
    }
}
