namespace Els.Sim;

/// <summary>
/// ラン中のスキル枠への配置。<see cref="SkillLoadout"/> と違い、まだ何も入っていない空き枠を表せる。
/// 枠ごとに5ビットずつ、スキル一覧（<see cref="RunRules.GetSkillPool"/>、最大16件）での番号+1 を詰める。0 は空きなので、既定値は全枠が空き。
/// </summary>
public readonly record struct RunSkillSlots(uint Packed)
{
    /// <summary>空き枠の番号。</summary>
    public const int Empty = -1;

    private const int BitsPerSlot = 5;
    private const uint SlotMask = (1u << BitsPerSlot) - 1;

    /// <summary>枠に入っているスキルの、一覧での番号。空き枠なら <see cref="Empty"/>。</summary>
    public int this[int slot] => (int)((Packed >> (slot * BitsPerSlot)) & SlotMask) - 1;

    /// <summary>先頭の空き枠。全枠が埋まっていれば -1。</summary>
    public int FirstEmptySlot => IndexOf(Empty);

    public bool HasEmptySlot => FirstEmptySlot >= 0;

    /// <summary>入っているスキルの集合。一覧での番号のビットが立つ。</summary>
    public ushort SkillsMask
    {
        get
        {
            var mask = 0;
            for (var slot = 0; slot < SkillTable.SlotCount; slot++)
            {
                mask |= this[slot] == Empty ? 0 : 1 << this[slot];
            }

            return (ushort)mask;
        }
    }

    /// <summary>スキル表の、今の枠の並びをそのまま写す。</summary>
    public static RunSkillSlots FromTable(SkillTable table)
    {
        var slots = default(RunSkillSlots);
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            if (table[slot] is { } skill)
            {
                slots = slots.With(slot, table.IndexOf(skill.MoveId));
            }
        }

        return slots;
    }

    /// <summary>そのスキルが入っている枠。どの枠にもなければ -1。</summary>
    public int IndexOf(int skillIndex)
    {
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            if (this[slot] == skillIndex)
            {
                return slot;
            }
        }

        return -1;
    }

    /// <summary>枠の中身だけを差し替えたもの。</summary>
    /// <param name="skillIndex">一覧での番号。<see cref="Empty"/> なら空きにする。</param>
    public RunSkillSlots With(int slot, int skillIndex)
    {
        var shift = slot * BitsPerSlot;
        return new RunSkillSlots((Packed & ~(SlotMask << shift)) | ((uint)(skillIndex + 1) << shift));
    }

    /// <summary>2つの枠の中身を入れ替えたもの。</summary>
    public RunSkillSlots Swap(int a, int b) => With(a, this[b]).With(b, this[a]);
}
