namespace Els.Sim;

/// <summary>受けた攻撃1件の識別子。攻撃者の番号・技を出した回・何段目の判定かの組で一意になる。</summary>
public readonly record struct HitRecord(int AttackerIndex, int AttackInstanceId, int HitIndex);

/// <summary>
/// 最近受けた攻撃の履歴（新しい順に固定4件）。攻撃者1人につき最新の1件だけを残すので、4人が同時に殴っても互いの記録を消さない。
/// </summary>
public record struct HitHistory
{
    public HitRecord Slot0;
    public HitRecord Slot1;
    public HitRecord Slot2;
    public HitRecord Slot3;

    /// <summary>この判定をすでに受けたか。同じ技の後の段を受けていれば、前の段も済みとみなす。</summary>
    public readonly bool Contains(in HitRecord hit) =>
        Covers(Slot0, hit) || Covers(Slot1, hit) || Covers(Slot2, hit) || Covers(Slot3, hit);

    /// <summary>先頭へ記録する。同じ攻撃者の古い記録があれば置き換え、なければ最も古い1件を捨てる。</summary>
    public void Add(in HitRecord hit)
    {
        if (Slot0.AttackerIndex != hit.AttackerIndex)
        {
            if (Slot1.AttackerIndex != hit.AttackerIndex)
            {
                if (Slot2.AttackerIndex != hit.AttackerIndex)
                {
                    Slot3 = Slot2;
                }

                Slot2 = Slot1;
            }

            Slot1 = Slot0;
        }

        Slot0 = hit;
    }

    private static bool Covers(in HitRecord recorded, in HitRecord hit) =>
        recorded.AttackerIndex == hit.AttackerIndex
        && recorded.AttackInstanceId == hit.AttackInstanceId
        && recorded.HitIndex >= hit.HitIndex;
}
