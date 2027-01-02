namespace Els.Sim;

/// <summary>技が作る、敵を中心へ引き寄せる重力場の定義（不変）。位置は、作った瞬間の発動者の足元と向きが基準。</summary>
public readonly record struct GravityFieldDef
{
    /// <summary>重力場が残る最初と最後のティック（1始まりの <see cref="FighterState.MoveTick"/> 基準、両端を含む）。</summary>
    public required int StartTick { get; init; }
    public required int EndTick { get; init; }

    /// <summary>中心の位置。向いている方向が正。</summary>
    public float OffsetS { get; init; }

    /// <summary>引き寄せる範囲の半径(m)。</summary>
    public required float Radius { get; init; }

    /// <summary>引き寄せる速さ(m/s)。相手の <see cref="FighterSpec.KnockbackScale"/> が掛かる。</summary>
    public required float PullSpeed { get; init; }

    public bool IsActiveAt(int moveTick) => moveTick >= StartTick && moveTick <= EndTick;
}
