namespace Els.Sim;

/// <summary>スキル枠1つの定義（不変）。動作と当たりは <see cref="MoveId"/> の技が持つ。</summary>
public sealed record SkillDef
{
    /// <summary>枠の番号（0〜3）。<see cref="InputButtons.Skill1"/>〜<see cref="InputButtons.Skill4"/> に対応する。</summary>
    public required int Slot { get; init; }
    public required MoveId MoveId { get; init; }
    public required string DisplayName { get; init; }
    public required float MpCost { get; init; }
    public required int CooldownTicks { get; init; }

    /// <summary>空中でも出せるか。</summary>
    public bool AllowAir { get; init; }

    /// <summary>スキルウインドウやツールチップに出す説明。</summary>
    public string Description { get; init; } = string.Empty;
}
