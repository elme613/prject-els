namespace Els.Sim;

/// <summary>1つの技の定義（不変）。ティックはすべて1始まりの <see cref="FighterState.MoveTick"/> 基準。</summary>
public sealed record MoveDef
{
    public required MoveId Id { get; init; }
    public required string Name { get; init; }
    public required int TotalTicks { get; init; }

    /// <summary>空中技か。出したら最後のポーズと攻撃判定を着地まで保ち、その間は次段への派生と急降下だけを受け付ける。</summary>
    public bool IsAirMove { get; init; }

    /// <summary>着地した時点で技を打ち切り、着地硬直へ移るか。</summary>
    public bool CancelOnLanding { get; init; }

    /// <summary><see cref="NextZ"/> / <see cref="NextX"/> へ派生できる最初のティック。</summary>
    public int ComboCancelStartTick { get; init; }

    /// <summary>ヒット後にダッシュでキャンセルできる最初のティック。0 なら不可。</summary>
    public int DashCancelStartTick { get; init; }

    /// <summary>ヒット後にジャンプでキャンセルできる最初のティック。0 なら不可。</summary>
    public int JumpCancelStartTick { get; init; }

    /// <summary>逆方向キーで技を打ち切って振り向ける最初のティック（ヒット・空振りを問わない）。0 なら不可。</summary>
    public int TurnCancelStartTick { get; init; }

    /// <summary>発動時に水平速度をこの前進速度で上書きし、ダッシュの勢いを打ち切る。null なら元の速度のまま。</summary>
    public float? AirOverrideVelS { get; init; }

    /// <summary>発動時に垂直速度をこの値で上書きする。null なら元の速度のまま。</summary>
    public float? AirOverrideVelY { get; init; }

    /// <summary>急降下攻撃として落ち始めるティック（以降は着地まで続く）。0 なら急降下しない。</summary>
    public int DiveStartTick { get; init; }

    /// <summary>急降下中の前進速度と垂直速度（下向きなので負の値）。</summary>
    public float DiveVelS { get; init; }
    public float DiveVelY { get; init; }

    /// <summary>踏み込みの速度と区間。</summary>
    public float StepSpeed { get; init; }
    public int StepStartTick { get; init; }
    public int StepEndTick { get; init; }

    public MoveId NextZ { get; init; }
    public MoveId NextX { get; init; }

    public required HitboxDef Hitbox { get; init; }

    public bool IsDivingAt(int moveTick) => DiveStartTick > 0 && moveTick >= DiveStartTick;
}
