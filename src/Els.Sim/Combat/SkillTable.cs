namespace Els.Sim;

/// <summary>スキル枠の番号から定義を引く不変の表。</summary>
public sealed class SkillTable
{
    public const int SlotCount = 4;

    public static readonly SkillTable Empty = new([]);

    public static readonly SkillTable Default = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.SkillRush, DisplayName = "SONIC RUSH", MpCost = 35f, CooldownTicks = 240 },
        new SkillDef { Slot = 1, MoveId = MoveId.SkillRising, DisplayName = "RISING SLASH", MpCost = 100f, CooldownTicks = 420 },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.SkillMeteor, DisplayName = "METEOR BREAK", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
        },
        new SkillDef { Slot = 3, MoveId = MoveId.SkillGrandCross, DisplayName = "GRAND CROSS", MpCost = 200f, CooldownTicks = 720 },
    ]);

    /// <summary>弓のスキル。</summary>
    public static readonly SkillTable Bow = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.BowSkillRailStinger, DisplayName = "RAIL STINGER", MpCost = 35f, CooldownTicks = 240 },
        new SkillDef { Slot = 1, MoveId = MoveId.BowSkillAssaultKick, DisplayName = "ASSAULT KICK", MpCost = 100f, CooldownTicks = 420 },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.BowSkillArrowRain, DisplayName = "ARROW RAIN", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
        },
        new SkillDef { Slot = 3, MoveId = MoveId.BowSkillPhoenixStrike, DisplayName = "PHOENIX STRIKE", MpCost = 200f, CooldownTicks = 720 },
    ]);

    /// <summary>杖のスキル。</summary>
    public static readonly SkillTable Staff = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.StaffSkillTeleport, DisplayName = "TELEPORT", MpCost = 35f, CooldownTicks = 42, AllowAir = true },
        new SkillDef { Slot = 1, MoveId = MoveId.StaffSkillManaPillar, DisplayName = "MANA PILLAR", MpCost = 100f, CooldownTicks = 1800 },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.StaffSkillMeteorDrop, DisplayName = "METEOR DROP", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
        },
        new SkillDef { Slot = 3, MoveId = MoveId.StaffSkillGigaFlare, DisplayName = "GIGA FLARE", MpCost = 200f, CooldownTicks = 720 },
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
