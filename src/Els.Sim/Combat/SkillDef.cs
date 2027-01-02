namespace Els.Sim;

/// <summary>スキル枠1つの定義（不変）。動作と当たりは <see cref="MoveId"/> の技が持つ。</summary>
public sealed record SkillDef
{
    /// <summary>
    /// 枠の番号（0〜3）。<see cref="InputButtons.Skill1"/>〜<see cref="InputButtons.Skill4"/> に対応する。
    /// <see cref="SkillTable.Pool"/> の中では、一覧での番号を表す。
    /// </summary>
    public required int Slot { get; init; }
    public required MoveId MoveId { get; init; }
    public required string DisplayName { get; init; }
    public required float MpCost { get; init; }
    public required int CooldownTicks { get; init; }

    /// <summary>空中でも出せるか。</summary>
    public bool AllowAir { get; init; }

    /// <summary>転職で選んだ2つ目の職業のスキルか。転職による進化はせず、元の性質のまま使う。</summary>
    public bool IsSubClass { get; init; }

    /// <summary>スキルウインドウやツールチップに出す説明。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>2つ目の職業を <paramref name="secondary"/> にしたときの進化。2つ目の職業のスキルと、進化のないスキルは null。</summary>
    public SkillEvolutionDef? FindEvolution(WeaponKind secondary) => IsSubClass ? null : SkillEvolutionTable.Find(MoveId, secondary);
}
