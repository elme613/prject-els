namespace Els.Sim;

/// <summary>受けた攻撃1件の識別子。攻撃者の番号・技を出した回・何段目の判定かの組で一意になる。</summary>
public readonly record struct HitRecord(int AttackerIndex, int AttackInstanceId, int HitIndex);

/// <summary>
/// 最近受けた攻撃の履歴（新しい順に固定20件）。攻撃者1人につき最新の1件だけを残す。
/// 近接と飛び道具は別の攻撃者として記録されるので、4人が両方を同時に当てても互いの記録を消さない。
/// 4人協力の敵（雑魚18体とボス）が1人へ群がっても、古い記録が押し出されて同じ攻撃が二度当たることはない。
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
    public HitRecord Slot8;
    public HitRecord Slot9;
    public HitRecord Slot10;
    public HitRecord Slot11;
    public HitRecord Slot12;
    public HitRecord Slot13;
    public HitRecord Slot14;
    public HitRecord Slot15;
    public HitRecord Slot16;
    public HitRecord Slot17;
    public HitRecord Slot18;
    public HitRecord Slot19;

    /// <summary>この判定をすでに受けたか。同じ技の後の段を受けていれば、前の段も済みとみなす。</summary>
    public readonly bool Contains(in HitRecord hit) =>
        Covers(Slot0, hit) || Covers(Slot1, hit) || Covers(Slot2, hit) || Covers(Slot3, hit)
        || Covers(Slot4, hit) || Covers(Slot5, hit) || Covers(Slot6, hit) || Covers(Slot7, hit)
        || Covers(Slot8, hit) || Covers(Slot9, hit) || Covers(Slot10, hit) || Covers(Slot11, hit)
        || Covers(Slot12, hit) || Covers(Slot13, hit) || Covers(Slot14, hit) || Covers(Slot15, hit)
        || Covers(Slot16, hit) || Covers(Slot17, hit) || Covers(Slot18, hit) || Covers(Slot19, hit);

    /// <summary>先頭へ記録する。同じ攻撃者の古い記録があれば置き換え、なければ最も古い1件を捨てる。</summary>
    public void Add(in HitRecord hit)
    {
        var carried = hit;
        var id = hit.AttackerIndex;
        _ = Push(ref Slot0, ref carried, id) || Push(ref Slot1, ref carried, id)
            || Push(ref Slot2, ref carried, id) || Push(ref Slot3, ref carried, id)
            || Push(ref Slot4, ref carried, id) || Push(ref Slot5, ref carried, id)
            || Push(ref Slot6, ref carried, id) || Push(ref Slot7, ref carried, id)
            || Push(ref Slot8, ref carried, id) || Push(ref Slot9, ref carried, id)
            || Push(ref Slot10, ref carried, id) || Push(ref Slot11, ref carried, id)
            || Push(ref Slot12, ref carried, id) || Push(ref Slot13, ref carried, id)
            || Push(ref Slot14, ref carried, id) || Push(ref Slot15, ref carried, id)
            || Push(ref Slot16, ref carried, id) || Push(ref Slot17, ref carried, id)
            || Push(ref Slot18, ref carried, id) || Push(ref Slot19, ref carried, id);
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
