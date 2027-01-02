namespace Els.Sim;

/// <summary>1つの技の定義（不変）。ティックはすべて1始まりの <see cref="FighterState.MoveTick"/> 基準。</summary>
public sealed record MoveDef
{
    public required MoveId Id { get; init; }
    public required string Name { get; init; }

    /// <summary>転職による進化の種類。<see cref="SkillEvolution.None"/> なら未転職の基本の技。演出の出し分けに使う。</summary>
    public SkillEvolution Evolution { get; init; }
    public required int TotalTicks { get; init; }

    /// <summary>通常攻撃・強攻撃として出すときに消費するMP。足りなければMPは減らず、飛び道具が出ないだけでモーションは取る。0 なら消費しない。スキルの消費は <see cref="SkillDef.MpCost"/> が持つ。</summary>
    public float MpCost { get; init; }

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

    /// <summary>着地した瞬間に、衝撃波（<see cref="MoveId.DashJumpLandingShockwave"/>）を出すか。</summary>
    public bool LandingShockwave { get; init; }

    /// <summary>踏み込みの速度と区間。</summary>
    public float StepSpeed { get; init; }
    public int StepStartTick { get; init; }
    public int StepEndTick { get; init; }

    /// <summary>技が続いている間、体の押し出しを無視して相手をすり抜けるか。</summary>
    public bool PassThrough { get; init; }

    /// <summary>向きを反転するティック。0 なら反転しない。すり抜けた後に振り向いて撃つ技に使う。</summary>
    public int FlipFacingTick { get; init; }

    public MoveId NextZ { get; init; }
    public MoveId NextX { get; init; }

    public required HitboxDef Hitbox { get; init; }

    /// <summary>この技の与ダメージの倍率。<see cref="BuildModifiers"/> による強化を表す。</summary>
    public float DamageMultiplier { get; init; } = 1f;

    /// <summary>2段目の判定。<see cref="Hitbox"/> が消えた後に出て、同じ相手へもう一度当たる。</summary>
    public HitboxDef? SecondHitbox { get; init; }

    /// <summary>近接の判定が出ている間、同じ相手へ当て直す間隔のティック数（多段ヒット）。0 なら1段につき1回だけ当たる。</summary>
    public int MeleeHitIntervalTicks { get; init; }

    /// <summary>発射する飛び道具。当たったときの効果は <see cref="ProjectileHitbox"/> から引く。null なら発射しない。</summary>
    public ProjectileSpawnDef? Projectile { get; init; }

    /// <summary>飛び道具が当たったときの効果。</summary>
    public HitboxDef ProjectileHitbox => Projectile?.Hitbox ?? Hitbox;

    /// <summary>飛び道具を発射する技でも、<see cref="Hitbox"/> を近接の判定としても出すか。</summary>
    public bool KeepsMeleeHitbox { get; init; }

    /// <summary>攻撃判定を持たない補助技か。<see cref="Hitbox"/> は演出の位置と時刻だけを表す。</summary>
    public bool IsSupport { get; init; }

    /// <summary>体や武器で直接当てる判定を持つか。</summary>
    public bool HasMeleeHitbox => !IsSupport && (Projectile is null || KeepsMeleeHitbox);

    /// <summary>飛び道具を発射した瞬間の反動。S は向きと逆へ下がる速さ、Y は空中で跳ね上がる速さ（0 なら縦の速度を変えない）。</summary>
    public float RecoilVelS { get; init; }
    public float RecoilVelY { get; init; }

    /// <summary>当たった直後（ヒットストップ明け）に自動で派生する技。None なら派生しない。</summary>
    public MoveId NextOnHit { get; init; }

    /// <summary>スキルのボタンを押し続けている間、進行を止めて溜めるティック。0 なら溜められない。</summary>
    public int ChargeHoldTick { get; init; }

    /// <summary>発動から溜め続けられる最大のティック数。超えると自動で放つ。</summary>
    public int MaxChargeTicks { get; init; }

    /// <summary>
    /// 発動した瞬間の水平速度を保ったまま溜めるか。溜まるほど滑らかに遅くなり、最大まで溜めると完全に止まる。
    /// 途中で放てば、残った速度のまま発射し、その後は通常の技と同じように減速する。
    /// </summary>
    public bool PreserveChargeInertia { get; init; }

    /// <summary>溜めている間、上下キーで1ティックに変わる発射角度と、その上限（度、45 以下）。</summary>
    public float AimStepDeg { get; init; }
    public float MaxAimDeg { get; init; }

    /// <summary>1ティック溜めるごとに増える <see cref="FighterState.ChargeTicks"/>。2 なら倍の速さで溜まる。</summary>
    public int ChargeTicksPerTick { get; init; } = 1;

    /// <summary>発動した瞬間に、入力方向へ瞬間移動する距離。0 なら移動しない。</summary>
    public float TeleportDistance { get; init; }

    /// <summary>発動した瞬間に、範囲内の味方（自身を含む）のMP回収量を増やすティック数と、その半径。0 なら付けない。</summary>
    public int AllyMpGainBuffTicks { get; init; }
    public float AllyMpGainBuffRadius { get; init; }

    /// <summary>発動した瞬間に、範囲内の味方（自身を含む）の与ダメージを増やすティック数。範囲は <see cref="AllyMpGainBuffRadius"/>。0 なら付けない。</summary>
    public int AllyAttackBuffTicks { get; init; }

    /// <summary>発動した瞬間に、範囲内の味方（自身を含む）が回復するHPの、最大HPに対する割合。範囲は <see cref="AllyMpGainBuffRadius"/>。</summary>
    public float AllyHealRatio { get; init; }

    /// <summary>1段目の判定が出た瞬間に、自身の与ダメージを増やすティック数。0 なら付けない。</summary>
    public int SelfAttackBuffTicks { get; init; }

    /// <summary>発動した瞬間に、巨大な幻影の剣を纏うティック数。0 なら纏わない。</summary>
    public int PhantomBladeTicks { get; init; }

    /// <summary>敵を引き寄せる重力場。null なら作らない。</summary>
    public GravityFieldDef? GravityField { get; init; }

    /// <summary>1段目の間、前方のこの距離(m)までの敵全員へ当ててマークし、2段目でマークした全員へ必ず当てる。0 ならマークしない。</summary>
    public float MarkRange { get; init; }

    /// <summary>発動した瞬間に、範囲内の味方へ効果を付けるか。</summary>
    public bool HasAllyBuff => AllyMpGainBuffTicks > 0 || AllyAttackBuffTicks > 0 || AllyHealRatio > 0f;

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

    /// <summary>そのティックに出ている近接の判定を返す。</summary>
    /// <param name="hitIndex">何回目の当たりか（0始まり）。多段ヒットの技では、<see cref="Hitbox"/> の全回数の後に <see cref="SecondHitbox"/> が続く。</param>
    public bool TryGetHitboxAt(int moveTick, out HitboxDef hitbox, out int hitIndex)
    {
        var isSecond = SecondHitbox is { } second && second.IsActiveAt(moveTick);
        hitbox = isSecond ? SecondHitbox!.Value : Hitbox;
        hitIndex = isSecond ? FirstHitCount : 0;
        if (!HasMeleeHitbox || !hitbox.IsActiveAt(moveTick))
        {
            return false;
        }

        if (MeleeHitIntervalTicks > 0)
        {
            hitIndex += (moveTick - hitbox.StartTick) / MeleeHitIntervalTicks;
        }

        return true;
    }

    /// <summary><see cref="Hitbox"/> が同じ相手に当たる最大の回数。</summary>
    public int FirstHitCount => MeleeHitIntervalTicks > 0 ? ((Hitbox.EndTick - Hitbox.StartTick) / MeleeHitIntervalTicks) + 1 : 1;

    /// <summary><see cref="TryGetHitboxAt"/> の当たりが、<see cref="SecondHitbox"/> によるものか。</summary>
    public bool IsSecondHit(int hitIndex) => SecondHitbox is not null && hitIndex >= FirstHitCount;
}
