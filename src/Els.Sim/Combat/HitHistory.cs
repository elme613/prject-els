namespace Els.Sim;

/// <summary>受けた攻撃1件の識別子。攻撃者の番号・技を出した回・何段目の判定かの組で一意になる。</summary>
public readonly record struct HitRecord(int AttackerIndex, int AttackInstanceId, int HitIndex);

/// <summary>
/// 最近受けた攻撃の履歴（新しい順に固定8件）。攻撃者1人につき最新の1件だけを残す。
/// 近接と飛び道具は別の攻撃者として記録されるので、4人が両方を同時に当てても互いの記録を消さない。
/// </summary>
public record struct HitHistory
{
    public HitRecord Slot0;
    public HitRecord Slot1;
    public HitRecord Slot2;
    public HitRecord Slot3;
    public HitRecord Slot4;
    public HitRecord Slot5;
    public HitRecord Slot6;
    public HitRecord Slot7;

    /// <summary>この判定をすでに受けたか。同じ技の後の段を受けていれば、前の段も済みとみなす。</summary>
    public readonly bool Contains(in HitRecord hit) =>
        Covers(Slot0, hit) || Covers(Slot1, hit) || Covers(Slot2, hit) || Covers(Slot3, hit)
        || Covers(Slot4, hit) || Covers(Slot5, hit) || Covers(Slot6, hit) || Covers(Slot7, hit);

    /// <summary>先頭へ記録する。同じ攻撃者の古い記録があれば置き換え、なければ最も古い1件を捨てる。</summary>
    public void Add(in HitRecord hit)
    {
        var carried = hit;
        var id = hit.AttackerIndex;
        _ = Push(ref Slot0, ref carried, id) || Push(ref Slot1, ref carried, id)
            || Push(ref Slot2, ref carried, id) || Push(ref Slot3, ref carried, id)
            || Push(ref Slot4, ref carried, id) || Push(ref Slot5, ref carried, id)
            || Push(ref Slot6, ref carried, id) || Push(ref Slot7, ref carried, id);
    }

    /// <summary>枠に入れ、入っていた記録を取り出す。</summary>
    /// <returns>取り出したのが同じ攻撃者の古い記録で、これ以上ずらさなくてよければ true。</returns>
    private static bool Push(ref HitRecord slot, ref HitRecord carried, int attackerIndex)
    {
        (slot, carried) = (carried, slot);
        return carried.AttackerIndex == attackerIndex;
    }

    private static bool Covers(in HitRecord recorded, in HitRecord hit) =>
        recorded.AttackerIndex == hit.AttackerIndex
        && recorded.AttackInstanceId == hit.AttackInstanceId
        && recorded.HitIndex >= hit.HitIndex;
}
