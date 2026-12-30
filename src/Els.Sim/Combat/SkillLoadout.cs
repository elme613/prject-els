namespace Els.Sim;

/// <summary>
/// スキル枠への配置。枠ごとに、武器のスキル一覧（最大8件）の何番目を入れるかを持つ（同じスキルは1枠だけ）。
/// 3ビットずつ詰めた整数で持ち、通信や保存ではその整数だけを渡す。
/// </summary>
public readonly record struct SkillLoadout
{
    /// <summary>初期配置（一覧の先頭4件を枠の順にそのまま）。</summary>
    public static readonly SkillLoadout Default = Create(0, 1, 2, 3);

    private readonly int _packed;

    private SkillLoadout(int packed) => _packed = packed;

    /// <summary>保存・通信用の詰めた整数。不正な配置なら初期配置の値になる。</summary>
    public int Packed => IsValid ? _packed : Default._packed;

    /// <summary>重複のない配置か。</summary>
    public bool IsValid
    {
        get
        {
            var seen = 0;
            for (var slot = 0; slot < SkillTable.SlotCount; slot++)
            {
                var bit = 1 << Get(slot);
                if ((seen & bit) != 0)
                {
                    return false;
                }

                seen |= bit;
            }

            return true;
        }
    }

    /// <summary>枠に入っているスキルの、一覧での番号。</summary>
    public int this[int slot] => (Packed >> (slot * 3)) & 7;

    /// <summary>詰めた整数から作る。不正な配置は初期配置に直す。</summary>
    public static SkillLoadout FromPacked(int packed)
    {
        var loadout = new SkillLoadout(packed);
        return loadout.IsValid ? loadout : Default;
    }

    /// <summary>
    /// 枠にスキルを入れる。そのスキルが別の枠にあれば入れ替え、どの枠にもなければ元のスキルと置き換える。
    /// </summary>
    public SkillLoadout WithSlot(int slot, int skillIndex)
    {
        var values = new[] { this[0], this[1], this[2], this[3] };
        var other = Array.IndexOf(values, skillIndex);
        if (other >= 0)
        {
            (values[slot], values[other]) = (values[other], values[slot]);
        }
        else
        {
            values[slot] = skillIndex;
        }

        return Create(values[0], values[1], values[2], values[3]);
    }

    /// <summary>配置をスキル表へ反映する。</summary>
    public SkillTable ApplyTo(SkillTable table) => table.Rearranged(this);

    private int Get(int slot) => (_packed >> (slot * 3)) & 7;

    private static SkillLoadout Create(int slot0, int slot1, int slot2, int slot3) =>
        new(slot0 | (slot1 << 3) | (slot2 << 6) | (slot3 << 9));
}
