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

    /// <summary>地上で出したときに跳び上がる初速。0 なら跳ばない。</summary>
    public float GroundLeapVelY { get; init; }

    /// <summary>跳び上がるティック。遅らせると、その手前が地上での溜めになる。</summary>
    public int GroundLeapStartTick { get; init; } = 1;

    /// <summary>着地の衝撃へ移るティック。空中ではその直前で止まって落ち続け、着地した瞬間にこのティックへ飛ぶ。0 なら通常の進行。</summary>
    public int LandingImpactTick { get; init; }

    /// <summary>踏み込みの速度と区間。</summary>
    public float StepSpeed { get; init; }
    public int StepStartTick { get; init; }
    public int StepEndTick { get; init; }

    /// <summary>技が続いている間、体の押し出しを無視して相手をすり抜けるか。</summary>
    public bool PassThrough { get; init; }

    public MoveId NextZ { get; init; }
    public MoveId NextX { get; init; }

    public required HitboxDef Hitbox { get; init; }

    /// <summary>2段目の判定。<see cref="Hitbox"/> が消えた後に出て、同じ相手へもう一度当たる。</summary>
    public HitboxDef? SecondHitbox { get; init; }

    /// <summary>スキルか。通常攻撃からキャンセルして出せ、スキル自身は別のスキルでキャンセルできない。</summary>
    public bool IsSkill { get; init; }

    /// <summary>スーパーアーマーが付く最初と最後のティック（両端を含む）。0 なら付かない。</summary>
    public int SuperArmorStartTick { get; init; }
    public int SuperArmorEndTick { get; init; }

    /// <summary>発動から何ティック目まで完全無敵か。0 なら無敵にならない。</summary>
    public int InvincibleTicks { get; init; }

    /// <summary>発動時に、自分以外の時間を止める暗転のティック数。</summary>
    public int SkillFreezeTicks { get; init; }

    public bool IsDivingAt(int moveTick) =>
        DiveStartTick > 0 && moveTick >= DiveStartTick && (LandingImpactTick == 0 || moveTick < LandingImpactTick);

    public bool HasSuperArmorAt(int moveTick) =>
        SuperArmorStartTick > 0 && moveTick >= SuperArmorStartTick && moveTick <= SuperArmorEndTick;

    /// <summary>そのティックに出ている判定を返す。</summary>
    /// <param name="hitIndex">何段目の判定か（0始まり）。</param>
    public bool TryGetHitboxAt(int moveTick, out HitboxDef hitbox, out int hitIndex)
    {
        hitIndex = SecondHitbox is { } second && second.IsActiveAt(moveTick) ? 1 : 0;
        hitbox = hitIndex == 1 ? SecondHitbox!.Value : Hitbox;
        return hitbox.IsActiveAt(moveTick);
    }
}
