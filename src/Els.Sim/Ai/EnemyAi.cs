namespace Els.Sim;

/// <summary>
/// 敵の操作を決める純粋関数。プレイヤーと同じ <see cref="InputFrame"/> を返すだけなので、結果は引数だけで決まる。
/// </summary>
public static class EnemyAi
{
    /// <summary>向いている方向のこの水平距離までに相手が入ると、気づいて追いかけ始める。</summary>
    public const float DetectionRange = 4.5f;

    /// <summary>この水平距離まで近づいたら足を止めて攻撃する。</summary>
    public const float AttackRange = 2f;

    /// <summary>この高さの差までなら、攻撃が届くとみなす。</summary>
    public const float AttackHeight = 1.2f;

    /// <summary>これより遠いときだけダッシュで近づく。</summary>
    private const float DashDistance = 4.5f;
    private const int DashIntervalTicks = 150;

    private const int SlashCooldownTicks = 75;
    private const int HeavyCooldownTicks = 110;

    /// <summary>被弾や起き上がりの直後に、すぐ殴り返さない猶予。</summary>
    private const int RecoveryDelayTicks = 25;

    /// <summary>精鋭の、攻撃と反撃までの待ち時間の倍率（%）。</summary>
    private const int EliteCooldownPercent = 65;

    /// <param name="elite">攻撃の間隔が短い精鋭として動くか。</param>
    public static InputFrame DecideInput(
        in FighterState self, in FighterState target, in WorldState world, ref EnemyAiState ai, bool elite = false)
    {
        var cooldownPercent = elite ? EliteCooldownPercent : 100;
        ai.Alerted = ai.Alerted || WasHit(self) || IsInSight(self, target);
        if (world.IsSkillFreezing)
        {
            return InputFrame.Empty;
        }

        if (self.IsReacting || self.IsDefeated)
        {
            ai.DashStep = 0;
            ai.AttackCooldown = Math.Max(ai.AttackCooldown, RecoveryDelayTicks * cooldownPercent / 100);
            return InputFrame.Empty;
        }

        if (self.HitstopTimer > 0 || self.Locomotion == FighterLocomotionState.Attack)
        {
            return InputFrame.Empty;
        }

        if (!ai.Alerted)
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
        var toward = dx >= 0f ? InputButtons.Right : InputButtons.Left;
        if (MathF.Abs(dx) > AttackRange)
        {
            return new InputFrame(Approach(MathF.Abs(dx), toward, ref ai));
        }

        ai.DashStep = 0;
        if (MathF.Abs(target.Y - self.Y) > AttackHeight)
        {
            return new InputFrame(ChangeHeight(self, target));
        }

        // ダウン中・起き上がり直後の相手には、無敵が切れるまで攻撃を控える。
        if (ai.AttackCooldown == 0 && self.Grounded && !target.IsInvincible)
        {
            // 前斬り2回ごとに、溜めの長いSA強撃を1回混ぜる。
            var heavy = ai.AttackCount++ % 3 == 2;
            ai.AttackCooldown = (heavy ? HeavyCooldownTicks : SlashCooldownTicks) * cooldownPercent / 100;
            return new InputFrame(toward | (heavy ? InputButtons.AttackX : InputButtons.AttackZ));
        }

        var facingTarget = self.Facing == (dx >= 0f ? 1 : -1);
        return facingTarget ? InputFrame.Empty : new InputFrame(toward);
    }

    /// <summary>攻撃を受けたことがあるか。のけぞらないスーパーアーマー中の被弾も、被弾の履歴で拾う。</summary>
    private static bool WasHit(in FighterState self) => self.IsReacting || self.LastHitAttackId != 0;

    /// <summary>戦える相手が前方の索敵範囲にいるか。ぴったり重なっているときも含む。</summary>
    private static bool IsInSight(in FighterState self, in FighterState target) =>
        !target.IsDefeated && (target.S - self.S) * self.Facing is >= 0f and <= DetectionRange;

    /// <summary>歩いて近づき、遠いときは一定間隔でダブルタップを入れてダッシュする。</summary>
    private static InputButtons Approach(float distance, InputButtons toward, ref EnemyAiState ai)
    {
        if (ai.DashStep > 0)
        {
            // 離す → 押す → 離す → 以降は押し続ける。
            return ai.DashStep-- == 2 ? toward : InputButtons.None;
        }

        if (++ai.ApproachTicks >= DashIntervalTicks && distance > DashDistance)
        {
            ai.ApproachTicks = 0;
            ai.DashStep = 2;
            return InputButtons.None;
        }

        return toward;
    }

    /// <summary>真上・真下の段にいる相手を追って、ジャンプで上るか足場を降りる。</summary>
    internal static InputButtons ChangeHeight(in FighterState self, in FighterState target)
    {
        if (!self.Grounded || !target.Grounded)
        {
            return InputButtons.None;
        }

        // 押した瞬間だけ反応する操作なので、前のティックに押していたら一度離す。
        var button = target.Y > self.Y ? InputButtons.Jump : InputButtons.Down;
        return (self.PrevButtons & button) == 0 ? button : InputButtons.None;
    }
}
