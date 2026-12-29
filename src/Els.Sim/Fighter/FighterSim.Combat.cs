namespace Els.Sim;

public static partial class FighterSim
{
    private const InputButtons AttackButtons = InputButtons.AttackZ | InputButtons.AttackX;

    /// <summary>被弾により、技・移動の勢い・先行入力をすべて打ち切る。</summary>
    internal static void InterruptByHit(ref FighterState state)
    {
        ClearAttack(ref state);
        ClearAttackBuffer(ref state);
        state.DashBufferTimer = 0;
        state.DashBufferDir = 0;
        state.JumpBufferTimer = 0;
        state.LandingTimer = 0;
        state.CoyoteTimer = 0;
        state.DashMomentum = false;
        state.CanReverseJump = false;
    }

    /// <summary>先行入力を記録する。ヒットストップ中は記録だけを行い、残り時間を減らさない。</summary>
    private static void UpdateBuffers(
        ref FighterState state, InputButtons pressed, bool jumpPressed, int dashDir, FighterSpec spec, bool frozen)
    {
        var attacking = state.Locomotion == FighterLocomotionState.Attack;

        if (jumpPressed)
        {
            // 技の出し際やヒットの瞬間に押したジャンプも、キャンセル可能になるまで残す。
            state.JumpBufferTimer = attacking
                ? Math.Max(spec.JumpBufferFrames, spec.AttackBufferFrames)
                : spec.JumpBufferFrames;
        }
        else if (!frozen && state.JumpBufferTimer > 0)
        {
            state.JumpBufferTimer--;
        }

        if ((pressed & AttackButtons) != 0)
        {
            state.AttackBufferButton = (pressed & InputButtons.AttackZ) != 0 ? InputButtons.AttackZ : InputButtons.AttackX;
            state.AttackBufferTimer = spec.AttackBufferFrames;
        }
        else if (!frozen && state.AttackBufferTimer > 0 && --state.AttackBufferTimer == 0)
        {
            ClearAttackBuffer(ref state);
        }

        // 通常時のダブルタップは成立した瞬間に使われるので、すぐ使えないときだけ残す。
        if (dashDir != 0 && (attacking || frozen))
        {
            state.DashBufferDir = dashDir;
            state.DashBufferTimer = spec.AttackBufferFrames;
        }
        else if (!frozen && state.DashBufferTimer > 0 && --state.DashBufferTimer == 0)
        {
            state.DashBufferDir = 0;
        }
    }

    private static void UpdateCombatTimers(ref FighterState state)
    {
        if (state.InvincibleTimer > 0)
        {
            state.InvincibleTimer--;
        }

        if (state.ComboTimer > 0 && --state.ComboTimer == 0)
        {
            state.ComboCount = 0;
        }

        // ダウン値が抜け始めるのは、のけぞり・浮きから復帰した後。
        if (!state.IsReacting && state.KdResetTimer > 0 && --state.KdResetTimer == 0)
        {
            state.Kd = 0f;
        }
    }

    /// <summary>技の進行・派生・キャンセル・新規発動を処理する。</summary>
    /// <param name="dashDir">このティックで成立したダッシュ方向。残っていたダッシュの先行入力もここに合流させる。</param>
    /// <returns>このティックの行動が決まり、通常の移動処理が不要なら true。</returns>
    private static bool UpdateAttack(ref FighterState state, ref int dashDir, FighterSpec spec, ref FighterEvents events)
    {
        if (state.Locomotion == FighterLocomotionState.Attack)
        {
            var move = spec.Moves[state.ActiveMove];

            // 空中技は最後のティックで止め、着地するまで最後のポーズと判定を保つ。
            if (!move.IsAirMove || state.Grounded || state.MoveTick < move.TotalTicks)
            {
                state.MoveTick++;
            }

            if (CanTurnCancel(state, move))
            {
                // 技を打ち切って振り向き、このティックの残りは通常の地上行動（歩き・ダッシュ・ジャンプ・次の攻撃）に任せる。
                ClearAttack(ref state);
                state.Facing = state.MoveDir;
                SetLocomotion(ref state, FighterLocomotionState.Idle);
                if (state.DashBufferTimer > 0 && ConsumeDashBuffer(ref state) == state.Facing)
                {
                    dashDir = state.Facing;
                }

                return TryStartAttack(ref state, dashDir, spec, ref events);
            }

            if (state.MoveTick <= move.TotalTicks)
            {
                if (!TryCancel(ref state, move, spec, ref events))
                {
                    ApplyAttackMovement(ref state, move, spec);
                }

                return true;
            }

            ClearAttack(ref state);
            SetLocomotion(ref state, FighterLocomotionState.Idle);
        }

        if (dashDir == 0 && state.DashBufferTimer > 0)
        {
            dashDir = ConsumeDashBuffer(ref state);
        }

        return TryStartAttack(ref state, dashDir, spec, ref events);
    }

    /// <summary>逆方向キーで技を打ち切れるか。ヒット・空振りは問わない。</summary>
    private static bool CanTurnCancel(in FighterState state, MoveDef move) =>
        move.TurnCancelStartTick > 0
        && state.MoveTick >= move.TurnCancelStartTick
        && state.MoveDir == -state.Facing;

    /// <summary>急降下攻撃で落下している最中か。</summary>
    private static bool IsDiving(in FighterState state, FighterSpec spec) =>
        state.ActiveMove != MoveId.None && spec.Moves[state.ActiveMove].IsDivingAt(state.MoveTick);

    /// <summary>
    /// 空中攻撃中の↓で、技の動作と判定を保ったまま急降下へ移る。暴発の心配がないので上昇中でも受け付け、ヒットストップ中の入力も拾う。
    /// 自前で突っ込む急降下攻撃の軌道は変えない。落下速度は <see cref="Integrate"/> が与える。
    /// </summary>
    private static void TryStartAttackFastFall(
        ref FighterState state, InputButtons pressed, FighterSpec spec, ref FighterEvents events)
    {
        if ((pressed & InputButtons.Down) == 0
            || state.Locomotion != FighterLocomotionState.Attack
            || state.Grounded
            || state.AttackFastFalling
            || spec.Moves[state.ActiveMove] is not { IsAirMove: true, DiveStartTick: 0 })
        {
            return;
        }

        state.AttackFastFalling = true;
        events |= FighterEvents.FastFallStarted;
    }

    private static bool TryCancel(ref FighterState state, MoveDef move, FighterSpec spec, ref FighterEvents events)
    {
        if (state.MoveHitConnected)
        {
            var canDash = move.DashCancelStartTick > 0 && state.MoveTick >= move.DashCancelStartTick;
            var canJump = move.JumpCancelStartTick > 0 && state.MoveTick >= move.JumpCancelStartTick;

            if (canJump && state.JumpBufferTimer > 0)
            {
                // ダッシュ入力も残っていれば、地上と同じくダッシュジャンプにする。
                if (state.DashBufferTimer > 0)
                {
                    state.Facing = ConsumeDashBuffer(ref state);
                    state.DashMomentum = true;
                }

                ClearAttack(ref state);
                StartJump(ref state, spec, ref events);
                return true;
            }

            if (canDash && state.DashBufferTimer > 0)
            {
                state.Facing = ConsumeDashBuffer(ref state);
                ClearAttack(ref state);
                StartDash(ref state, spec, ref events);
                return true;
            }
        }

        if (state.AttackBufferTimer > 0 && state.MoveTick >= move.ComboCancelStartTick)
        {
            var next = state.AttackBufferButton == InputButtons.AttackZ ? move.NextZ : move.NextX;
            if (next != MoveId.None)
            {
                StartAttack(ref state, next, spec, ref events);
                return true;
            }
        }

        return false;
    }

    private static bool TryStartAttack(ref FighterState state, int dashDir, FighterSpec spec, ref FighterEvents events)
    {
        if (state.AttackBufferTimer <= 0)
        {
            return false;
        }

        // ダッシュやジャンプと同時に押したときはそちらを先に出し、残った先行入力で次のティックに派生技を出す。
        if (dashDir != 0 || (state.JumpBufferTimer > 0 && (state.Grounded || state.CoyoteTimer > 0)))
        {
            return false;
        }

        var isZ = state.AttackBufferButton == InputButtons.AttackZ;
        var dashing = state.MoveDir != -state.Facing && IsDashing(state);
        if (state.MoveDir == -state.Facing)
        {
            state.Facing = state.MoveDir;
            state.DashMomentum = false;
        }

        var move = (state.Grounded, dashing) switch
        {
            (true, true) => isZ ? MoveId.DashZ : MoveId.DashX,
            (true, false) => isZ ? MoveId.Z1 : MoveId.X1,
            (false, true) => isZ ? MoveId.DashJumpZ1 : MoveId.DashJumpX1,
            (false, false) => isZ ? MoveId.JumpZ : MoveId.JumpX,
        };
        StartAttack(ref state, move, spec, ref events);
        return true;
    }

    /// <summary>
    /// ダッシュ系の技を出せる状態か。ダッシュジャンプは頂点を過ぎると <see cref="FighterLocomotionState.Fall"/> になるため、
    /// 勢いが残っている落下も含める（急降下は含めない）。
    /// </summary>
    private static bool IsDashing(in FighterState state) => state.Locomotion switch
    {
        FighterLocomotionState.Dash or FighterLocomotionState.DashJump or FighterLocomotionState.AirDash => true,
        FighterLocomotionState.Fall => state.DashMomentum,
        _ => false,
    };

    private static void StartAttack(ref FighterState state, MoveId id, FighterSpec spec, ref FighterEvents events)
    {
        ClearAttackBuffer(ref state);
        var move = spec.Moves[id];

        // 急降下中に出した空中攻撃は落ちる勢いを保つ。浮きを伴う技（ダッシュ空中連携の各段）では解いて浮き直す。
        state.AttackFastFalling = state.IsFastFalling && move.AirOverrideVelY is null;
        state.ActiveMove = id;
        state.MoveTick = 1;
        state.MoveHitConnected = false;
        state.AttackInstanceId++;
        state.Locomotion = FighterLocomotionState.Attack;
        state.StateTicks = 0;
        state.LandingTimer = 0;
        state.CoyoteTimer = 0;
        state.CanReverseJump = false;
        if (state.Grounded)
        {
            state.DashMomentum = false;
        }

        if (move.AirOverrideVelS is { } velS)
        {
            // ダッシュの勢いは技の速度に置き換わる。勢いを残すと、技の後に同じ技を出し直して浮き続けられてしまう。
            state.VelS = state.Facing * velS;
            state.DashMomentum = false;
        }

        state.VelY = move.AirOverrideVelY ?? state.VelY;
        ApplyAttackMovement(ref state, move, spec);
        events |= FighterEvents.AttackStarted;
    }

    private static void ApplyAttackMovement(ref FighterState state, MoveDef move, FighterSpec spec)
    {
        if (move.IsDivingAt(state.MoveTick))
        {
            // 縦の速度は、重力の代わりに Integrate が与える。
            state.VelS = state.Facing * move.DiveVelS;
        }
        else if (move.StepSpeed != 0f && state.MoveTick >= move.StepStartTick && state.MoveTick <= move.StepEndTick)
        {
            state.VelS = state.Facing * move.StepSpeed;
        }
        else if (state.Grounded)
        {
            state.VelS = MoveToward(state.VelS, 0f, spec.AttackFriction * Dt);
        }
        else if (state.DashMomentum || move.AirOverrideVelS is not null)
        {
            // 前進は保ち、離すと緩やかに、逆方向を入れると素早く減速する。
            if (state.MoveDir != state.Facing)
            {
                var braking = !state.DashMomentum && state.MoveDir != 0;
                state.VelS = MoveToward(state.VelS, 0f, (braking ? spec.AirFriction : spec.DashAirDrag) * Dt);
            }
        }
        else
        {
            // 空中攻撃中は向きを変えずに、左右の位置だけ調整できる。
            state.VelS = MoveToward(state.VelS, state.MoveDir * spec.AirSpeed, spec.AirFriction * Dt);
        }
    }

    /// <summary>のけぞり・浮き・ダウン・起き上がりを進める。着地の処理は <see cref="LandFromLaunch"/> が行う。</summary>
    private static void UpdateReaction(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        if (state.Locomotion == FighterLocomotionState.Launch)
        {
            if (state.HitstunTimer > 0)
            {
                state.HitstunTimer--;
            }

            return;
        }

        state.VelS = MoveToward(state.VelS, 0f, spec.HitstunFriction * Dt);
        switch (state.Locomotion)
        {
            case FighterLocomotionState.Hitstun when --state.HitstunTimer <= 0:
                RecoverToIdle(ref state);
                break;

            case FighterLocomotionState.Down when --state.DownTimer <= 0:
                state.WakeupTimer = spec.WakeupFrames;
                SetLocomotion(ref state, FighterLocomotionState.Wakeup);
                events |= FighterEvents.WakeupStarted;
                break;

            case FighterLocomotionState.Wakeup when --state.WakeupTimer <= 0:
                state.Kd = 0f;
                state.KdResetTimer = 0;
                state.WillKnockdown = false;
                RecoverToIdle(ref state);
                break;
        }
    }

    private static void LandFromLaunch(ref FighterState state, FighterSpec spec)
    {
        if (state.WillKnockdown)
        {
            state.BounceOnLanding = false;
            state.HitstunTimer = 0;
            state.DownTimer = spec.DownFrames;
            state.InvincibleTimer = spec.DownFrames + spec.WakeupFrames + spec.WakeupInvincibleFrames;
            SetLocomotion(ref state, FighterLocomotionState.Down);
        }
        else if (state.BounceOnLanding)
        {
            state.BounceOnLanding = false;
            state.Grounded = false;
            state.VelY = spec.GroundBounceVelocity;
        }
        else if (state.HitstunTimer > 0)
        {
            SetLocomotion(ref state, FighterLocomotionState.Hitstun);
        }
        else
        {
            RecoverToIdle(ref state);
        }
    }

    private static void RecoverToIdle(ref FighterState state)
    {
        state.HitstunTimer = 0;
        state.VelS = 0f;
        SetLocomotion(ref state, FighterLocomotionState.Idle);
    }

    private static int ConsumeDashBuffer(ref FighterState state)
    {
        var dir = state.DashBufferDir;
        state.DashBufferDir = 0;
        state.DashBufferTimer = 0;
        return dir;
    }

    private static void ClearAttackBuffer(ref FighterState state)
    {
        state.AttackBufferButton = InputButtons.None;
        state.AttackBufferTimer = 0;
    }

    private static void ClearAttack(ref FighterState state)
    {
        state.ActiveMove = MoveId.None;
        state.MoveTick = 0;
        state.MoveHitConnected = false;
        state.AttackFastFalling = false;
    }
}
