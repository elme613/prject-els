namespace Els.Sim;

/// <summary>
/// 武器のスキル一覧と、4つの枠への配置を持つ不変の表。
/// 一覧は枠より多く持てて、<see cref="SkillLoadout"/> で枠に入れる4件を選ぶ。
/// </summary>
public sealed class SkillTable
{
    public const int SlotCount = 4;

    /// <summary>一覧に持てるスキルの最大数。転職で2つ目の職業のスキルが加わった一覧も、これに収める（<see cref="RunSkillSlots"/> の詰め方に合わせる）。</summary>
    public const int MaxPoolCount = 16;

    public static readonly SkillTable Empty = new([]);

    /// <summary>大剣のスキル一覧。先頭4件が初期配置で、後ろ4件はエルソードのエルスを参考にした追加スキル。</summary>
    public static readonly SkillTable Default = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.SkillRush, DisplayName = "SONIC RUSH", MpCost = 35f, CooldownTicks = 240, Description = "前方へ高速突進しながら斬り抜ける。スーパーアーマー付き。", },
        new SkillDef { Slot = 1, MoveId = MoveId.SkillRising, DisplayName = "RISING SLASH", MpCost = 100f, CooldownTicks = 420, Description = "暗転のあと踏み込んで大きく振り上げ、相手を高く浮かせる。", },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.SkillMeteor, DisplayName = "METEOR BREAK", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
            Description = "跳び上がって急降下し、着地の衝撃波で吹き飛ばす。空中でも出せる。", },
        new SkillDef { Slot = 3, MoveId = MoveId.SkillGrandCross, DisplayName = "GRAND CROSS", MpCost = 200f, CooldownTicks = 720, Description = "1段目で浮かせて溜め、2段目の叩き割りで高く浮かせる大技。", },
        new SkillDef { Slot = 4, MoveId = MoveId.SkillMegaSlash, DisplayName = "MEGA SLASH", MpCost = 100f, CooldownTicks = 420, Description = "暗転のあと大剣を大きく横に振り抜く、範囲の広い一撃。", },
        new SkillDef { Slot = 5, MoveId = MoveId.SkillTripleGeyser, DisplayName = "POWER GEYSER", MpCost = 120f, CooldownTicks = 540, Description = "地面に剣を突き立て、前方に衝撃波の柱を3本立てる。柱は多段ヒットする。", },
        new SkillDef
        {
            Slot = 6, MoveId = MoveId.SkillCounter, DisplayName = "COUNTER", MpCost = 50f, CooldownTicks = 0,
            Description = "発生7f・持続30fのカウンターの構えを取る。近接攻撃を受けると相手をのけぞらせて切り上げ、飛び道具は斜め上へ反射する。暗転スキルは受けられない。", },
        new SkillDef { Slot = 7, MoveId = MoveId.SkillArmageddonBlade, DisplayName = "POWER SLASH", MpCost = 200f, CooldownTicks = 720, Description = "大きく振りかぶって放つ、範囲と威力に優れた大振りの斬撃。", },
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
        new SkillDef { Slot = 1, MoveId = MoveId.StaffSkillManaPillar, DisplayName = "MANA PILLAR", MpCost = 75f, CooldownTicks = 480, Description = "自分と周囲の味方のMP回収量をしばらく増やす。", },
        new SkillDef
        {
            Slot = 2, MoveId = MoveId.StaffSkillMeteorDrop, DisplayName = "METEOR DROP", MpCost = 120f, CooldownTicks = 480, AllowAir = true,
            Description = "跳び上がって隕石を投げ落とし、爆発させる。空中でも出せる。", },
        new SkillDef { Slot = 3, MoveId = MoveId.StaffSkillGigaFlare, DisplayName = "GIGA FLARE", MpCost = 200f, CooldownTicks = 720, Description = "巨大な炎の球を放つ貫通攻撃。多段ヒットで相手を留めて削る。", },
    ]);

    /// <summary>ボスの大技。間合いと頻度は <see cref="BossAi"/> が決めるので、MPも再使用待ちも使わない。</summary>
    public static readonly SkillTable Boss = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.BossQuake, DisplayName = "GROUND QUAKE", MpCost = 0f, CooldownTicks = 0 },
    ]);

    /// <summary>大型ボスの大技。</summary>
    public static readonly SkillTable LargeBoss = new(
    [
        new SkillDef { Slot = 0, MoveId = MoveId.BossQuake, DisplayName = "GROUND QUAKE", MpCost = 0f, CooldownTicks = 0 },
        new SkillDef { Slot = 1, MoveId = MoveId.LargeBossSlam, DisplayName = "TITAN SLAM", MpCost = 0f, CooldownTicks = 0 },
    ]);

    private readonly SkillDef[] _pool;
    private readonly SkillDef?[] _slots;

    public SkillTable(IEnumerable<SkillDef> skills)
        : this([.. skills], slotIndices: null)
    {
    }

    private SkillTable(SkillDef[] pool, int[]? slotIndices)
        : this(pool, new SkillDef?[SlotCount])
    {
        for (var slot = 0; slot < SlotCount; slot++)
        {
            var index = slotIndices?[slot] ?? slot;
            _slots[slot] = index >= 0 && index < pool.Length ? pool[index] with { Slot = slot } : null;
        }
    }

    private SkillTable(SkillDef[] pool, SkillDef?[] slots)
    {
        if (pool.Length > MaxPoolCount)
        {
            throw new ArgumentException($"スキル一覧は最大{MaxPoolCount}件までです: {pool.Length}");
        }

        _pool = pool;
        _slots = slots;
    }

    /// <summary>武器種に応じたプレイヤーのスキル。</summary>
    public static SkillTable ForWeapon(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Greatsword => Default,
        WeaponKind.Bow => Bow,
        WeaponKind.Staff => Staff,
        _ => throw new ArgumentOutOfRangeException(nameof(weapon), weapon, null),
    };

    /// <summary>そのスキルを持つ職業の武器。プレイヤーのスキルでなければ null。</summary>
    public static WeaponKind? FindWeapon(MoveId skill) =>
        Default.IndexOf(skill) >= 0 ? WeaponKind.Greatsword
        : Bow.IndexOf(skill) >= 0 ? WeaponKind.Bow
        : Staff.IndexOf(skill) >= 0 ? WeaponKind.Staff
        : null;

    /// <summary>選べるスキルの一覧。<see cref="SkillDef.Slot"/> は一覧での番号を表す。</summary>
    public IReadOnlyList<SkillDef> Pool => _pool;

    /// <summary>枠のスキル。空き枠なら null。</summary>
    public SkillDef? this[int slot] => _slots[slot];

    /// <summary>
    /// 配置に合わせて枠へ入れるスキルを選んだ表。スキルのMP・再使用待ちはスキルについて移動し、
    /// 溜め入力の判定に使う <see cref="SkillDef.Slot"/> も新しい枠に合わせる。
    /// 一覧が枠に満たない表（敵・ボス）や、一覧の範囲外を指す配置はそのまま返す。
    /// </summary>
    public SkillTable Rearranged(SkillLoadout loadout)
    {
        if (_pool.Length < SlotCount)
        {
            return this;
        }

        var indices = new int[SlotCount];
        for (var slot = 0; slot < SlotCount; slot++)
        {
            indices[slot] = loadout[slot];
            if (indices[slot] >= _pool.Length)
            {
                return new SkillTable(_pool, slotIndices: null);
            }
        }

        return new SkillTable(_pool, indices);
    }

    /// <summary>ラン中の配置に合わせて枠へ入れるスキルを選んだ表。空き枠は null になる。</summary>
    public SkillTable Rearranged(RunSkillSlots slots)
    {
        var indices = new int[SlotCount];
        for (var slot = 0; slot < SlotCount; slot++)
        {
            indices[slot] = slots[slot];
        }

        return new SkillTable(_pool, indices);
    }

    /// <summary>2つ目の職業のスキルを一覧の後ろに加えた表。元のスキルの番号と、枠への配置は変わらない。</summary>
    public SkillTable WithSubClass(SkillTable subClass) => new(
        [.. _pool, .. subClass._pool.Select((skill, i) => skill with { Slot = _pool.Length + i, IsSubClass = true })], _slots);

    /// <summary>そのスキルの、一覧での番号。なければ -1。</summary>
    public int IndexOf(MoveId id)
    {
        for (var i = 0; i < _pool.Length; i++)
        {
            if (_pool[i].MoveId == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>そのスキルが入っている枠。どの枠にもなければ -1。</summary>
    public int FindSlot(MoveId id)
    {
        for (var slot = 0; slot < SlotCount; slot++)
        {
            if (_slots[slot]?.MoveId == id)
            {
                return slot;
            }
        }

        return -1;
    }

    /// <summary>枠への配置はそのままに、転職で進化した名前と説明、ビルド補正と枠ごとの強化による再使用待ちを反映した表を作る。</summary>
    internal SkillTable WithBuild(BuildModifiers build)
    {
        return new SkillTable(Array.ConvertAll(_pool, Scale), Array.ConvertAll(_slots, s => s is null ? null : Scale(s)));

        SkillDef Scale(SkillDef skill)
        {
            var slot = FindSlot(skill.MoveId);
            var upgrade = slot < 0 ? 1f : 1f - (BuildModifiers.SkillUpgradeCooldownPerLevel * build.GetSkillLevel(slot));
            var scaled = skill with { CooldownTicks = (int)MathF.Round(skill.CooldownTicks * build.CooldownMultiplier * upgrade) };
            return build.SecondaryWeapon is { } secondary && skill.FindEvolution(secondary) is { } evolution
                ? scaled with { DisplayName = evolution.DisplayName, Description = evolution.Description }
                : scaled;
        }
    }

    /// <summary>技IDからスキルを探す。枠に入っていれば枠の番号付きで返す。スキルでなければ null。</summary>
    public SkillDef? Find(MoveId id)
    {
        foreach (var skill in _slots)
        {
            if (skill?.MoveId == id)
            {
                return skill;
            }
        }

        foreach (var skill in _pool)
        {
            if (skill.MoveId == id)
            {
                return skill;
            }
        }

        return null;
    }
}
