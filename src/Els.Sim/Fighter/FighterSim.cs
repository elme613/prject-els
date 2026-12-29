namespace Els.Sim;

/// <summary>
/// ファイターの移動を1ティック(1/60秒)進める純粋関数。
/// 乱数・時刻・静的な可変状態に依存せず、結果は引数だけで決まる。
/// </summary>
public static class FighterSim
{
    public const int TicksPerSecond = 60;
    public const float Dt = 1f / 60f;

    private const InputButtons JumpButtons = InputButtons.Jump | InputButtons.Up;

    public static FighterState Step(
        in FighterState previous,
        InputFrame input,
        FighterSpec spec,
        LineMap map,
        out FighterEvents events)
    {
        var state = previous;
        events = FighterEvents.None;

        state.Tick++;
        state.StateTicks++;

        var held = input.Buttons;
        var pressed = held & ~previous.PrevButtons;

        state.MoveDir = ResolveMoveDir(previous.MoveDir, held, pressed);
        var dashDir = UpdateDoubleTap(ref state, held, pressed, spec);
        var jumpPressed = (pressed & JumpButtons) != 0;

        if (jumpPressed)
        {
            state.JumpBufferTimer = spec.JumpBufferFrames;
        }
        else if (state.JumpBufferTimer > 0)
        {
            state.JumpBufferTimer--;
        }

        if (state.DropThroughTimer > 0)
        {
            state.DropThroughTimer--;
        }

        if (state.Grounded)
        {
            UpdateGrounded(ref state, held, pressed, jumpPressed, dashDir, spec, map, ref events);
        }
        else
        {
            UpdateAirborne(ref state, pressed, dashDir, spec, ref events);
        }

        Integrate(ref state, spec, map, ref events);

        state.PrevButtons = held;
        return state;
    }

    /// <summary>左右同時押しは後から押した方を優先する（切り返しの取りこぼし防止）。</summary>
    private static int ResolveMoveDir(int previousDir, InputButtons held, InputButtons pressed)
    {
        var left = (held & InputButtons.Left) != 0;
        var right = (held & InputButtons.Right) != 0;
        if (left != right)
        {
            return right ? 1 : -1;
        }

        if (!left)
        {
            return 0;
        }

        var pressedDir = GetPressedDir(pressed);
        return pressedDir != 0 ? pressedDir : previousDir;
    }

    private static int GetPressedDir(InputButtons pressed) =>
        (pressed & (InputButtons.Left | InputButtons.Right)) switch
        {
            InputButtons.Left => -1,
            InputButtons.Right => 1,
            _ => 0,
        };

    /// <returns>このティックでダブルタップが成立した方向。不成立なら 0。</returns>
    private static int UpdateDoubleTap(ref FighterState state, InputButtons held, InputButtons pressed, FighterSpec spec)
    {
        if (state.DoubleTapDir != 0)
        {
            var tapButton = state.DoubleTapDir > 0 ? InputButtons.Right : InputButtons.Left;
            if ((held & tapButton) == 0)
            {
                state.DoubleTapReleased = true;
            }
        }

        var dir = GetPressedDir(pressed);
        if (dir != 0)
        {
            if (dir == state.DoubleTapDir && state.DoubleTapReleased && state.DoubleTapTimer > 0)
            {
                ClearDoubleTap(ref state);
                return dir;
            }

            state.DoubleTapDir = dir;
            state.DoubleTapTimer = spec.DoubleTapFrames;
            state.DoubleTapReleased = false;
        }
        else if (state.DoubleTapTimer > 0 && --state.DoubleTapTimer == 0)
        {
            ClearDoubleTap(ref state);
        }

        return 0;
    }

    private static void ClearDoubleTap(ref FighterState state)
    {
        state.DoubleTapDir = 0;
        state.DoubleTapTimer = 0;
        state.DoubleTapReleased = false;
    }

    private static void UpdateGrounded(
        ref FighterState state,
        InputButtons held,
        InputButtons pressed,
        bool jumpPressed,
        int dashDir,
        FighterSpec spec,
        LineMap map,
        ref FighterEvents events)
    {
        // ダッシュ成立はジャンプより先に反映し、同時押しでもダッシュジャンプになるようにする。
        if (dashDir != 0)
        {
            state.Facing = dashDir;
            state.DashMomentum = true;
        }

        // 着地硬直中の「↓を押したままジャンプ」は急降下直後の跳び直しなので、足場降りよりジャンプを優先する。
        var dropByJump = jumpPressed
            && (held & InputButtons.Down) != 0
            && state.Locomotion != FighterLocomotionState.Landing;
        if (((pressed & InputButtons.Down) != 0 || dropByJump) && map.CanDropThrough(state.S, state.Y))
        {
            StartDropThrough(ref state, spec, ref events);
            return;
        }

        if (state.JumpBufferTimer > 0)
        {
            StartJump(ref state, spec, ref events);
            return;
        }

        if (dashDir != 0)
        {
            StartDash(ref state, spec, ref events);
            return;
        }

        if (state.Locomotion == FighterLocomotionState.Dash && state.MoveDir == state.Facing)
        {
            state.VelS = state.Facing * spec.DashSpeed;
            return;
        }

        if (state.Locomotion == FighterLocomotionState.Landing)
        {
            // ダッシュの勢いが残っている間は、進行方向を入れ直すだけで走り出せる。
            if (state.DashMomentum && state.MoveDir == state.Facing)
            {
                StartDash(ref state, spec, ref events);
                return;
            }

            if (state.MoveDir == -state.Facing)
            {
                state.DashMomentum = false;
            }

            if (--state.LandingTimer > 0)
            {
                state.VelS = 0f;
                return;
            }
        }

        state.LandingTimer = 0;
        state.DashMomentum = false;
        state.VelS = state.MoveDir * spec.WalkSpeed;
        if (state.MoveDir != 0)
        {
            state.Facing = state.MoveDir;
            SetLocomotion(ref state, FighterLocomotionState.Walk);
        }
        else
        {
            SetLocomotion(ref state, FighterLocomotionState.Idle);
        }
    }

    private static void UpdateAirborne(
        ref FighterState state,
        InputButtons pressed,
        int dashDir,
        FighterSpec spec,
        ref FighterEvents events)
    {
        // 地上と同じく、ダッシュ成立はジャンプ（コヨーテ）より先に反映してダッシュジャンプにつなげる。
        if (dashDir != 0)
        {
            state.Facing = dashDir;
            state.DashMomentum = true;
        }

        if (state.CoyoteTimer > 0)
        {
            if (state.JumpBufferTimer > 0)
            {
                StartJump(ref state, spec, ref events);
                return;
            }

            state.CoyoteTimer--;
        }

        if (dashDir != 0)
        {
            StartAirDash(ref state, spec, ref events);
        }

        if ((pressed & InputButtons.Down) != 0 && !state.IsFastFalling)
        {
            state.CoyoteTimer = 0;
            state.CanReverseJump = false;
            SetLocomotion(ref state, FighterLocomotionState.FastFall);
            events |= FighterEvents.FastFallStarted;
        }

        UpdateAirControl(ref state, spec, ref events);
    }

    private static void UpdateAirControl(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        var dir = state.MoveDir;

        if (dir == 0)
        {
            // 切り返し直後に離したときは、逆向きに残った速度を素早く止める（ちょん押しブレーキ）。
            var deceleration = state.VelS * state.Facing < 0f ? spec.DashAirBrake
                : state.DashMomentum ? spec.DashAirDrag
                : spec.AirFriction;
            state.VelS = MoveToward(state.VelS, 0f, deceleration * Dt);
            return;
        }

        if (state.DashMomentum && dir == -state.Facing)
        {
            if (state.CanReverseJump && state.VelY >= spec.ReverseJumpMinVelY && !state.IsFastFalling)
            {
                // 発動ティックは空中加速を通さず、蹴り出しの速度をそのまま活かす。
                StartReverseJump(ref state, dir, spec, ref events);
                return;
            }

            CancelAirDashMomentum(ref state);
        }

        state.Facing = dir;

        if (state.DashMomentum)
        {
            // 目標以上の勢いはそのまま維持し、足りないときだけ加速する。
            var dashSpeed = state.Locomotion == FighterLocomotionState.AirDash ? spec.AirDashSpeed : spec.DashSpeed;
            if (state.VelS * dir < dashSpeed)
            {
                state.VelS = MoveToward(state.VelS, dir * dashSpeed, spec.DashAirBrake * Dt);
            }
        }
        else if (state.VelS * dir < 0f)
        {
            // 逆向きの速度はまず素早く止め、そこから通常の空中加速に移る。
            state.VelS = MoveToward(state.VelS, 0f, spec.DashAirBrake * Dt);
        }
        else
        {
            // 三角飛びの蹴り出しなど、空中速度を超えた勢いは緩やかに落とす。
            var rate = state.VelS * dir > spec.AirSpeed ? spec.AirFriction : spec.AirAcceleration;
            state.VelS = MoveToward(state.VelS, dir * spec.AirSpeed, rate * Dt);
        }
    }

    /// <summary>空中の逆方向入力でダッシュ状態を解き、通常の空中ステートへ戻す。急降下は続ける。</summary>
    private static void CancelAirDashMomentum(ref FighterState state)
    {
        state.DashMomentum = false;
        if (state.Locomotion is FighterLocomotionState.DashJump or FighterLocomotionState.AirDash)
        {
            SetLocomotion(ref state, state.VelY > 0f ? FighterLocomotionState.Jump : FighterLocomotionState.Fall);
        }
    }

    /// <summary>反転三角飛び（ダッシュジャンプ直後の、上昇の勢いが強い間のみ）。ダッシュの勢いを捨てる代わりに、逆方向の高いジャンプへ変える。</summary>
    private static void StartReverseJump(ref FighterState state, int dir, FighterSpec spec, ref FighterEvents events)
    {
        state.CanReverseJump = false;
        state.DashMomentum = false;
        state.Facing = dir;
        state.VelS = dir * spec.ReverseJumpSpeed;
        state.VelY = MathF.Max(state.VelY, spec.ReverseJumpVelocity);
        state.Locomotion = FighterLocomotionState.Jump;
        state.StateTicks = 0;
        events |= FighterEvents.Jumped | FighterEvents.ReverseJumped;
    }

    private static void Integrate(ref FighterState state, FighterSpec spec, LineMap map, ref FighterEvents events)
    {
        var targetS = state.S + (state.VelS * Dt);
        state.S = map.ClampS(targetS);
        if (state.S != targetS)
        {
            state.VelS = 0f;
        }

        if (state.Grounded)
        {
            if (!map.IsSupported(state.S, state.Y))
            {
                state.Grounded = false;
                state.LandingTimer = 0;
                state.CoyoteTimer = spec.CoyoteFrames;
                SetLocomotion(ref state, FighterLocomotionState.Fall);
                events |= FighterEvents.LeftGround;
            }

            return;
        }

        state.VelY = state.IsFastFalling
            ? spec.FastFallVelocity
            : MathF.Max(state.VelY - (spec.Gravity * Dt), -spec.MaxFallSpeed);

        // 三角飛びは上昇の勢いが強い間だけで、下限速度を下回ったら権利を失う。
        // 着地時の先行入力ジャンプが得る権利を消さないよう、着地判定より先に失わせる。
        if (!state.Grounded && state.VelY < spec.ReverseJumpMinVelY)
        {
            state.CanReverseJump = false;
        }

        var nextY = state.Y + (state.VelY * Dt);
        if (state.VelY <= 0f)
        {
            float? ignoredY = state.DropThroughTimer > 0 ? state.DropThroughY : null;
            if (map.TryFindLanding(state.S, state.Y, nextY, ignoredY, out var landingY))
            {
                Land(ref state, landingY, spec, ref events);
                return;
            }

            // 空中ダッシュは下降中も着地か急降下まで続く。
            if (!state.IsFastFalling && state.Locomotion != FighterLocomotionState.AirDash)
            {
                SetLocomotion(ref state, FighterLocomotionState.Fall);
            }
        }

        state.Y = nextY;
    }

    private static void Land(ref FighterState state, float landingY, FighterSpec spec, ref FighterEvents events)
    {
        state.Y = landingY;
        state.VelY = 0f;
        state.Grounded = true;
        state.CanReverseJump = false;
        state.CoyoteTimer = 0;
        state.DropThroughTimer = 0;
        state.DropThroughY = 0f;
        events |= FighterEvents.Landed;

        // 先行入力ジャンプとダッシュ継続は、着地したそのティックで硬直を飛ばして発動する。
        if (state.JumpBufferTimer > 0)
        {
            StartJump(ref state, spec, ref events);
        }
        else if (state.DashMomentum && state.MoveDir == state.Facing)
        {
            StartDash(ref state, spec, ref events);
        }
        else
        {
            state.VelS = 0f;
            state.LandingTimer = spec.LandingFrames;
            SetLocomotion(ref state, FighterLocomotionState.Landing);
        }
    }

    private static void StartDash(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        state.LandingTimer = 0;
        state.DashMomentum = true;
        state.VelS = state.Facing * spec.DashSpeed;
        SetLocomotion(ref state, FighterLocomotionState.Dash);
        events |= FighterEvents.DashStarted;
    }

    /// <summary>空中ダッシュへ移行する。向きと勢いは呼び出し側で設定済みの前提。</summary>
    private static void StartAirDash(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        // 空中ダッシュ→反転の繰り返しで上昇し続けられないよう、三角飛びの権利を失わせる。
        state.CanReverseJump = false;

        // 同方向へ空中ダッシュ速度以上で飛んでいるときは、その勢いを落とさない。
        if (state.VelS * state.Facing < spec.AirDashSpeed)
        {
            state.VelS = state.Facing * spec.AirDashSpeed;
        }

        // 急降下からの移行では通常の落下速度に戻す（上向きの浮きは与えない）。
        state.VelY = MathF.Max(state.VelY, -spec.MaxFallSpeed);

        // 空中ダッシュ中の再入力でも経過ティックを数え直すため、SetLocomotion は使わない。
        state.Locomotion = FighterLocomotionState.AirDash;
        state.StateTicks = 0;
        events |= FighterEvents.DashStarted;
    }

    private static void StartJump(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        LeaveGround(ref state);

        // 逆方向を入れているときは勢いを捨て、入力方向への通常ジャンプにする。
        if (state.DashMomentum && state.MoveDir != -state.Facing)
        {
            state.VelS = state.Facing * spec.DashJumpSpeed;
            state.VelY = spec.DashJumpVelocity;
            state.CanReverseJump = true;
            state.Locomotion = FighterLocomotionState.DashJump;
            events |= FighterEvents.Jumped | FighterEvents.DashJumped;
        }
        else
        {
            state.DashMomentum = false;
            if (state.MoveDir != 0)
            {
                state.Facing = state.MoveDir;
            }

            state.VelS = state.MoveDir * spec.AirSpeed;
            state.VelY = spec.JumpVelocity;
            state.Locomotion = FighterLocomotionState.Jump;
            events |= FighterEvents.Jumped;
        }

        state.StateTicks = 0;
    }

    private static void StartDropThrough(ref FighterState state, FighterSpec spec, ref FighterEvents events)
    {
        LeaveGround(ref state);
        state.DropThroughTimer = spec.DropThroughFrames;
        state.DropThroughY = state.Y;
        state.VelY = spec.DropThroughVelocity;
        SetLocomotion(ref state, FighterLocomotionState.Fall);
        events |= FighterEvents.DroppedThrough;
    }

    private static void LeaveGround(ref FighterState state)
    {
        state.Grounded = false;
        state.CanReverseJump = false;
        state.LandingTimer = 0;
        state.CoyoteTimer = 0;
        state.JumpBufferTimer = 0;
    }

    private static void SetLocomotion(ref FighterState state, FighterLocomotionState next)
    {
        if (state.Locomotion != next)
        {
            state.Locomotion = next;
            state.StateTicks = 0;
        }
    }

    private static float MoveToward(float value, float target, float maxDelta) =>
        MathF.Abs(target - value) <= maxDelta ? target : value + (MathF.Sign(target - value) * maxDelta);
}
