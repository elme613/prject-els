namespace Els.Sim;

public static partial class FighterSim
{
    private const InputButtons AttackButtons = InputButtons.AttackZ | InputButtons.AttackX;
    private const InputButtons SkillButtons =
        InputButtons.Skill1 | InputButtons.Skill2 | InputButtons.Skill3 | InputButtons.Skill4;

    /// <summary>被弾により、技・移動の勢い・先行入力をすべて打ち切る。</summary>
    internal static void InterruptByHit(ref FighterState state)
    {
        ClearAttack(ref state);
        ClearAttackBuffer(ref state);
        ClearSkillBuffer(ref state);
        state.DashBufferTimer = 0;
        state.DashBufferDir = 0;
        state.JumpBufferTimer = 0;
        state.LandingTimer = 0;
        state.CoyoteTimer = 0;
        state.DashMomentum = false;
        state.CanReverseJump = false;
        state.PendingLandingShockwave = false;
        state.SuperArmorDown = false;
    }

    /// <summary>
    /// 武器の持ち替えなどで、出している技と戦闘の先行入力を安全に打ち切る。技が付けた無敵とスーパーアーマーも残さない。
    /// 被弾中の動きと、スキルの再使用待ちは変えない。
    /// </summary>
    /// <param name="spec">持ち替える前の性能。</param>
    /// <param name="world">このファイターのスキルによる暗転も一緒に解く。</param>
    public static void CancelAttack(ref FighterState state, int fighterIndex, FighterSpec spec, ref WorldState world)
    {
        ClearAttackBuffer(ref state);
        ClearSkillBuffer(ref state);
        if (state.ActiveMove == MoveId.None)
        {
            return;
        }

        if (spec.Moves[state.ActiveMove].InvincibleTicks > 0)
        {
            state.InvincibleTimer = 0;
        }

        ClearAttack(ref state);
        SetLocomotion(ref state, state.Grounded ? FighterLocomotionState.Idle : FighterLocomotionState.Fall);
        if (world.IsSkillFreezing && world.SkillFreezeOwnerIndex == fighterIndex)
        {
            world.EndSkillFreeze();
        }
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

        if ((pressed & SkillButtons) != 0)
        {
            state.SkillBufferButton = pressed & SkillButtons;
            state.SkillBufferTimer = spec.AttackBufferFrames;
        }
        else if (!frozen && state.SkillBufferTimer > 0 && --state.SkillBufferTimer == 0)
        {
            ClearSkillBuffer(ref state);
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

    /// <summary>再使用待ちと強化の残りはヒットストップ中も進め、画面の残り秒数を実時間に合わせる。</summary>
    private static void UpdateRealTimeTimers(ref FighterState state)
    {
        state.MpGainBuffTimer = Math.Max(state.MpGainBuffTimer - 1, 0);
        state.PhantomBladeTimer = Math.Max(state.PhantomBladeTimer - 1, 0);
        state.AttackBuffTimer = Math.Max(state.AttackBuffTimer - 1, 0);
        state.TeleportBuffTimer = Math.Max(state.TeleportBuffTimer - 1, 0);
        state.SkillCd0 = Math.Max(state.SkillCd0 - 1, 0);
        state.SkillCd1 = Math.Max(state.SkillCd1 - 1, 0);
        state.SkillCd2 = Math.Max(state.SkillCd2 - 1, 0);
        state.SkillCd3 = Math.Max(state.SkillCd3 - 1, 0);
    }

    private static void UpdateCombatTimers(ref FighterState state)
    {
        if (state.SuperArmorTimer > 0)
        {
            state.SuperArmorTimer--;
        }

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

    /// <summary>先行入力されたスキルを、出せる状態なら出す。移動中のほか、通常攻撃のどのティックからでもキャンセルできる。</summary>
    /// <returns>スキルを出し、このティックの行動が決まったら true。</returns>
    private static bool TryStartSkill(ref FighterState state, FighterSpec spec, LineMap map, ref FighterEvents events)
    {
        if (state.SkillBufferTimer <= 0
            || (state.Locomotion == FighterLocomotionState.Attack && spec.Moves[state.ActiveMove].IsSkill))
        {
            return false;
        }

        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            var button = (InputButtons)((uint)InputButtons.Skill1 << slot);
            if ((state.SkillBufferButton & button) == 0
                || spec.Skills[slot] is not { } skill
                || state.GetSkillCooldown(slot) > 0
                || state.Mp < skill.MpCost
                || (!state.Grounded && !skill.AllowAir))
            {
                continue;
            }

            state.Mp -= skill.MpCost;
            state.SetSkillCooldown(slot, skill.CooldownTicks);
            ClearSkillBuffer(ref state);
            if (state.MoveDir == -state.Facing)
            {
                state.Facing = state.MoveDir;
                state.DashMomentum = false;
            }

            // 溜めの間に慣性を保つ技は、歩き・ダッシュ・ダッシュ攻撃のどの速度も引き継ぐ。
            // 地上の暗転スキルは、ダッシュコマンド中に出したら慣性を維持し、それ以外では上書きする。
            var move = spec.Moves[skill.MoveId];
            var dashCommand = state.Locomotion == FighterLocomotionState.Attack
                && state.ActiveMove is MoveId.DashZ or MoveId.DashZ2 or MoveId.DashZ3 or MoveId.DashX
                    or MoveId.BowDashZ or MoveId.BowDashX or MoveId.StaffDashZ or MoveId.StaffDashX;
            var freezeSkill = move.SkillFreezeTicks > 0 && state.Grounded;
            var keepsInertia = move.PreserveChargeInertia || (freezeSkill && dashCommand);
            if (freezeSkill && !keepsInertia)
            {
                state.VelS = 0f;
            }

            // 発動したティックの移動から使うので、技を始める前に記録する。
            state.SkillInertiaVelS = keepsInertia ? state.VelS : 0f;
            StartAttack(ref state, skill.MoveId, spec, ref events);
            events |= FighterEvents.SkillActivated;
            if (move.TeleportDistance is > 0f and var distance)
            {
                Teleport(ref state, distance, map, ref events);
                state.TeleportBuffTimer = spec.Build.TeleportBuffTicks;
            }

            return true;
        }

        return false;
    }

    /// <summary>入力方向（なければ正面）へ瞬間移動する。ステージの範囲に収め、移動先に床があれば接地し、なければその場から落ち始める。</summary>
    private static void Teleport(ref FighterState state, float distance, LineMap map, ref FighterEvents events)
    {
        // 斜めでも移動距離を変えない。
        const float Diagonal = 0.70710678f;

        var dirS = state.MoveDir;
        var dirY = GetVerticalDir(state);
        if (dirS == 0 && dirY == 0)
        {
            dirS = state.Facing;
        }

        var step = dirS != 0 && dirY != 0 ? distance * Diagonal : distance;
        var wasGrounded = state.Grounded;
        var previousS = state.S;
        state.S = map.ClampS(state.S + (dirS * step));
        if (wasGrounded && dirY == 0)
        {
            state.Y = map.SlideAlongGround(previousS, state.S, state.Y, state.DepthLane);
        }

        state.Y = MathF.Max(state.Y + (dirY * step), map.GetLowestFloor(state.S, state.DepthLane));
        state.VelS = 0f;
        state.VelY = 0f;
        state.DashMomentum = false;
        state.AttackFastFalling = false;
        state.JumpBufferTimer = 0;
        state.DropThroughTimer = 0;
        state.Grounded = map.IsSupported(state.S, state.Y, state.DepthLane);
        UpdateDepthLane(ref state, map);
        if (state.Grounded)
        {
            state.AirJumpsUsed = 0;
        }

        events |= FighterEvents.Teleported;
        if (state.Grounded != wasGrounded)
        {
            events |= state.Grounded ? FighterEvents.Landed : FighterEvents.LeftGround;
        }
    }

    /// <summary>押している上下キーの向き（上が +1）。同時押しは 0。</summary>
    private static int GetVerticalDir(in FighterState state) =>
        (IsHeld(state, InputButtons.Up) ? 1 : 0) - (IsHeld(state, InputButtons.Down) ? 1 : 0);

    /// <summary>スキルのボタンを押し続けている間の溜めと、上下キーでの狙いを進める。</summary>
    /// <returns>まだ溜め続けるので、技の進行を止めるなら true。</returns>
    private static bool UpdateCharge(ref FighterState state, MoveDef move, FighterSpec spec)
    {
        if (move.ChargeHoldTick <= 0
            || state.MoveTick > move.ChargeHoldTick
            || spec.Skills.FindSlot(move.Id) is not (>= 0 and var slot)
            || !IsHeld(state, (InputButtons)((uint)InputButtons.Skill1 << slot)))
        {
            return false;
        }

        state.ChargeTicks = Math.Min(state.ChargeTicks + move.ChargeTicksPerTick, move.MaxChargeTicks);
        state.AimAngleDeg = Math.Clamp(
            state.AimAngleDeg + (GetVerticalDir(state) * move.AimStepDeg), -move.MaxAimDeg, move.MaxAimDeg);

        // 狙いの↑はジャンプも兼ねるので、撃った後に跳ばないよう先行入力を捨てる。
        state.JumpBufferTimer = 0;
        return state.MoveTick == move.ChargeHoldTick && state.ChargeTicks < move.MaxChargeTicks;
    }

    /// <summary>技の進行・派生・キャンセル・新規発動を処理する。</summary>
    /// <param name="dashDir">このティックで成立したダッシュ方向。残っていたダッシュの先行入力もここに合流させる。</param>
    /// <returns>このティックの行動が決まり、通常の移動処理が不要なら true。</returns>
    private static bool UpdateAttack(ref FighterState state, ref int dashDir, FighterSpec spec, ref FighterEvents events)
    {
        if (state.Locomotion == FighterLocomotionState.Attack)
        {
            var move = spec.Moves[state.ActiveMove];
            if (state.MoveHitConnected && move.NextOnHit != MoveId.None)
            {
                StartAttack(ref state, move.NextOnHit, spec, ref events);
                return true;
            }

            // 空中技は最後のティックで止め、着地するまで最後のポーズと判定を保つ。着地の衝撃を持つ技は、その直前で止める。
            var holdsPose = UpdateCharge(ref state, move, spec)
                || (!state.Grounded
                    && ((move.IsAirMove && state.MoveTick >= move.TotalTicks) || state.MoveTick == move.LandingImpactTick - 1));
            SetMoveTick(ref state, move, holdsPose ? state.MoveTick : state.MoveTick + 1);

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

            // カウンターは何も受けなければ56fで終わる。
            var counterWhiff = move.Id == MoveId.SkillCounter && !state.CounterTriggered;
            if (state.MoveTick <= (counterWhiff ? 56 : move.TotalTicks))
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
                StartAttack(ref state, next, spec, ref events, PayMpOrSuppress(ref state, spec.Moves[next]));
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

        if (spec.IsEnemy)
        {
            return TryStartEnemyAttack(ref state, spec, ref events);
        }

        // ダッシュやジャンプと同時に押したときはそちらを先に出し、残った先行入力で次のティックに派生技を出す。
        if (dashDir != 0 || (state.JumpBufferTimer > 0 && (state.Grounded || state.CoyoteTimer > 0 || CanAirJump(state, spec))))
        {
            return false;
        }

        var isZ = state.AttackBufferButton == InputButtons.AttackZ;
        var dashing = state.MoveDir != -state.Facing && IsDashing(state);
        var move = (state.Grounded, dashing) switch
        {
            (true, true) => isZ ? MoveId.DashZ : MoveId.DashX,
            (true, false) => isZ ? MoveId.Z1 : MoveId.X1,
            (false, true) => isZ ? MoveId.DashJumpZ1 : MoveId.DashJumpX1,
            (false, false) => isZ ? MoveId.JumpZ : MoveId.JumpX,
        };
        move = ToWeaponMove(move, spec.Weapon);
        if (state.MoveDir == -state.Facing)
        {
            state.Facing = state.MoveDir;
            state.DashMomentum = false;
        }

        StartAttack(ref state, move, spec, ref events, PayMpOrSuppress(ref state, spec.Moves[move]));
        return true;
    }

    /// <summary>
    /// 通常攻撃・強攻撃のMPを払う。足りなければ払わず、飛び道具だけ出ないモーションにする。
    /// </summary>
    /// <returns>飛び道具を出さないなら true。</returns>
    private static bool PayMpOrSuppress(ref FighterState state, MoveDef move)
    {
        if (move.MpCost <= 0f)
        {
            return false;
        }

        if (state.Mp < move.MpCost)
        {
            return true;
        }

        state.Mp -= move.MpCost;
        return false;
    }

    /// <summary>大剣の始動技を、武器種ごとの同じ役割の技へ読み替える。</summary>
    private static MoveId ToWeaponMove(MoveId move, WeaponKind weapon) => (weapon, move) switch
    {
        (WeaponKind.Bow, MoveId.Z1) => MoveId.BowZ1,
        (WeaponKind.Bow, MoveId.X1) => MoveId.BowX1,
        (WeaponKind.Bow, MoveId.DashZ) => MoveId.BowDashZ,
        (WeaponKind.Bow, MoveId.DashX) => MoveId.BowDashX,
        (WeaponKind.Bow, MoveId.JumpZ) => MoveId.BowJumpZ,
        (WeaponKind.Bow, MoveId.JumpX) => MoveId.BowJumpX,
        (WeaponKind.Bow, MoveId.DashJumpZ1) => MoveId.BowDashJumpZ1,
        (WeaponKind.Bow, MoveId.DashJumpX1) => MoveId.BowDashJumpX1,
        (WeaponKind.Staff, MoveId.Z1) => MoveId.StaffZ1,
        (WeaponKind.Staff, MoveId.X1) => MoveId.StaffX1,
        (WeaponKind.Staff, MoveId.DashZ) => MoveId.StaffDashZ,
        (WeaponKind.Staff, MoveId.DashX) => MoveId.StaffDashX,
        (WeaponKind.Staff, MoveId.JumpZ) => MoveId.StaffJumpZ,
        (WeaponKind.Staff, MoveId.JumpX) => MoveId.StaffJumpX,
        (WeaponKind.Staff, MoveId.DashJumpZ1) => MoveId.StaffDashJumpZ1,
        (WeaponKind.Staff, MoveId.DashJumpX1) => MoveId.StaffDashJumpX1,
        _ => move,
    };

    /// <summary>敵の攻撃。地上でだけ出し、ダッシュ中や派生による違いはない。</summary>
    private static bool TryStartEnemyAttack(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        if (!state.Grounded)
        {
            return false;
        }

        if (state.MoveDir != 0)
        {
            state.Facing = state.MoveDir;
        }

        var move = (spec.IsBoss, state.AttackBufferButton == InputButtons.AttackZ) switch
        {
            (true, true) => MoveId.BossCleaver,
            (true, false) => MoveId.BossCharge,
            (false, true) => MoveId.EnemySlash,
            (false, false) => MoveId.EnemyHeavySa,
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

    private static void StartAttack(
        ref FighterState state, MoveId id, FighterSpec spec, ref FighterEvents events, bool projectileSuppressed = false)
    {
        ClearAttackBuffer(ref state);
        var move = spec.Moves[id];
        state.MoveProjectileSuppressed = projectileSuppressed && move.Projectile is not null;

        // 急降下中に出した空中攻撃は落ちる勢いを保つ。浮きを伴う技（ダッシュ空中連携の各段）では解いて浮き直す。
        state.AttackFastFalling = state.IsFastFalling && move.AirOverrideVelY is null;
        state.ActiveMove = id;
        state.AttackStepDir = state.Facing;
        state.PendingLandingShockwave = move.LandingShockwave;
        state.CounterTriggered = false;
        state.GravityFieldTicks = 0;
        state.MarkedTargets = 0;
        state.PhantomBladeTimer = Math.Max(state.PhantomBladeTimer, move.PhantomBladeTicks);
        SetMoveTick(ref state, move, 1);
        state.AttackStartY = state.Y;
        state.MoveHitConnected = false;
        state.ChargeTicks = 0;
        state.AimAngleDeg = 0f;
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

        if (!state.Grounded)
        {
            state.VelY = move.AirOverrideVelY ?? state.VelY;
        }

        ApplyAttackMovement(ref state, move, spec);
        events |= FighterEvents.AttackStarted;
    }

    /// <summary>技の経過ティックを変え、そのティックのスーパーアーマーと無敵を付ける。</summary>
    private static void SetMoveTick(ref FighterState state, MoveDef move, int moveTick)
    {
        state.MoveTick = moveTick;
        state.MoveSuperArmor = move.HasSuperArmorAt(moveTick);
        state.InvincibleTimer = Math.Max(state.InvincibleTimer, move.InvincibleTicks - moveTick + 1);
        if (moveTick == move.Hitbox.StartTick)
        {
            state.AttackBuffTimer = Math.Max(state.AttackBuffTimer, move.SelfAttackBuffTicks);
        }
    }

    private static void ApplyAttackMovement(ref FighterState state, MoveDef move, FighterSpec spec)
    {
        if (move.FlipFacingTick > 0 && state.MoveTick == move.FlipFacingTick)
        {
            state.Facing = -state.Facing;
        }

        if (move.GroundLeapVelY > 0f && state.MoveTick == move.GroundLeapStartTick && state.Grounded)
        {
            LeaveGround(ref state);
            state.VelY = move.GroundLeapVelY;
        }

        if (move.IsDivingAt(state.MoveTick))
        {
            // 縦の速度は、重力の代わりに Integrate が与える。
            state.VelS = state.Facing * move.DiveVelS;
        }
        else if (move.PreserveChargeInertia && state.MoveTick <= move.Projectile!.SpawnTick)
        {
            // 溜まるほど遅くし、最大まで溜めると止める。発射した後は、他の技と同じ減速に任せる。
            state.VelS = state.SkillInertiaVelS * (1f - ((float)state.ChargeTicks / move.MaxChargeTicks));
        }
        else if (state.Grounded && move.SkillFreezeTicks > 0 && state.SkillInertiaVelS != 0f)
        {
            // ダッシュコマンドの慣性は発生まで維持し、発生とともに止める。技自体の踏み込みより優先する。
            var burstTick = move.SkillFreezeTicks + 1;
            state.VelS = state.MoveTick < burstTick
                ? state.SkillInertiaVelS
                : state.MoveTick == burstTick
                    ? 0f
                    : MoveToward(state.VelS, 0f, spec.AttackFriction * Dt);
        }
        else if (move.StepSpeed != 0f && state.MoveTick >= move.StepStartTick && state.MoveTick <= move.StepEndTick)
        {
            state.VelS = (state.AttackStepDir != 0 ? state.AttackStepDir : state.Facing) * move.StepSpeed;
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

        if (move.RecoilVelS > 0f && state.MoveTick == move.Projectile?.SpawnTick)
        {
            state.VelS = -state.Facing * move.RecoilVelS;
            if (!state.Grounded && move.RecoilVelY > 0f)
            {
                state.VelY = move.RecoilVelY;
            }
        }
    }

    /// <summary>のけぞり・浮き・ダウン・起き上がりを進める。着地の処理は <see cref="LandFromLaunch"/> が行う。</summary>
    private static void UpdateReaction(ref FighterState state, InputButtons held, FighterSpec spec, ref FighterEvents events)
    {
        if (state.Locomotion == FighterLocomotionState.Launch)
        {
            if (state.HitstunTimer > 0)
            {
                state.HitstunTimer--;
            }

            return;
        }

        // 転がり起き上がりは勢いを保って移動する。
        var friction = state.Locomotion == FighterLocomotionState.Roll ? 14f : spec.HitstunFriction;
        state.VelS = MoveToward(state.VelS, 0f, friction * Dt);
        switch (state.Locomotion)
        {
            case FighterLocomotionState.Hitstun when --state.HitstunTimer <= 0:
                RecoverToIdle(ref state);
                break;

            case FighterLocomotionState.Down when state.IsDefeated:
                state.DownTimer = Math.Max(state.DownTimer - 1, 0);
                if (state.DownTimer == 0 && !spec.VanishesOnDefeat)
                {
                    Respawn(ref state, spec, ref events);
                }

                break;

            case FighterLocomotionState.Down when --state.DownTimer <= 0:
                events |= FighterEvents.WakeupStarted;
                if (state.SuperArmorDown)
                {
                    // 無敵の付く起き上がり（攻撃・転がり）は出さず、その場で起き上がる。
                    state.WakeupTimer = spec.WakeupFrames;
                    SetLocomotion(ref state, FighterLocomotionState.Wakeup);
                }
                else if ((held & AttackButtons) != 0)
                {
                    // 攻撃ボタンを押していれば、その場で無敵のまま起き上がって全方位を攻撃する。
                    state.VelS = 0f;
                    StartAttack(ref state, MoveId.WakeupAttack, spec, ref events);
                }
                else if (state.MoveDir != 0)
                {
                    // 方向キーが入っていれば、その方向へ転がって起き上がる。
                    state.Facing = state.MoveDir;
                    state.VelS = state.MoveDir * 15f;
                    state.WakeupTimer = 20;
                    state.InvincibleTimer = Math.Max(state.InvincibleTimer, 24);
                    SetLocomotion(ref state, FighterLocomotionState.Roll);
                }
                else
                {
                    state.WakeupTimer = spec.WakeupFrames;
                    SetLocomotion(ref state, FighterLocomotionState.Wakeup);
                }

                break;

            case FighterLocomotionState.Roll when --state.WakeupTimer <= 0:
                state.Kd = 0f;
                state.KdResetTimer = 0;
                state.WillKnockdown = false;
                RecoverToIdle(ref state);
                break;

            case FighterLocomotionState.Wakeup when --state.WakeupTimer <= 0:
                state.SuperArmorDown = false;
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
            state.DownTimer = state.IsDefeated ? spec.RespawnFrames : spec.DownFrames;
            if (!state.SuperArmorDown)
            {
                state.InvincibleTimer = spec.DownFrames + spec.WakeupFrames + spec.WakeupInvincibleFrames;
            }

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

    /// <summary>撃破から、全快して初期位置へ復帰する。入力の履歴と、当たりの識別に使う攻撃番号だけは引き継ぐ。</summary>
    private static void Respawn(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        state = new FighterState
        {
            Tick = state.Tick,
            Team = state.Team,
            Hp = spec.MaxHp,
            Mp = spec.StartingMp,
            S = state.SpawnS,
            Y = state.SpawnY,
            SpawnS = state.SpawnS,
            SpawnY = state.SpawnY,
            Facing = state.Facing,
            Grounded = true,
            Locomotion = FighterLocomotionState.Idle,
            PrevButtons = state.PrevButtons,
            MoveDir = state.MoveDir,
            AttackInstanceId = state.AttackInstanceId,
            InvincibleTimer = spec.RespawnInvincibleFrames,
        };
        events |= FighterEvents.Respawned;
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

    private static void ClearSkillBuffer(ref FighterState state)
    {
        state.SkillBufferButton = InputButtons.None;
        state.SkillBufferTimer = 0;
    }

    private static void ClearAttack(ref FighterState state)
    {
        state.MoveSuperArmor = false;
        state.ActiveMove = MoveId.None;
        state.MoveTick = 0;
        state.MoveHitConnected = false;
        state.AttackFastFalling = false;
        state.MoveProjectileSuppressed = false;
        state.ChargeTicks = 0;
        state.AimAngleDeg = 0f;
        state.GravityFieldTicks = 0;
        state.MarkedTargets = 0;
    }
}
