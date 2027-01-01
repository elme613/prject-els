namespace Els.Sim;

/// <summary>
/// ボスの操作を決める純粋関数。遠ければ突進で詰め、近ければ薙ぎ払いと衝撃波を織り交ぜる。
/// HPが半分以下になると怒り、攻撃の間隔が縮んで、突進と衝撃波が増える。
/// </summary>
public static class BossAi
{
    /// <summary>これより遠ければ接近か突進、近ければ薙ぎ払いか衝撃波を選ぶ水平距離。</summary>
    public const float CloseRange = 3.2f;

    /// <summary>突進が届く水平距離。</summary>
    public const float ChargeRange = 6.5f;

    /// <summary><see cref="MoveId.LargeBossSlam"/> が届く水平距離。</summary>
    public const float SlamRange = 7f;

    /// <summary>エリアボスの薙ぎ払いが届く水平距離。</summary>
    public const float AreaBossRange = 4.8f;

    /// <summary>これより遠いときは走って近づく。</summary>
    private const float DashRange = 8f;

    /// <summary>間合いの中で足を止める水平距離。</summary>
    private const float StopRange = 1.7f;

    /// <summary>段を移るとき、真上・真下とみなす水平距離。</summary>
    private const float VerticalAlignRange = 0.8f;

    private const int CooldownTicks = 55;
    private const int EnragedCooldownTicks = 24;

    /// <summary>被弾や起き上がりの直後に、すぐ殴り返さない猶予。</summary>
    private const int RecoveryDelayTicks = 14;
    private const int EnragedRecoveryDelayTicks = 5;

    /// <summary>HPが半分以下になって怒っているか。</summary>
    public static bool IsEnraged(in FighterState boss, FighterSpec spec) => !boss.IsDefeated && boss.Hp * 2 <= spec.MaxHp;

    public static InputFrame DecideInput(
        in FighterState self, in FighterState target, FighterSpec spec, in WorldState world, ref BossAiState ai, LineMap? map = null)
    {
        if (world.IsSkillFreezing)
        {
            return InputFrame.Empty;
        }

        var enraged = IsEnraged(self, spec);
        if (self.IsReacting || self.IsDefeated)
        {
            ai.DashStep = 0;
            ai.Retaliating = enraged;
            ai.AttackCooldown = enraged ? EnragedRecoveryDelayTicks : Math.Max(ai.AttackCooldown, RecoveryDelayTicks);
            return InputFrame.Empty;
        }

        if (self.HitstopTimer > 0 || self.Locomotion == FighterLocomotionState.Attack)
        {
            return InputFrame.Empty;
        }

        ai.AttackCooldown = Math.Max(ai.AttackCooldown - 1, 0);
        if (target.IsDefeated)
        {
            ai.DashStep = 0;
            return InputFrame.Empty;
        }

        var dx = target.S - self.S;
        var distance = MathF.Abs(dx);
        var toward = dx >= 0f ? InputButtons.Right : InputButtons.Left;

        // 跳んでいるだけの相手は、着地を狙って同じ高さにいるものとして扱う。
        var sameHeight = !target.Grounded || MathF.Abs(target.Y - self.Y) <= EnemyAi.AttackHeight
            || (map is { GroundProfile.Count: > 0 } && IsOnGround(self, map) && IsOnGround(target, map));
        if (ai.AttackCooldown == 0 && self.Grounded && sameHeight && !target.IsInvincible)
        {
            var attack = ChooseAttack(distance, enraged, spec.Skills[1] is not null, ref ai);
            if (attack != InputButtons.None)
            {
                ai.AttackCount++;
                ai.DashStep = 0;
                ai.Retaliating = false;
                ai.AttackCooldown = enraged ? EnragedCooldownTicks : CooldownTicks;
                return new InputFrame(toward | attack);
            }
        }

        if (!sameHeight)
        {
            return new InputFrame(ReachOtherFloor(self, target, distance, toward));
        }

        if (distance > StopRange)
        {
            return new InputFrame(Approach(self, distance, toward, ref ai));
        }

        ai.DashStep = 0;
        var facingTarget = self.Facing == (dx >= 0f ? 1 : -1);
        return facingTarget ? InputFrame.Empty : new InputFrame(toward);
    }

    /// <summary>エリアボスの操作。その場から動かず、ギミックの合間に近くの相手を薙ぎ払う。</summary>
    /// <param name="canAttack">ギミックの最中でなく、自分から殴ってよいか。</param>
    public static InputFrame DecideAreaBossInput(
        in FighterState self, in FighterState target, FighterSpec spec, in WorldState world, bool canAttack, ref BossAiState ai)
    {
        if (world.IsSkillFreezing || self.IsReacting || self.IsDefeated || self.HitstopTimer > 0
            || self.Locomotion == FighterLocomotionState.Attack)
        {
            return InputFrame.Empty;
        }

        ai.AttackCooldown = Math.Max(ai.AttackCooldown - 1, 0);
        var dx = target.S - self.S;
        if (!canAttack || self.IsCoreExposed || ai.AttackCooldown > 0 || target.IsInvincible || MathF.Abs(dx) > AreaBossRange)
        {
            return InputFrame.Empty;
        }

        ai.AttackCount++;
        ai.AttackCooldown = IsEnraged(self, spec) ? EnragedCooldownTicks : CooldownTicks;
        return new InputFrame((dx >= 0f ? InputButtons.Right : InputButtons.Left) | InputButtons.AttackZ);
    }

    /// <returns>出す攻撃のボタン。まだ近づくなら <see cref="InputButtons.None"/>。</returns>
    private static InputButtons ChooseAttack(float distance, bool enraged, bool canSlam, ref BossAiState ai)
    {
        // 大型ボスは4回に1回、長い溜めの叩きつけを混ぜる。
        if (canSlam && ai.AttackCount % 4 == 3 && distance <= SlamRange)
        {
            return InputButtons.Skill2;
        }

        if (distance > CloseRange)
        {
            // 怒る前は2回に1回だけ突進し、残りは歩いて間合いを詰める。
            return distance <= ChargeRange && (enraged || ai.AttackCount % 2 == 0) ? InputButtons.AttackX : InputButtons.None;
        }

        // 薙ぎ払い2回ごとに衝撃波を1回混ぜ、怒ると交互に出す。
        var quake = ai.Retaliating || (enraged ? ai.AttackCount % 2 == 1 : ai.AttackCount % 3 == 2);
        return quake ? InputButtons.Skill1 : InputButtons.AttackZ;
    }

    /// <summary>起伏のある地面に立っているか。同じ地面の上なら、坂道の高低差があっても別の段とはみなさない。</summary>
    private static bool IsOnGround(in FighterState state, LineMap map) =>
        state.Grounded && MathF.Abs(state.Y - map.GetGroundY(state.S)) <= 0.05f;

    /// <summary>歩いて近づき、遠いときはダブルタップを入れて走る。</summary>
    private static InputButtons Approach(in FighterState self, float distance, InputButtons toward, ref BossAiState ai)
    {
        if (ai.DashStep > 0)
        {
            // 離す → 押す → 離す → 以降は押し続ける。
            return ai.DashStep-- == 2 ? toward : InputButtons.None;
        }

        if (distance > DashRange && self.Grounded && self.Locomotion != FighterLocomotionState.Dash)
        {
            ai.DashStep = 2;
            return InputButtons.None;
        }

        return toward;
    }

    /// <summary>別の段にいる相手の真下・真上まで歩き、跳び上がるか足場を降りる。</summary>
    private static InputButtons ReachOtherFloor(in FighterState self, in FighterState target, float distance, InputButtons toward)
    {
        if (distance <= VerticalAlignRange && self.Grounded)
        {
            return EnemyAi.ChangeHeight(self, target);
        }

        // 跳んだ後も真上まで寄せ続け、足場の端の外側から跳んでも乗れるようにする。
        return distance > VerticalAlignRange * 0.25f ? toward : InputButtons.None;
    }
}
