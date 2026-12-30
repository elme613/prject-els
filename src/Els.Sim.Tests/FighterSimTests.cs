using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

public class FighterSimTests
{
    private const float PlatformY = 2.3f;
    private const float UpperPlatformY = 4.6f;

    private static readonly FighterSpec Spec = FighterSpec.Default;

    private static readonly LineMap FlatMap = new(0f, 60f, 0f);

    private static readonly LineMap PlatformMap = new(
        0f,
        60f,
        0f,
        [new PlatformDef(10f, 20f, PlatformY), new PlatformDef(10f, 20f, UpperPlatformY)]);

    /// <summary>ランダム入力でも足場の乗り降りが必ず起きる狭いマップ（決定論テスト用）。</summary>
    private static readonly LineMap CompactMap = new(
        0f,
        16f,
        0f,
        [new PlatformDef(1f, 6f, PlatformY), new PlatformDef(9f, 15f, PlatformY), new PlatformDef(4f, 12f, UpperPlatformY)]);

    /// <summary>入力を流し込み、直近ティックのイベントと累積イベントを記録する小さな実行器。</summary>
    private sealed class Runner(LineMap map, FighterState state)
    {
        public FighterState State = state;
        public FighterEvents LastEvents;
        public FighterEvents AllEvents;

        public Runner(LineMap map, float s = 30f)
            : this(map, FighterState.CreateGrounded(map, s))
        {
        }

        public Runner Hold(InputButtons buttons, int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
            {
                State = FighterSim.Step(State, new InputFrame(buttons), Spec, map, out LastEvents);
                AllEvents |= LastEvents;
            }

            return this;
        }

        /// <summary>条件が成立するまで同じ入力を続け、かかったティック数を返す。</summary>
        public int HoldUntil(InputButtons buttons, Func<Runner, bool> condition, int limit = 300)
        {
            for (var i = 1; i <= limit; i++)
            {
                Hold(buttons);
                if (condition(this))
                {
                    return i;
                }
            }

            throw new Xunit.Sdk.XunitException($"{limit}ティック以内に条件が成立しませんでした: {State}");
        }

        public int HoldUntilLanded(InputButtons buttons) => HoldUntil(buttons, r => r.Had(FighterEvents.Landed));

        /// <summary>空中で下降に転じる（急降下を出せるようになる）まで入力を続ける。</summary>
        public Runner ToApex(InputButtons buttons)
        {
            HoldUntil(buttons, r => !r.State.Grounded && r.State.VelY <= 0f);
            return this;
        }

        public bool Had(FighterEvents e) => (LastEvents & e) != 0;

        public Runner StartDash(InputButtons dir)
        {
            Hold(dir).Hold(None).Hold(dir);
            Assert.Equal(FighterLocomotionState.Dash, State.Locomotion);
            return this;
        }
    }

    private static FighterState OnPlatform(float y, float s = 15f) =>
        FighterState.CreateGrounded(PlatformMap, s) with { Y = y };

    // ---- 1. 歩行とステージ端 ----

    [Theory]
    [InlineData(Right, 1)]
    [InlineData(Left, -1)]
    public void Walk_ReachesFullSpeedImmediately_AndStopsImmediately(InputButtons button, int dir)
    {
        var r = new Runner(FlatMap).Hold(button);
        Assert.Equal(FighterLocomotionState.Walk, r.State.Locomotion);
        Assert.Equal(dir * Spec.WalkSpeed, r.State.VelS);
        Assert.Equal(dir, r.State.Facing);

        r.Hold(button, 59);
        Assert.Equal(30f + (dir * Spec.WalkSpeed), r.State.S, 0.01f);

        r.Hold(None);
        Assert.Equal(FighterLocomotionState.Idle, r.State.Locomotion);
        Assert.Equal(0f, r.State.VelS);
        Assert.Equal(dir, r.State.Facing);
    }

    [Theory]
    [InlineData(Right, 59f, 60f)]
    [InlineData(Left, 1f, 0f)]
    public void Walk_ClampsAtStageEdges(InputButtons button, float startS, float edgeS)
    {
        var r = new Runner(FlatMap, startS).Hold(button, 120);
        Assert.Equal(edgeS, r.State.S);
        Assert.Equal(0f, r.State.VelS);
        Assert.True(r.State.Grounded);
    }

    [Fact]
    public void OppositeDirections_LastPressedWins()
    {
        var r = new Runner(FlatMap).Hold(Right, 5).Hold(Right | Left, 5);
        Assert.Equal(-Spec.WalkSpeed, r.State.VelS);

        r.Hold(Right);
        Assert.Equal(Spec.WalkSpeed, r.State.VelS);
    }

    // ---- 2. ダブルタップダッシュ ----

    [Theory]
    [InlineData(Right, 1)]
    [InlineData(Left, -1)]
    public void DoubleTap_StartsDash_AndHoldMaintainsIt(InputButtons button, int dir)
    {
        var r = new Runner(FlatMap).Hold(button, 2).Hold(None, 3).Hold(button);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.True(r.Had(FighterEvents.DashStarted));
        Assert.Equal(dir * Spec.DashSpeed, r.State.VelS);

        r.Hold(button, 60);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);

        r.Hold(None);
        Assert.Equal(FighterLocomotionState.Idle, r.State.Locomotion);
        Assert.False(r.State.DashMomentum);
    }

    [Fact]
    public void DoubleTap_WindowBoundary()
    {
        // 1回目の押下から DoubleTapFrames ティック後の押下までが受付範囲。
        var inTime = new Runner(FlatMap).Hold(Right).Hold(None, Spec.DoubleTapFrames - 1).Hold(Right);
        Assert.Equal(FighterLocomotionState.Dash, inTime.State.Locomotion);

        var late = new Runner(FlatMap).Hold(Right).Hold(None, Spec.DoubleTapFrames).Hold(Right);
        Assert.Equal(FighterLocomotionState.Walk, late.State.Locomotion);
    }

    [Fact]
    public void DoubleTap_RequiresSameDirectionAndRelease()
    {
        var alternating = new Runner(FlatMap).Hold(Right).Hold(None).Hold(Left).Hold(None).Hold(Right);
        Assert.Equal(FighterLocomotionState.Walk, alternating.State.Locomotion);

        var held = new Runner(FlatMap).Hold(Right, 30);
        Assert.Equal(FighterLocomotionState.Walk, held.State.Locomotion);
    }

    [Fact]
    public void Dash_OppositeInput_TurnsImmediately_AndCanDashBack()
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right, 10).Hold(Left);
        Assert.Equal(FighterLocomotionState.Walk, r.State.Locomotion);
        Assert.Equal(-Spec.WalkSpeed, r.State.VelS);

        r.Hold(None).Hold(Left);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.Equal(-Spec.DashSpeed, r.State.VelS);
    }

    [Theory]
    [InlineData(Right, 1)]
    [InlineData(Left, -1)]
    public void DashButton_HeldWithDirection_Dashes_AndReleaseReturnsToWalk(InputButtons button, int dir)
    {
        var r = new Runner(FlatMap).Hold(button | Dash);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.True(r.Had(FighterEvents.DashStarted));
        Assert.Equal(dir * Spec.DashSpeed, r.State.VelS);

        r.Hold(button | Dash, 30);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);

        // 離したら歩きに戻る。方向だけではダッシュを維持しない。
        r.Hold(button);
        Assert.Equal(FighterLocomotionState.Walk, r.State.Locomotion);
        Assert.Equal(dir * Spec.WalkSpeed, r.State.VelS);
        Assert.False(r.State.DashMomentum);

        // 押し直せばその場でダッシュに戻り、方向を離せば止まる。
        r.Hold(button | Dash);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        r.Hold(Dash);
        Assert.Equal(FighterLocomotionState.Idle, r.State.Locomotion);
        Assert.Equal(0f, r.State.VelS);
    }

    [Fact]
    public void DashButton_TurnsInstantly_AndJumpsIntoDashJump()
    {
        var r = new Runner(FlatMap).Hold(Right | Dash, 10).Hold(Left | Dash);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.Equal(-1, r.State.Facing);
        Assert.Equal(-Spec.DashSpeed, r.State.VelS);

        r.Hold(Left | Dash | Jump);
        Assert.Equal(FighterLocomotionState.DashJump, r.State.Locomotion);
        Assert.True(r.State.DashMomentum);
    }

    [Fact]
    public void DashButton_Alone_DoesNotDash()
    {
        var r = new Runner(FlatMap).Hold(Dash, 10);
        Assert.Equal(FighterLocomotionState.Idle, r.State.Locomotion);
        Assert.Equal(0f, r.State.VelS);
    }

    // ---- 3. ジャンプ / ダッシュジャンプ ----

    [Theory]
    [InlineData(Jump)]
    [InlineData(Up)]
    public void Jump_HeldButton_RepeatsOnEveryLandingTick_UntilReleased(InputButtons button)
    {
        var r = new Runner(FlatMap).Hold(button);
        AssertRepeatsJump(r, button, FighterLocomotionState.Jump, Spec.JumpVelocity);

        // 離せばそこで止まる。
        r.HoldUntilLanded(None);
        Assert.False(r.Had(FighterEvents.Jumped));
        Assert.Equal(FighterLocomotionState.Landing, r.State.Locomotion);
    }

    [Fact]
    public void DashJump_HeldButtons_RepeatDashJump()
    {
        var r = new Runner(FlatMap, 5f).StartDash(Right).Hold(Right | Jump);
        AssertRepeatsJump(r, Right | Jump, FighterLocomotionState.DashJump, Spec.DashJumpVelocity);
    }

    /// <summary>押しっぱなしの間、着地したそのティックで同じジャンプが出続けること。</summary>
    private static void AssertRepeatsJump(Runner r, InputButtons held, FighterLocomotionState expected, float velY)
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.True(r.Had(FighterEvents.Jumped));
            Assert.Equal(expected, r.State.Locomotion);
            r.HoldUntilLanded(held);
        }

        Assert.True(r.Had(FighterEvents.Jumped));
        Assert.Equal(expected, r.State.Locomotion);
        Assert.Equal(velY, r.State.VelY);
        Assert.False(r.State.Grounded);
    }

    [Fact]
    public void Jump_WithDownHeldOnGround_IsSameHeightAsNormalJump()
    {
        // ↓を押していても、床の上では通常のジャンプ・ダッシュジャンプのまま変わらない。
        Assert.Equal(NormalJumpApex(), Apex(new Runner(FlatMap).Hold(Down, 5).Hold(Down | Jump), Down));

        var dash = new Runner(FlatMap).StartDash(Right).Hold(Right | Down | Jump);
        Assert.Equal(FighterLocomotionState.DashJump, dash.State.Locomotion);
        Assert.True(dash.State.CanReverseJump);
        Assert.Equal(Apex(new Runner(FlatMap).StartDash(Right).Hold(Right | Jump), Right), Apex(dash, Right));
    }

    [Fact]
    public void DashJump_TravelsClearlyFartherThanNormalJump()
    {
        var normal = new Runner(FlatMap).Hold(Right, 5);
        var normalStart = normal.State.S;
        normal.Hold(Right | Jump);
        normal.HoldUntilLanded(Right);

        var dash = new Runner(FlatMap).StartDash(Right).Hold(Right, 5);
        var dashStart = dash.State.S;
        dash.Hold(Right | Jump);
        Assert.Equal(FighterLocomotionState.DashJump, dash.State.Locomotion);
        Assert.True(dash.Had(FighterEvents.DashJumped));
        dash.HoldUntilLanded(Right);

        var normalDistance = normal.State.S - normalStart;
        var dashDistance = dash.State.S - dashStart;
        Assert.True(dashDistance > normalDistance * 1.8f, $"dash={dashDistance}, normal={normalDistance}");
    }

    [Fact]
    public void DashJump_KeepsInertiaInNeutral()
    {
        var neutral = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).Hold(None, 15);
        Assert.True(neutral.State.DashMomentum);
        Assert.True(neutral.State.VelS > Spec.DashSpeed, $"VelS={neutral.State.VelS}");
    }

    [Fact]
    public void NormalJump_IsClearlyHigherThanDashJump()
    {
        var standing = NormalJumpApex();
        var walking = Apex(new Runner(FlatMap).Hold(Right, 5).Hold(Right | Jump), Right);
        var dash = Apex(new Runner(FlatMap).StartDash(Right).Hold(Right | Jump), Right);

        Assert.Equal(standing, walking);
        Assert.True(standing > dash + 1f, $"normal={standing}, dash={dash}");
        Assert.InRange(dash, PlatformY, UpperPlatformY);
        Assert.InRange(standing, PlatformY, UpperPlatformY);
    }

    // ---- 反転三角飛び ----

    /// <summary>直前のジャンプから下降に転じるまで入力を続け、最高到達高度を返す。</summary>
    private static float Apex(Runner r, InputButtons held)
    {
        return r.ToApex(held).State.Y;
    }

    private static float NormalJumpApex() => Apex(new Runner(FlatMap).Hold(Jump), None);

    [Theory]
    [InlineData(Right, Left, -1, 0)]
    [InlineData(Right, Left, -1, 3)]
    [InlineData(Left, Right, 1, 3)]
    [InlineData(Right, Left, -1, 6)] // 受付の最後のティック。
    [InlineData(Left, Right, 1, 6)]
    public void DashJump_OppositeInput_ReverseJumpsOnFirstTick_AndLandsNormally(
        InputButtons forward, InputButtons back, int backDir, int airTicks)
    {
        var r = new Runner(FlatMap).StartDash(forward).Hold(forward | Jump).Hold(forward, airTicks);
        Assert.Equal(-backDir * Spec.DashJumpSpeed, r.State.VelS);
        Assert.True(r.State.DashMomentum);
        Assert.True(r.State.CanReverseJump);
        Assert.True(r.State.VelY >= Spec.ReverseJumpMinVelY);

        r.Hold(back);
        Assert.True(r.Had(FighterEvents.Jumped));
        Assert.True(r.Had(FighterEvents.ReverseJumped));
        Assert.Equal(backDir, r.State.Facing);
        Assert.False(r.State.DashMomentum);
        Assert.False(r.State.CanReverseJump);
        Assert.Equal(FighterLocomotionState.Jump, r.State.Locomotion);
        Assert.Equal(0, r.State.StateTicks);
        Assert.Equal(backDir * Spec.ReverseJumpSpeed, r.State.VelS);

        // 他のジャンプと同じく、発動ティックの終わりには1ティック分の重力が引かれている。
        Assert.Equal(Spec.ReverseJumpVelocity - (Spec.Gravity * FighterSim.Dt), r.State.VelY, 0.001f);

        // 発動位置が最も低くても、通常ジャンプより明確に高く上がる。
        var apex = Apex(new Runner(FlatMap, r.State), back);
        Assert.True(apex > NormalJumpApex() + 0.4f, $"reverse={apex}, normal={NormalJumpApex()}");

        // 蹴り出しは即座に潰れず、滑らかに空中速度へ落ち着く。
        r.Hold(back);
        Assert.InRange(r.State.VelS * backDir, Spec.AirSpeed + 0.5f, Spec.ReverseJumpSpeed);
        AssertReversesToAirSpeedAndLandsWithoutDash(r, back, backDir);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)] // 受付の最後のティック。
    public void ReverseJump_ReachesUpperPlatformFromGround(int airTicks)
    {
        var r = new Runner(PlatformMap, 14f).StartDash(Right).Hold(Right | Jump).Hold(Right, airTicks).Hold(Left);
        Assert.True(r.Had(FighterEvents.ReverseJumped));
        r.HoldUntilLanded(Left);
        Assert.Equal(UpperPlatformY, r.State.Y);
    }

    [Fact]
    public void ReverseJump_ReleaseSlowsWithAirFriction()
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).Hold(Right, 5).Hold(Left).Hold(None);
        Assert.Equal(-(Spec.ReverseJumpSpeed - (Spec.AirFriction * FighterSim.Dt)), r.State.VelS, 0.001f);

        r.HoldUntilLanded(None);
        Assert.Equal(-1, r.State.Facing);
        Assert.Equal(FighterLocomotionState.Landing, r.State.Locomotion);
    }

    /// <summary>1ティックの逆方向入力で、三角飛びにならずダッシュ状態だけが解けること。</summary>
    private static void AssertReversesWithoutJump(Runner r, InputButtons back)
    {
        Assert.True(r.State.DashMomentum);
        Assert.False(r.State.CanReverseJump);
        var velY = r.State.VelY;

        r.Hold(back);
        Assert.Equal(FighterEvents.None, r.LastEvents);
        Assert.False(r.State.DashMomentum);
        Assert.True(r.State.VelY <= velY, $"VelY: {velY} -> {r.State.VelY}");
    }

    [Theory]
    [InlineData(Right, Left, -1, 7)] // 受付が切れた最初のティック。
    [InlineData(Left, Right, 1, 7)]
    [InlineData(Right, Left, -1, 15)]
    [InlineData(Left, Right, 1, 15)]
    [InlineData(Right, Left, -1, 22)] // 頂点直前（上昇中の最後のティック）。
    public void ReverseJump_NotAvailableAfterWindow(
        InputButtons forward, InputButtons back, int backDir, int airTicks)
    {
        var r = new Runner(FlatMap).StartDash(forward).Hold(forward | Jump).Hold(forward, airTicks);
        Assert.InRange(r.State.VelY, 0.001f, Spec.ReverseJumpMinVelY - 0.001f);
        Assert.Equal(FighterLocomotionState.DashJump, r.State.Locomotion);
        var velS = r.State.VelS;
        var velY = r.State.VelY;

        // 向き反転・ダッシュ解除・減速だけが起き、上昇は重力どおりに続く。
        AssertReversesWithoutJump(r, back);
        Assert.Equal(backDir, r.State.Facing);
        Assert.Equal(MathF.Abs(velS) - (Spec.DashAirBrake * FighterSim.Dt), MathF.Abs(r.State.VelS), 0.001f);
        Assert.Equal(velY - (Spec.Gravity * FighterSim.Dt), r.State.VelY, 0.001f);

        // 押し続けても、着地するまで三角飛びは出ない。
        r.HoldUntil(back, x =>
        {
            Assert.False(x.Had(FighterEvents.ReverseJumped));
            return x.State.Grounded;
        });
    }

    [Theory]
    [InlineData(Right, Left, -1, 0)] // 落下に転じた直後。
    [InlineData(Left, Right, 1, 0)]
    [InlineData(Right, Left, -1, 10)]
    [InlineData(Right, Left, -1, 20)] // 着地直前。
    public void ReverseJump_NotAvailableWhileFalling(
        InputButtons forward, InputButtons back, int backDir, int fallTicks)
    {
        var r = new Runner(FlatMap).StartDash(forward).Hold(forward | Jump);
        r.HoldUntil(forward, x => x.State.VelY <= 0f);
        r.Hold(forward, fallTicks);
        Assert.False(r.State.Grounded);
        Assert.Equal(FighterLocomotionState.Fall, r.State.Locomotion);
        var velS = r.State.VelS;

        AssertReversesWithoutJump(r, back);
        Assert.Equal(backDir, r.State.Facing);
        Assert.Equal(FighterLocomotionState.Fall, r.State.Locomotion);
        Assert.Equal(MathF.Abs(velS) - (Spec.DashAirBrake * FighterSim.Dt), MathF.Abs(r.State.VelS), 0.001f);

        // 押し続けても、着地するまで再上昇しない。
        r.HoldUntil(back, x =>
        {
            Assert.False(x.Had(FighterEvents.ReverseJumped));
            Assert.True(x.State.VelY <= 0f);
            return x.State.Grounded;
        });
    }

    [Theory]
    [InlineData(Right, Left)] // 逆方向へ空中ダッシュしてから、さらに反転する。
    [InlineData(Left, Right)] // 元の方向へ空中ダッシュし直してから反転する。
    public void ReverseJump_OnlyOncePerAirtime(InputButtons secondBack, InputButtons airDashDir)
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).Hold(Right, 5).Hold(Left);
        Assert.True(r.Had(FighterEvents.ReverseJumped));

        r.Hold(None, Spec.DoubleTapFrames).Hold(airDashDir).Hold(None).Hold(airDashDir);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        AssertReversesWithoutJump(r, secondBack);

        // 着地後のダッシュジャンプでは、また三角飛びできる。
        r.HoldUntilLanded(None);
        r.Hold(None, 20).StartDash(Right).Hold(Right | Jump).Hold(Left);
        Assert.True(r.Had(FighterEvents.ReverseJumped));
    }

    [Fact]
    public void ReverseJump_NotAvailableFromAirDash()
    {
        var fromNormalJump = new Runner(FlatMap).Hold(Jump).Hold(Right).Hold(None).Hold(Right);
        Assert.Equal(FighterLocomotionState.AirDash, fromNormalJump.State.Locomotion);
        AssertReversesWithoutJump(fromNormalJump, Left);

        var fromDashJump = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).Hold(None).Hold(Right).Hold(None).Hold(Right);
        Assert.Equal(FighterLocomotionState.AirDash, fromDashJump.State.Locomotion);
        AssertReversesWithoutJump(fromDashJump, Left);
    }

    [Fact]
    public void ReverseJump_NotAvailableAfterDashingOffPlatform()
    {
        var r = new Runner(PlatformMap, OnPlatform(UpperPlatformY, 18f)).StartDash(Right);
        r.HoldUntil(Right, x => !x.State.Grounded);
        AssertReversesWithoutJump(r, Left);
    }

    /// <summary>空中反転後に押し続けると通常の空中速度で頭打ちになり、着地してもダッシュしないこと。</summary>
    private static void AssertReversesToAirSpeedAndLandsWithoutDash(Runner r, InputButtons back, int backDir)
    {
        var ticks = r.HoldUntil(back, x => x.State.VelS == backDir * Spec.AirSpeed);
        Assert.InRange(ticks, 1, 12);
        Assert.False(r.State.Grounded);

        r.HoldUntil(back, x =>
        {
            Assert.True(MathF.Abs(x.State.VelS) <= Spec.AirSpeed);
            Assert.False(x.State.DashMomentum);
            return x.State.Grounded;
        });
        Assert.Equal(FighterLocomotionState.Landing, r.State.Locomotion);

        r.HoldUntil(back, x => x.State.Locomotion != FighterLocomotionState.Landing);
        Assert.Equal(FighterLocomotionState.Walk, r.State.Locomotion);
    }

    [Fact]
    public void AirDash_TapOppositeAndRelease_BrakesQuicklyToStop()
    {
        var r = new Runner(FlatMap).Hold(Jump).Hold(Right).Hold(None).Hold(Right).Hold(Left, 2);
        Assert.True(r.State.VelS > 0f);

        r.Hold(None, 4);
        Assert.Equal(0f, r.State.VelS);
        Assert.Equal(-1, r.State.Facing);

        // 離したままなら逆方向へは流れず、その場に降りる。
        var s = r.State.S;
        r.HoldUntilLanded(None);
        Assert.Equal(s, r.State.S);
        Assert.Equal(FighterLocomotionState.Landing, r.State.Locomotion);
    }

    [Fact]
    public void CoyoteTime_AllowsJumpShortlyAfterWalkingOffPlatform()
    {
        Runner WalkOff()
        {
            var r = new Runner(PlatformMap, OnPlatform(PlatformY, 19.9f));
            r.HoldUntil(Right, x => !x.State.Grounded);
            return r;
        }

        var inTime = WalkOff().Hold(Right, Spec.CoyoteFrames - 1).Hold(Right | Jump);
        Assert.Equal(FighterLocomotionState.Jump, inTime.State.Locomotion);

        var late = WalkOff().Hold(Right, Spec.CoyoteFrames).Hold(Right | Jump);
        Assert.Equal(FighterLocomotionState.Fall, late.State.Locomotion);
    }

    // ---- 空中ダッシュ ----

    [Theory]
    [InlineData(Right, 1, 3)]
    [InlineData(Left, -1, 3)]
    [InlineData(Right, 1, 32)]
    [InlineData(Left, -1, 32)]
    public void AirDoubleTap_StartsAirDashImmediately_AndLandsIntoDash(InputButtons button, int dir, int airTicks)
    {
        var r = new Runner(FlatMap).Hold(Jump).Hold(None, airTicks);
        Assert.Equal(airTicks < 20 ? FighterLocomotionState.Jump : FighterLocomotionState.Fall, r.State.Locomotion);

        r.Hold(button).Hold(None);
        Assert.False(r.State.DashMomentum);
        var velY = r.State.VelY;

        r.Hold(button);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        Assert.Equal(0, r.State.StateTicks);
        Assert.True(r.State.DashMomentum);
        Assert.Equal(dir, r.State.Facing);
        Assert.Equal(dir * Spec.AirDashSpeed, r.State.VelS);
        Assert.True(r.State.VelY < velY); // 上向きの浮きは足さない。
        Assert.True(r.Had(FighterEvents.DashStarted));

        // 下降に入っても Fall に上書きされず、着地まで AirDash が続く。
        r.HoldUntil(button, x =>
        {
            Assert.True(x.State.Grounded || x.State.Locomotion == FighterLocomotionState.AirDash);
            return x.State.Grounded;
        });
        Assert.True(r.Had(FighterEvents.Landed));
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.Equal(dir * Spec.DashSpeed, r.State.VelS);
    }

    [Fact]
    public void AirDash_IsFastestMove()
    {
        Assert.True(Spec.WalkSpeed < Spec.DashSpeed);
        Assert.True(Spec.DashSpeed < Spec.DashJumpSpeed);
        Assert.True(Spec.DashJumpSpeed < Spec.AirDashSpeed);
    }

    [Fact]
    public void AirDash_FromDashJump_AcceleratesToAirDashSpeed_AndHoldKeepsIt()
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).Hold(Right, 12);
        Assert.Equal(Spec.DashJumpSpeed, r.State.VelS);

        r.Hold(None).Hold(Right).Hold(None).Hold(Right);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        Assert.Equal(Spec.AirDashSpeed, r.State.VelS);

        r.Hold(Right, 5);
        Assert.Equal(Spec.AirDashSpeed, r.State.VelS);

        // 少し離して減速しても、押し直せば空中ダッシュ速度へ戻る。
        r.Hold(None, 5);
        Assert.True(r.State.VelS < Spec.AirDashSpeed);
        r.Hold(Right, 2);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        Assert.Equal(Spec.AirDashSpeed, r.State.VelS);
    }

    [Fact]
    public void AirDash_DoubleTapOpposite_ReversesInstantly()
    {
        var r = new Runner(FlatMap).Hold(Jump).Hold(Right).Hold(None).Hold(Right).Hold(Left).Hold(None);
        Assert.False(r.State.DashMomentum);
        Assert.True(r.State.VelS > 0f);

        r.Hold(Left);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        Assert.True(r.State.DashMomentum);
        Assert.Equal(-Spec.AirDashSpeed, r.State.VelS);

        r.HoldUntilLanded(Left);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.Equal(-Spec.DashSpeed, r.State.VelS);
    }

    [Theory]
    [InlineData(3, FighterLocomotionState.Jump)]
    [InlineData(30, FighterLocomotionState.Fall)]
    public void AirDash_OppositeInput_CancelsDashOnFirstTick_AndLandsNormally(
        int dashTicks, FighterLocomotionState expected)
    {
        var r = new Runner(FlatMap).Hold(Jump).Hold(Right).Hold(None).Hold(Right, dashTicks);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);

        r.Hold(Left);
        Assert.Equal(-1, r.State.Facing);
        Assert.False(r.State.DashMomentum);
        Assert.Equal(expected, r.State.Locomotion);

        // 速度は慣性を残したまま減速し始める。
        Assert.Equal(Spec.AirDashSpeed - (Spec.DashAirBrake * FighterSim.Dt), r.State.VelS, 0.001f);

        AssertReversesToAirSpeedAndLandsWithoutDash(r, Left, -1);
    }

    [Fact]
    public void DashFastFall_OppositeInput_CancelsDashButKeepsFastFall()
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).ToApex(Right).Hold(Right | Down);
        Assert.True(r.State.IsFastFalling);

        AssertReversesWithoutJump(r, Left);
        Assert.Equal(-1, r.State.Facing);
        Assert.Equal(FighterLocomotionState.FastFall, r.State.Locomotion);
        Assert.Equal(Spec.FastFallVelocity, r.State.VelY);

        r.HoldUntilLanded(Left);
        Assert.Equal(FighterLocomotionState.Landing, r.State.Locomotion);
    }

    [Fact]
    public void AirDoubleTap_DuringFastFall_CancelsIntoAirDash()
    {
        var start = FighterState.CreateGrounded(FlatMap, 30f) with
        {
            Y = 20f,
            Grounded = false,
            Locomotion = FighterLocomotionState.Fall,
        };

        // ↓を押しっぱなしでも、ダブルタップが成立すれば急降下は解除される。
        var r = new Runner(FlatMap, start).Hold(Down).Hold(Down | Right).Hold(Down);
        Assert.True(r.State.IsFastFalling);
        Assert.Equal(Spec.FastFallVelocity, r.State.VelY);

        r.Hold(Down | Right);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
        Assert.False(r.State.IsFastFalling);
        Assert.Equal(-Spec.MaxFallSpeed, r.State.VelY);
        Assert.Equal(Spec.AirDashSpeed, r.State.VelS);
        Assert.True(r.Had(FighterEvents.DashStarted));

        r.Hold(Down | Right, 5);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);
    }

    [Fact]
    public void AirDash_FastFall_KeepsMomentum_AndLandsIntoDash()
    {
        var r = new Runner(FlatMap).Hold(Jump).Hold(None, 5).Hold(Right).Hold(None).Hold(Right, 3);
        Assert.Equal(FighterLocomotionState.AirDash, r.State.Locomotion);

        r.ToApex(Right).Hold(Right | Down);
        Assert.Equal(FighterLocomotionState.FastFall, r.State.Locomotion);
        Assert.True(r.Had(FighterEvents.FastFallStarted));
        Assert.True(r.State.DashMomentum);
        Assert.Equal(Spec.AirDashSpeed, r.State.VelS);

        r.HoldUntilLanded(Right);
        Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
        Assert.Equal(Spec.DashSpeed, r.State.VelS);
    }

    [Fact]
    public void AirDoubleTap_WithJumpDuringCoyoteTime_BecomesDashJump()
    {
        var r = new Runner(PlatformMap, OnPlatform(PlatformY, 19.9f));
        r.HoldUntil(Right, x => !x.State.Grounded);
        r.Hold(None).Hold(Right | Jump);
        Assert.Equal(FighterLocomotionState.DashJump, r.State.Locomotion);
        Assert.Equal(Spec.DashJumpSpeed, r.State.VelS);
    }

    // ---- 4. 急降下 ----

    [Fact]
    public void FastFall_ShortensTimeToLand()
    {
        var normal = new Runner(FlatMap).Hold(Jump).ToApex(None);
        var normalTicks = normal.HoldUntilLanded(None);

        var fast = new Runner(FlatMap).Hold(Jump).ToApex(None).Hold(Down);
        Assert.Equal(FighterLocomotionState.FastFall, fast.State.Locomotion);
        Assert.True(fast.Had(FighterEvents.FastFallStarted));
        Assert.Equal(Spec.FastFallVelocity, fast.State.VelY);
        var fastTicks = 1 + fast.HoldUntilLanded(Down);

        Assert.True(fastTicks * 2 <= normalTicks, $"fast={fastTicks}, normal={normalTicks}");
        Assert.Equal(0f, fast.State.Y);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FastFall_AvailableOnlyAfterRiseSlowsDown(bool dashJump)
    {
        var start = dashJump ? new Runner(FlatMap).StartDash(Right).Hold(Right | Jump) : new Runner(FlatMap).Hold(Jump);
        var apex = Apex(new Runner(FlatMap, start.State), None);
        var firstHeight = 0f;
        var risingTicks = 0;
        for (var r = start; r.State.VelY > 0f; r.Hold(None))
        {
            // 上昇中の各ティックから、それぞれ↓を押した場合を試す。
            var tried = new Runner(FlatMap, r.State).Hold(Down);
            var expected = r.State.VelY <= Spec.FastFallMaxVelY;
            Assert.Equal(expected, tried.Had(FighterEvents.FastFallStarted));
            Assert.Equal(expected, tried.State.IsFastFalling);
            Assert.Equal(
                expected ? Spec.FastFallVelocity : r.State.VelY - (Spec.Gravity * FighterSim.Dt), tried.State.VelY, 0.001f);
            if (expected)
            {
                firstHeight = firstHeight == 0f ? r.State.Y : firstHeight;
                risingTicks++;
            }
        }

        Assert.InRange(risingTicks, 14, 16);
        Assert.True(firstHeight > apex * 0.55f, $"first={firstHeight}, apex={apex}");
    }

    [Theory]
    [InlineData(8.5f, true)]
    [InlineData(8.51f, false)]
    public void FastFall_MaxVelYBoundary(float velY, bool expected)
    {
        Assert.Equal(8.5f, Spec.FastFallMaxVelY);
        var state = FighterState.CreateGrounded(FlatMap, 30f) with
        {
            Y = 2f, VelY = velY, Grounded = false, Locomotion = FighterLocomotionState.Jump,
        };
        var r = new Runner(FlatMap, state).Hold(Down);
        Assert.Equal(expected, r.Had(FighterEvents.FastFallStarted));
        Assert.Equal(expected, r.State.IsFastFalling);
    }

    [Fact]
    public void FastFall_RequiresPressEdge()
    {
        // ジャンプ直後から押したままでは頂点を過ぎても出ず、押し直すと出る。
        var r = new Runner(FlatMap).Hold(Jump).Hold(None, 5).ToApex(Down).Hold(Down, 3);
        Assert.False((r.AllEvents & FighterEvents.FastFallStarted) != 0);
        r.Hold(None).Hold(Down);
        Assert.True(r.Had(FighterEvents.FastFallStarted));
    }

    [Theory]
    [InlineData(None)]
    [InlineData(Right)] // 着地と同時にダッシュへ続く場合。
    [InlineData(Jump)] // 着地と同時に跳び直す場合。
    public void FastFallLanded_FiresOnlyWhenLandingFromFastFall(InputButtons held)
    {
        var fast = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).ToApex(Right).Hold(Right | Down);
        fast.HoldUntilLanded(held);
        Assert.True(fast.Had(FighterEvents.FastFallLanded));

        var normal = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).ToApex(Right);
        normal.HoldUntilLanded(held);
        Assert.False((normal.AllEvents & FighterEvents.FastFallLanded) != 0);
    }

    // ---- 5. すり抜け足場 ----

    [Fact]
    public void OneWayPlatform_CanBeJumpedOntoFromBelow()
    {
        var r = new Runner(PlatformMap, 15f).Hold(Jump);
        r.HoldUntilLanded(None);
        Assert.Equal(PlatformY, r.State.Y);

        // 1段目から2段目へも届く。
        r.Hold(None, 5).Hold(Jump);
        r.HoldUntilLanded(None);
        Assert.Equal(UpperPlatformY, r.State.Y);
    }

    [Fact]
    public void OneWayPlatform_CanBeReachedByDashJump()
    {
        var r = new Runner(PlatformMap, 5f).StartDash(Right).Hold(Right | Jump);
        r.HoldUntilLanded(Right);
        Assert.Equal(PlatformY, r.State.Y);
    }

    [Theory]
    [InlineData(None, Down)]
    [InlineData(None, Down | Jump)]
    [InlineData(Down, Down | Jump)]
    [InlineData(Down, Down | Up)]
    public void OneWayPlatform_DropsThrough(InputButtons before, InputButtons trigger)
    {
        // before=Down は「押しっぱなし」の再現なので、押下履歴だけを与えて立ち上がりを発生させない。
        var r = new Runner(PlatformMap, OnPlatform(PlatformY) with { PrevButtons = before }).Hold(before, 5);
        Assert.True(r.State.Grounded);

        r.Hold(trigger);
        Assert.True(r.Had(FighterEvents.DroppedThrough));
        Assert.False(r.Had(FighterEvents.Jumped));
        Assert.True(r.State.Y < PlatformY);

        r.HoldUntilLanded(None);
        Assert.Equal(0f, r.State.Y);
    }

    [Fact]
    public void OneWayPlatform_JumpRightAfterDropping_DoesNotJumpBack()
    {
        var r = new Runner(PlatformMap, OnPlatform(PlatformY)).Hold(Down).Hold(Down | Jump);
        Assert.False(r.Had(FighterEvents.Jumped));
        r.HoldUntilLanded(None);
        Assert.Equal(0f, r.State.Y);
    }

    [Fact]
    public void OneWayPlatform_DropThenFastFall_StillLandsOnNextPlatform()
    {
        // すり抜け無敵中に急降下しても、下の段まで突き抜けないこと。
        var r = new Runner(PlatformMap, OnPlatform(UpperPlatformY)).Hold(Down).Hold(None).Hold(Down);
        Assert.True(r.State.IsFastFalling);
        r.HoldUntilLanded(Down);
        Assert.Equal(PlatformY, r.State.Y);
    }

    [Fact]
    public void Ground_CannotBeDroppedThrough()
    {
        var r = new Runner(PlatformMap, 15f).Hold(Down).Hold(None).Hold(Down, 30);
        Assert.Equal(0f, r.State.Y);
        Assert.True(r.State.Grounded);
        Assert.Equal(FighterEvents.None, r.AllEvents);

        // 本床では ↓+ジャンプ は普通のジャンプになる。
        r.Hold(Down | Jump);
        Assert.True(r.Had(FighterEvents.Jumped));
    }

    [Fact]
    public void SolidPlatform_CannotBeDroppedThrough()
    {
        var map = new LineMap(0f, 60f, 0f, [new PlatformDef(10f, 20f, PlatformY, IsOneWay: false)]);
        var r = new Runner(map, FighterState.CreateGrounded(map, 15f) with { Y = PlatformY }).Hold(Down, 30);
        Assert.Equal(PlatformY, r.State.Y);
    }

    // ---- 6. 先行入力ジャンプ ----

    [Fact]
    public void JumpBuffer_JumpsOnTheLandingTick()
    {
        var baseline = new Runner(FlatMap).Hold(Jump);
        var ticksToLand = baseline.HoldUntilLanded(None);

        // 押したティックを含めて JumpBufferFrames ティック目がちょうど着地になる、最も早い有効入力。
        var buffered = new Runner(FlatMap)
            .Hold(Jump)
            .Hold(None, ticksToLand - Spec.JumpBufferFrames)
            .Hold(Jump)
            .Hold(None, Spec.JumpBufferFrames - 1);
        Assert.True(buffered.Had(FighterEvents.Landed));
        Assert.True(buffered.Had(FighterEvents.Jumped));
        Assert.Equal(Spec.JumpVelocity, buffered.State.VelY);

        var tooEarly = new Runner(FlatMap)
            .Hold(Jump)
            .Hold(None, ticksToLand - Spec.JumpBufferFrames - 1)
            .Hold(Jump)
            .Hold(None, Spec.JumpBufferFrames);
        Assert.True(tooEarly.Had(FighterEvents.Landed));
        Assert.False(tooEarly.Had(FighterEvents.Jumped));
        Assert.Equal(FighterLocomotionState.Landing, tooEarly.State.Locomotion);
    }

    [Fact]
    public void Landing_LocksWalkingBriefly_ButJumpCancelsIt()
    {
        var r = new Runner(FlatMap).Hold(Jump);
        r.HoldUntilLanded(Right);
        var walk = new Runner(FlatMap, r.State);
        Assert.Equal(Spec.LandingFrames, walk.HoldUntil(Right, x => x.State.Locomotion == FighterLocomotionState.Walk));

        var jump = new Runner(FlatMap, r.State).Hold(Right | Jump);
        Assert.Equal(FighterLocomotionState.Jump, jump.State.Locomotion);
    }

    // ---- 7. 春ステ的な連続動作 ----

    [Fact]
    public void VStep_FastFallLanding_ContinuesDashAndDashJumpWithoutLag()
    {
        var r = new Runner(FlatMap, 5f).StartDash(Right);

        for (var i = 0; i < 3; i++)
        {
            r.Hold(Right | Jump);
            Assert.Equal(FighterLocomotionState.DashJump, r.State.Locomotion);

            r.ToApex(Right).Hold(Right | Down);
            Assert.Equal(FighterLocomotionState.FastFall, r.State.Locomotion);

            // 着地したそのティックで Landing を挟まずダッシュが続く。
            r.HoldUntilLanded(Right);
            Assert.Equal(FighterLocomotionState.Dash, r.State.Locomotion);
            Assert.Equal(Spec.DashSpeed, r.State.VelS);
        }
    }

    [Fact]
    public void VStep_BufferedJumpDuringFastFall_DashJumpsOnLandingTick()
    {
        var r = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).ToApex(Right).Hold(Right | Down, 4);
        Assert.True(r.State.IsFastFalling);
        r.Hold(Right | Down | Jump);
        r.HoldUntilLanded(Right);
        Assert.True(r.Had(FighterEvents.DashJumped));
        Assert.Equal(Spec.DashJumpSpeed, r.State.VelS);
    }

    [Fact]
    public void VStep_NeutralLanding_CanRedashOrDashJumpFromLandingLag()
    {
        var landed = new Runner(FlatMap).StartDash(Right).Hold(Right | Jump).ToApex(None).Hold(Down);
        Assert.True(landed.State.IsFastFalling);
        landed.HoldUntilLanded(None);
        Assert.Equal(FighterLocomotionState.Landing, landed.State.Locomotion);

        var redash = new Runner(FlatMap, landed.State).Hold(Right);
        Assert.Equal(FighterLocomotionState.Dash, redash.State.Locomotion);

        var dashJump = new Runner(FlatMap, landed.State).Hold(Jump);
        Assert.Equal(FighterLocomotionState.DashJump, dashJump.State.Locomotion);

        // 逆方向を入れたジャンプは、勢いを捨てて入力方向への通常ジャンプになる。
        var reverse = new Runner(FlatMap, landed.State).Hold(Left | Jump);
        Assert.Equal(FighterLocomotionState.Jump, reverse.State.Locomotion);
        Assert.True(reverse.State.VelS < 0f);
    }

    [Fact]
    public void VStep_OnOneWayPlatform_JumpWithDownHeldDoesNotDropDuringLanding()
    {
        var landing = new Runner(PlatformMap, OnPlatform(PlatformY)).Hold(Jump).ToApex(None);
        landing.HoldUntilLanded(Down);
        Assert.True(landing.Had(FighterEvents.FastFallLanded));
        Assert.Equal(UpperPlatformY, landing.State.Y);

        landing.Hold(Down | Jump);
        Assert.True(landing.Had(FighterEvents.Jumped));
    }

    // ---- 8. 決定論 ----

    [Fact]
    public void Determinism_SameInputsProduceIdenticalStates()
    {
        var inputs = CreateInputs(seed: 12345, count: 6000);
        var a = FighterState.CreateGrounded(CompactMap, 8f);
        var b = a;
        var seen = FighterEvents.None;
        var airDashed = false;

        foreach (var input in inputs)
        {
            a = FighterSim.Step(a, input, Spec, CompactMap, out var events);
            seen |= events;
            airDashed |= a.Locomotion == FighterLocomotionState.AirDash;
        }

        foreach (var input in inputs)
        {
            b = FighterSim.Step(b, input, Spec, CompactMap, out _);
        }

        // record struct の等値比較は全フィールドが対象。
        Assert.Equal(a, b);
        Assert.Equal(inputs.Length, a.Tick);

        // 入力列が主要な移動動作を実際に通っていること（戦闘イベントは CombatSimTests で検証する）。
        Assert.Equal(
            Enum.GetValues<FighterEvents>().Where(e => e is < FighterEvents.AttackStarted or FighterEvents.FastFallLanded)
                .Aggregate((x, y) => x | y),
            seen);
        Assert.True(airDashed);
    }

    [Fact]
    public void Determinism_RollbackAndResimulateMatches()
    {
        var inputs = CreateInputs(seed: 777, count: 1200);
        var history = new FighterState[inputs.Length + 1];
        history[0] = FighterState.CreateGrounded(CompactMap, 8f);
        for (var i = 0; i < inputs.Length; i++)
        {
            history[i + 1] = FighterSim.Step(history[i], inputs[i], Spec, CompactMap, out _);
        }

        // 任意時点のスナップショットから8ティック再計算しても、元の履歴と一致する。
        for (var start = 0; start + 8 < history.Length; start++)
        {
            var state = history[start];
            for (var i = 0; i < 8; i++)
            {
                state = FighterSim.Step(state, inputs[start + i], Spec, CompactMap, out _);
            }

            Assert.Equal(history[start + 8], state);
        }
    }

    /// <summary>各ボタンを数ティック単位で保持する、人の操作に近い擬似乱数入力列。</summary>
    private static InputFrame[] CreateInputs(int seed, int count)
    {
        InputButtons[] choices =
        [
            None, Right, None, Right, Left, None, Left,
            Right | Jump, Left | Up, Down, Right | Down, Jump, Down | Jump,
        ];
        var random = new Random(seed);
        var frames = new InputFrame[count];
        for (var i = 0; i < count;)
        {
            var buttons = choices[random.Next(choices.Length)];
            for (var n = random.Next(1, 12); n > 0 && i < count; n--)
            {
                frames[i++] = new InputFrame(buttons);
            }
        }

        return frames;
    }
}
