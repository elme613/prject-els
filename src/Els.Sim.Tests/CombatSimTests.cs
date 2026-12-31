using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class CombatSimTests
{
    private const float PlatformY = 2.3f;

    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly MoveTable Moves = Spec.Moves;

    /// <summary>大剣と敵の技。弓と杖の技は <see cref="WeaponAndProjectileTests"/> で検証する。</summary>
    private static IEnumerable<MoveId> GreatswordAndEnemyMoves =>
        Enum.GetValues<MoveId>().Where(id => id is not MoveId.None and <= MoveId.BossQuake);
    private static readonly LineMap FlatMap = new(0f, 60f, 0f);

    private static readonly LineMap CompactMap = new(
        0f, 16f, 0f, [new PlatformDef(1f, 6f, PlatformY), new PlatformDef(9f, 15f, PlatformY)]);

    /// <summary>プレイヤー(0番)とカカシ(1番以降)を同時に進める小さな実行器。</summary>
    private sealed class Arena
    {
        private readonly LineMap _map;
        private readonly InputFrame[] _inputs;
        private readonly FighterSpec[] _specs;
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;

        public Arena(params float[] dummyS)
            : this(FlatMap, dummyS)
        {
        }

        public Arena(LineMap map, float[] dummyS, float playerS = 30f)
        {
            _map = map;
            Fighters =
            [
                FighterState.CreateGrounded(map, playerS),
                .. dummyS.Select(s => FighterState.CreateGrounded(map, s, -1)),
            ];
            _inputs = new InputFrame[Fighters.Length];
            _specs = Enumerable.Repeat(Spec, Fighters.Length).ToArray();
            Events = new FighterEvents[Fighters.Length];
        }

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState Dummy => ref Fighters[1];

        public Arena Hold(InputButtons buttons, int ticks = 1, InputButtons dummyButtons = None)
        {
            for (var i = 0; i < ticks; i++)
            {
                _inputs[0] = new InputFrame(buttons);
                if (_inputs.Length > 1)
                {
                    _inputs[1] = new InputFrame(dummyButtons);
                }

                CombatWorld.Step(Fighters, _inputs, _specs, _map, Events);
            }

            return this;
        }

        public Arena Until(Func<Arena, bool> condition, InputButtons buttons = None, int limit = 300)
        {
            for (var i = 0; i < limit; i++)
            {
                if (condition(this))
                {
                    return this;
                }

                Hold(buttons);
            }

            throw new Xunit.Sdk.XunitException($"{limit}ティック以内に条件が成立しませんでした: {Player}");
        }

        public Arena UntilMove(MoveId id, InputButtons buttons = None) => Until(a => a.Player.ActiveMove == id, buttons);

        public Arena UntilPlayerHits() => Until(a => (a.Events[0] & FighterEvents.HitLanded) != 0);

        public Arena StartDash()
        {
            Hold(Right).Hold(None).Hold(Right);
            Assert.Equal(Loco.Dash, Player.Locomotion);
            return this;
        }

        /// <summary>入力列を1ティックずつ与える（区切りのボタンを離すティックを挟む）。</summary>
        public Arena Tap(params InputButtons[] buttons)
        {
            foreach (var button in buttons)
            {
                Hold(button).Hold(None);
            }

            return this;
        }
    }

    // ---- 技表 ----

    [Fact]
    public void MoveTable_DefinesEveryMove()
    {
        foreach (var id in Enum.GetValues<MoveId>().Where(id => id != MoveId.None))
        {
            Assert.Equal(id, Moves[id].Id);
        }
    }

    [Theory]
    [InlineData(MoveId.X1, MoveId.Z1)]
    [InlineData(MoveId.X2, MoveId.Z2)]
    [InlineData(MoveId.X3, MoveId.Z4)]
    [InlineData(MoveId.XXZ, MoveId.ZZX)]
    [InlineData(MoveId.DashX, MoveId.DashZ)]
    [InlineData(MoveId.JumpX, MoveId.JumpZ)]
    [InlineData(MoveId.DashJumpX1, MoveId.DashJumpZ1)]
    [InlineData(MoveId.DashJumpX2, MoveId.DashJumpZ2)]
    public void XMoves_AreSlowerButReachFartherThanZCounterparts(MoveId x, MoveId z)
    {
        var (heavy, light) = (Moves[x], Moves[z]);
        Assert.True(heavy.Hitbox.StartTick > light.Hitbox.StartTick);
        Assert.True(heavy.TotalTicks > light.TotalTicks);
        Assert.True(heavy.Hitbox.Width > light.Hitbox.Width);
        Assert.True(heavy.Hitbox.Height > light.Hitbox.Height);
        Assert.True(Reach(heavy) > Reach(light), $"{x}: {Reach(heavy)} / {z}: {Reach(light)}");

        static float Reach(MoveDef move) => move.Hitbox.OffsetS + (move.Hitbox.Width * 0.5f);
    }

    [Fact]
    public void X1_HitsAtDistanceWhereZ1Whiffs()
    {
        foreach (var (button, hits) in ((InputButtons, bool)[])[(AttackZ, false), (AttackX, true)])
        {
            var a = new Arena(32.7f).Hold(button).Until(x => x.Player.Locomotion != Loco.Attack);
            Assert.Equal(hits ? 1 : 0, a.Player.ComboCount);
        }
    }

    // ---- 1. Z連携 ----

    [Theory]
    [InlineData(0.3f)]
    [InlineData(1.2f)]
    [InlineData(1.9f)]
    public void ZChain_FourStagesConnectThroughBuffer(float distance)
    {
        var a = new Arena(30f + distance).Tap(AttackZ);
        Assert.Equal(MoveId.Z1, a.Player.ActiveMove);

        foreach (var next in (MoveId[])[MoveId.Z2, MoveId.Z3, MoveId.Z4])
        {
            // 派生可能になるより前に押しても、可能になったティックで次段が出る。
            var current = Moves[a.Player.ActiveMove];
            a.UntilPlayerHits();
            Assert.True(a.Player.MoveTick < current.ComboCancelStartTick);
            a.Hold(AttackZ);
            a.Until(x => x.Player.MoveTick == current.ComboCancelStartTick - 1);
            Assert.Equal(current.Id, a.Player.ActiveMove);
            a.Hold(None);
            Assert.Equal(next, a.Player.ActiveMove);
            Assert.Equal(1, a.Player.MoveTick);

            // カカシは次段が当たるまで復帰できない（連続ヒットになる）。
            Assert.Equal(Loco.Hitstun, a.Dummy.Locomotion);
        }

        a.UntilPlayerHits();
        Assert.Equal(4, a.Player.ComboCount);
        Assert.Equal(4f + 4f + 5f + 8f, a.Player.Mp);
        Assert.True(a.Dummy.WillKnockdown);
        Assert.Equal(Loco.Launch, a.Dummy.Locomotion);

        a.Until(x => x.Player.Locomotion != Loco.Attack);
        Assert.Equal(MoveId.None, a.Player.ActiveMove);
    }

    [Fact]
    public void Attack_EndsAfterTotalTicks_AndBufferExpires()
    {
        var a = new Arena().Hold(AttackZ);
        a.Hold(AttackZ, Moves[MoveId.Z1].TotalTicks - 1);
        Assert.Equal(Moves[MoveId.Z1].TotalTicks, a.Player.MoveTick);

        // 押しっぱなしでは次段も再発動も起きない。
        a.Hold(AttackZ);
        Assert.Equal(Loco.Idle, a.Player.Locomotion);
        Assert.Equal(1, a.Player.AttackInstanceId);
    }

    [Fact]
    public void GroundAttack_TurnsTowardHeldDirection()
    {
        var a = new Arena(28.8f).Hold(Left | AttackZ);
        Assert.Equal(-1, a.Player.Facing);
        a.UntilPlayerHits();
        Assert.Equal(1, a.Dummy.Facing);
        Assert.True(a.Dummy.VelS < 0f);
    }

    [Fact]
    public void XChain_ThirdStageBlowsAway()
    {
        foreach (var distance in (float[])[0.3f, 1.2f, 1.9f])
        {
            var a = HitX2(distance);
            Assert.False(a.Dummy.WillKnockdown);
            Assert.Equal(Loco.Hitstun, a.Dummy.Locomotion);

            a.Hold(AttackX).UntilMove(MoveId.X3);
            Assert.Equal(Loco.Hitstun, a.Dummy.Locomotion);
            a.UntilPlayerHits();
            Assert.Equal(3, a.Player.ComboCount);
            Assert.True(a.Dummy.WillKnockdown);
            Assert.Equal(Moves[MoveId.X3].Hitbox.KnockbackS, a.Dummy.VelS);
            a.Until(x => x.Dummy.Locomotion == Loco.Down);
        }
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(1.2f)]
    [InlineData(1.9f)]
    public void XXZ_LaunchesHigh_AndJumpCancelFollowsUp(float distance)
    {
        var a = HitX2(distance).Hold(AttackZ).UntilMove(MoveId.XXZ).UntilPlayerHits();
        Assert.Equal(Loco.Launch, a.Dummy.Locomotion);
        Assert.False(a.Dummy.WillKnockdown);
        Assert.Equal(Moves[MoveId.XXZ].Hitbox.LaunchY, a.Dummy.VelY);
        Assert.True(a.Dummy.VelY > Moves[MoveId.ZZX].Hitbox.LaunchY);

        a.Hold(Jump).Until(x => x.Player.Locomotion == Loco.Jump);
        a.Hold(Right, 4).Hold(Right | AttackZ);
        Assert.Equal(MoveId.JumpZ, a.Player.ActiveMove);
        a.UntilPlayerHits();
        Assert.Equal(4, a.Player.ComboCount);
        Assert.True(a.Dummy.Y > 1.5f);
    }

    private static Arena HitX2(float distance)
    {
        var a = new Arena(30f + distance).Tap(AttackX);
        Assert.Equal(MoveId.X1, a.Player.ActiveMove);
        a.UntilPlayerHits().Hold(AttackX).UntilMove(MoveId.X2).UntilPlayerHits();
        Assert.Equal(2, a.Player.ComboCount);
        return a;
    }

    // ---- 方向転換キャンセル ----

    [Theory]
    [InlineData(MoveId.Z2, false)]
    [InlineData(MoveId.Z2, true)]
    [InlineData(MoveId.Z3, false)]
    [InlineData(MoveId.Z3, true)]
    public void TurnCancel_Z2AndZ3_WalksBackOnFirstTick_OnHitOrWhiff(MoveId id, bool hit)
    {
        var a = StartZStage(id, hit);
        var start = Moves[id].TurnCancelStartTick;
        Assert.True(start > Moves[id].Hitbox.EndTick);

        // 受付前から逆を入れていても、受付開始ティックまでは技が続く。
        a.Until(x => x.Player.MoveTick == start - 1, Left);
        Assert.Equal((id, 1), (a.Player.ActiveMove, a.Player.Facing));
        Assert.Equal(hit, a.Player.MoveHitConnected);

        a.Hold(Left);
        Assert.Equal((MoveId.None, -1), (a.Player.ActiveMove, a.Player.Facing));
        Assert.Equal(Loco.Walk, a.Player.Locomotion);
        Assert.Equal(-Spec.WalkSpeed, a.Player.VelS);
    }

    [Theory]
    [InlineData(MoveId.Z1)]
    [InlineData(MoveId.Z4)]
    public void TurnCancel_NotAvailableOnZ1AndZ4(MoveId id)
    {
        var a = StartZStage(id, hit: false);
        a.Until(x => x.Player.MoveTick == Moves[id].TotalTicks, Left);
        Assert.Equal((id, 1), (a.Player.ActiveMove, a.Player.Facing));
    }

    [Fact]
    public void TurnCancel_ForwardOrNeutral_DoesNotCancel()
    {
        foreach (var held in (InputButtons[])[None, Right])
        {
            var a = StartZStage(MoveId.Z2, hit: false);
            a.Until(x => x.Player.MoveTick == Moves[MoveId.Z2].TotalTicks, held);
            Assert.Equal(MoveId.Z2, a.Player.ActiveMove);
        }
    }

    [Fact]
    public void TurnCancel_LeadsIntoDashJumpAndReversedZ1()
    {
        var beforeCancel = Moves[MoveId.Z2].TurnCancelStartTick - 1;

        var dash = StartZStage(MoveId.Z2, hit: false).Until(x => x.Player.MoveTick == beforeCancel - 2);
        dash.Hold(Left).Hold(None).Hold(Left);
        Assert.Equal((Loco.Dash, -1), (dash.Player.Locomotion, dash.Player.Facing));
        Assert.Equal(-Spec.DashSpeed, dash.Player.VelS);
        Assert.Equal(0, dash.Player.DashBufferTimer);

        var jump = StartZStage(MoveId.Z2, hit: false).Until(x => x.Player.MoveTick == beforeCancel).Hold(Left | Jump);
        Assert.Equal((Loco.Jump, -1), (jump.Player.Locomotion, jump.Player.Facing));

        // 先行入力の Z は Z3 ではなく、振り向いた Z1 になる。背後の相手へそのまま当たる。
        var turn = new Arena(28.8f).Hold(AttackZ).Hold(None).Hold(AttackZ).UntilMove(MoveId.Z2);
        turn.Until(x => x.Player.MoveTick == beforeCancel - 1).Hold(Left | AttackZ).Hold(Left);
        Assert.Equal((MoveId.Z1, 1, -1), (turn.Player.ActiveMove, turn.Player.MoveTick, turn.Player.Facing));
        turn.UntilPlayerHits();
    }

    /// <summary>地上Z連携を指定の段まで進める。hit なら途中の段も指定の段もすべて当てる。</summary>
    private static Arena StartZStage(MoveId id, bool hit)
    {
        var a = hit ? new Arena(31.2f) : new Arena();
        a.Hold(AttackZ);
        for (var next = MoveId.Z2; next <= id; next++)
        {
            // 余分な先行入力を残さないよう、1段につき1回だけ押す。
            var press = Moves[a.Player.ActiveMove].ComboCancelStartTick - 2;
            (hit ? a.UntilPlayerHits() : a.Until(x => x.Player.MoveTick == press)).Hold(AttackZ).UntilMove(next);
        }

        return hit ? a.UntilPlayerHits() : a;
    }

    // ---- 2. ZZX ----

    [Fact]
    public void ZZX_LaunchesDummy()
    {
        var a = LaunchWithZZX();
        Assert.Equal(Loco.Launch, a.Dummy.Locomotion);
        Assert.False(a.Dummy.WillKnockdown);

        a.Until(x => x.Dummy.HitstopTimer == 0).Hold(None);
        Assert.False(a.Dummy.Grounded);
        Assert.True(a.Dummy.Y > 0f);
    }

    [Fact]
    public void ZZX_JumpCancel_ThenAirAttackHitsLaunchedDummy()
    {
        var a = LaunchWithZZX().Hold(Jump);
        a.Until(x => x.Player.Locomotion == Loco.Jump);
        Assert.False(a.Player.Grounded);

        a.Hold(Right, 4).Hold(Right | AttackZ);
        Assert.Equal(MoveId.JumpZ, a.Player.ActiveMove);
        a.UntilPlayerHits();
        Assert.Equal(4, a.Player.ComboCount);
        Assert.Equal(Moves[MoveId.JumpZ].Hitbox.LaunchY, a.Dummy.VelY);
    }

    [Fact]
    public void ZZX_JumpCancel_RequiresHit()
    {
        var a = new Arena().Tap(AttackZ, AttackZ).UntilMove(MoveId.Z2).Hold(None, 3).Hold(AttackX).UntilMove(MoveId.ZZX);
        a.Until(x => x.Player.MoveTick == Moves[MoveId.ZZX].JumpCancelStartTick).Hold(Jump);
        Assert.Equal(MoveId.ZZX, a.Player.ActiveMove);
        Assert.True(a.Player.Grounded);
    }

    [Fact]
    public void ZZX_HeldJump_DoesNotCancel_ButJumpsAfterMoveEnds()
    {
        // 当たる前から押しっぱなしで、先行入力の期限も切れている状況。
        var a = LaunchWithZZX();
        a.Player = a.Player with { PrevButtons = Jump };
        a.Until(x => x.Player.MoveTick == Moves[MoveId.ZZX].TotalTicks, Jump);
        Assert.Equal(MoveId.ZZX, a.Player.ActiveMove);
        Assert.True(a.Player.Grounded);

        a.Hold(Jump);
        Assert.Equal(Loco.Jump, a.Player.Locomotion);
    }

    [Fact]
    public void HeldJump_DoesNotJumpWhileReacting()
    {
        var a = new Arena(31.2f);
        a.Dummy.Kd = 95f;
        a.Dummy = a.Dummy with { PrevButtons = Jump };
        a.Hold(AttackZ).UntilPlayerHits();
        var seen = new HashSet<Loco>();
        while (a.Dummy.IsReacting)
        {
            seen.Add(a.Dummy.Locomotion);
            a.Hold(None, dummyButtons: Jump);
            Assert.Equal(FighterEvents.None, a.Events[1] & FighterEvents.Jumped);
        }

        Assert.Superset(new HashSet<Loco> { Loco.Launch, Loco.Down, Loco.Wakeup }, seen);

        // 起き上がって動けるようになれば、押しっぱなしのジャンプが出る。
        a.Hold(None, dummyButtons: Jump);
        Assert.Equal(Loco.Jump, a.Dummy.Locomotion);
    }

    private static Arena LaunchWithZZX()
    {
        var a = new Arena(31.2f).Tap(AttackZ, AttackZ).UntilMove(MoveId.Z2).UntilPlayerHits().Hold(AttackX);
        a.UntilMove(MoveId.ZZX).UntilPlayerHits();
        Assert.Equal(3, a.Player.ComboCount);
        return a;
    }

    // ---- 3. ダッシュ攻撃・空中攻撃 ----

    [Theory]
    [InlineData(AttackZ, MoveId.DashZ)]
    [InlineData(AttackX, MoveId.DashX)]
    public void DashAttack_StartsFromDash_AndStepsForward(InputButtons button, MoveId expected)
    {
        var a = new Arena().StartDash().Hold(Right | button);
        Assert.Equal(expected, a.Player.ActiveMove);
        a.Until(x => x.Player.MoveTick == Moves[expected].StepStartTick, Right);
        Assert.Equal(Moves[expected].StepSpeed, a.Player.VelS);
    }

    [Fact]
    public void DashTapAndAttackOnSameTick_BecomesDashAttack()
    {
        var a = new Arena().Hold(Right).Hold(None).Hold(Right | AttackZ).Hold(Right);
        Assert.Equal(MoveId.DashZ, a.Player.ActiveMove);
    }

    [Fact]
    public void DashZ_ChainsIntoZ2()
    {
        var a = new Arena(32f).StartDash().Hold(Right | AttackZ).UntilPlayerHits().Hold(AttackZ);
        a.UntilMove(MoveId.DashZ2).UntilPlayerHits();
        Assert.Equal(2, a.Player.ComboCount);
    }

    [Theory]
    [InlineData(AttackZ, MoveId.JumpZ)]
    [InlineData(AttackX, MoveId.JumpX)]
    public void AirAttack_FromJumpFallAndFastFall(InputButtons button, MoveId expected)
    {
        var jump = new Arena().Hold(Jump).Hold(None, 5).Hold(button);
        Assert.Equal(expected, jump.Player.ActiveMove);

        var fall = new Arena().Hold(Jump).Until(x => x.Player.Locomotion == Loco.Fall).Hold(button);
        Assert.Equal(expected, fall.Player.ActiveMove);

        var fastFall = new Arena().Hold(Jump).Until(x => x.Player.VelY <= 0f).Hold(Down);
        Assert.True(fastFall.Player.IsFastFalling);
        fastFall.Hold(button);
        Assert.Equal(expected, fastFall.Player.ActiveMove);
    }

    [Theory]
    [InlineData(AttackZ, MoveId.DashJumpZ1)]
    [InlineData(AttackX, MoveId.DashJumpX1)]
    public void AirAttack_FromDashJumpAndAirDash(InputButtons button, MoveId expected)
    {
        var dashJump = new Arena().StartDash().Hold(Right | Jump).Hold(Right, 5);
        Assert.Equal(Loco.DashJump, dashJump.Player.Locomotion);
        Assert.Equal(expected, dashJump.Hold(Right | button).Player.ActiveMove);

        // ダッシュジャンプの下り（勢いが残った Fall）でも同じ技が出る。
        var descending = new Arena().StartDash().Hold(Right | Jump).Until(x => x.Player.Locomotion == Loco.Fall, Right);
        Assert.Equal(expected, descending.Hold(Right | button).Player.ActiveMove);

        var airDash = new Arena().Hold(Jump).Hold(None, 5).Hold(Right).Hold(None).Hold(Right);
        Assert.Equal(Loco.AirDash, airDash.Player.Locomotion);
        Assert.Equal(expected, airDash.Hold(Right | button).Player.ActiveMove);
    }

    [Fact]
    public void JumpX_SpikesAirborneDummy_WhichBouncesOnLanding()
    {
        var a = new Arena(31f);
        a.Player = a.Player with { Y = 2f, Grounded = false, Locomotion = Loco.Fall };
        a.Dummy = a.Dummy with { Y = 2f, Grounded = false, Locomotion = Loco.Launch, HitstunTimer = 60, VelY = 3f };
        a.Hold(AttackX).UntilPlayerHits();
        Assert.Equal(Moves[MoveId.JumpX].Hitbox.LaunchY, a.Dummy.VelY);

        a.Until(x => (x.Events[1] & FighterEvents.Landed) != 0);
        Assert.Equal(Loco.Launch, a.Dummy.Locomotion);
        Assert.Equal(Spec.GroundBounceVelocity, a.Dummy.VelY);

        // 跳ね返りは1回だけ。
        a.Hold(None).Until(x => (x.Events[1] & FighterEvents.Landed) != 0);
        Assert.True(a.Dummy.Grounded);
        Assert.NotEqual(Loco.Launch, a.Dummy.Locomotion);
    }

    // ---- ダッシュ空中 ZZZ / XX ----

    [Fact]
    public void DashJumpZChain_OverridesInertia_AndFloatsOnEveryStage()
    {
        var a = new Arena().StartDash().Hold(Right | Jump).Until(x => x.Player is { Locomotion: Loco.Fall, VelY: < -8f }, Right);
        Assert.Equal(Spec.DashJumpSpeed, a.Player.VelS);

        foreach (var id in (MoveId[])[MoveId.DashJumpZ1, MoveId.DashJumpZ2, MoveId.DashJumpZ3])
        {
            var move = Moves[id];
            var y = a.Player.Y;
            a.Hold(Right | AttackZ).UntilMove(id, Right);
            Assert.Equal(1, a.Player.MoveTick);
            Assert.Equal(move.AirOverrideVelS, a.Player.VelS);
            Assert.Equal(move.AirOverrideVelY!.Value - (Spec.Gravity * FighterSim.Dt), a.Player.VelY, 0.001f);
            Assert.False(a.Player.DashMomentum);

            // 次段の受付まで、元の高さより上に浮いている。
            a.Hold(Right, 6);
            Assert.True(a.Player.Y > y + 0.2f, $"{id}: {y} -> {a.Player.Y}");
            Assert.Equal(move.AirOverrideVelS, a.Player.VelS);
        }

        // 最終段の後は Z を連打しても浮き直せず、振り切ったまま着地する。
        a.Hold(Right | AttackZ).Hold(Right);
        a.Until(x => x.Player.MoveTick == Moves[MoveId.DashJumpZ3].TotalTicks, Right);
        while (!a.Player.Grounded)
        {
            Assert.Equal(MoveId.DashJumpZ3, a.Player.ActiveMove);
            a.Hold(a.Player.Tick % 2 == 0 ? Right | AttackZ : Right);
        }
    }

    [Theory]
    [InlineData(0.9f)]
    [InlineData(1.3f)]
    [InlineData(1.7f)]
    public void DashJumpZChain_AllStagesHit_AndThirdBlowsAway(float distance)
    {
        var a = AirDashing(distance);
        foreach (var id in (MoveId[])[MoveId.DashJumpZ1, MoveId.DashJumpZ2, MoveId.DashJumpZ3])
        {
            Assert.False(a.Dummy.WillKnockdown);
            a.Hold(Right | AttackZ).UntilMove(id, Right).Until(x => (x.Events[0] & FighterEvents.HitLanded) != 0, Right, limit: 20);
        }

        Assert.Equal(3, a.Player.ComboCount);
        Assert.True(a.Dummy.WillKnockdown);
        Assert.Equal(Moves[MoveId.DashJumpZ3].Hitbox.KnockbackS, a.Dummy.VelS);
        a.Until(x => x.Dummy.Locomotion == Loco.Down);
    }

    [Theory]
    [InlineData(0.9f)]
    [InlineData(1.3f)]
    [InlineData(1.7f)]
    public void DashJumpXChain_SecondStageDives_AndBlowsAway(float distance)
    {
        var a = AirDashing(distance).Hold(Right | AttackX);
        Assert.Equal(MoveId.DashJumpX1, a.Player.ActiveMove);
        Assert.True(a.Player.VelY > 0f);
        a.Until(x => (x.Events[0] & FighterEvents.HitLanded) != 0, Right, limit: 20);
        Assert.False(a.Dummy.WillKnockdown);

        a.Hold(Right | AttackX).UntilMove(MoveId.DashJumpX2, Right);
        a.Until(x => (x.Events[0] & FighterEvents.HitLanded) != 0, Right, limit: 30);
        Assert.Equal(Moves[MoveId.DashJumpX2].DiveVelY, a.Player.VelY);
        Assert.Equal(2, a.Player.ComboCount);
        Assert.Equal(Moves[MoveId.DashJumpX2].Hitbox.HitstopTicks, a.Dummy.HitstopTimer);
        Assert.True(a.Dummy.WillKnockdown);
        Assert.Equal(Moves[MoveId.DashJumpX2].Hitbox.KnockbackS, a.Dummy.VelS);
        a.Until(x => x.Player.Grounded).Until(x => x.Dummy.Locomotion == Loco.Down);
    }

    [Fact]
    public void DashJumpX2_DivesForwardDown_UntilLanding_WithShockwave()
    {
        var a = new Arena().StartDash().Hold(Right | Jump).Hold(Right, 15).Hold(Right | AttackX).Hold(None, 3).Hold(AttackX);
        a.UntilMove(MoveId.DashJumpX2);
        var move = Moves[MoveId.DashJumpX2];
        Assert.True(a.Player.VelY > 0f);

        // 逆方向を入れていても、前へ勢いを付けて斜めに落ちる。
        a.Until(x => x.Player.MoveTick == move.DiveStartTick - 1, Left);
        var s = a.Player.S;
        a.Hold(Left);
        while (!a.Player.Grounded)
        {
            Assert.Equal((move.DiveVelS, move.DiveVelY, 1), (a.Player.VelS, a.Player.VelY, a.Player.Facing));
            Assert.True(CombatBox.TryGetHitbox(a.Player, Spec, out _));
            a.Hold(Left);
        }

        Assert.True(a.Player.S > s);
        Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
        Assert.Equal((MoveId.DashJumpLandingShockwave, Loco.Attack), (a.Player.ActiveMove, a.Player.Locomotion));
    }

    [Theory]
    [InlineData(0.9f)]
    [InlineData(1.3f)]
    [InlineData(1.7f)]
    public void DashJumpXThenZ_RollingAttack_HitsOnce(float distance)
    {
        var a = AirDashing(distance).Hold(Right | AttackX);
        a.Until(x => (x.Events[0] & FighterEvents.HitLanded) != 0, Right, limit: 20);
        a.Hold(Right | AttackZ).UntilMove(MoveId.DashJumpXZ, Right);
        a.Until(x => (x.Events[0] & FighterEvents.HitLanded) != 0, Right, limit: 30);
        var hitbox = Moves[MoveId.DashJumpXZ].Hitbox;
        Assert.Equal((hitbox.HitstopTicks, hitbox.KnockbackS, hitbox.LaunchY), (a.Dummy.HitstopTimer, a.Dummy.VelS, a.Dummy.VelY));
        a.Until(x => x.Player.Grounded);
        Assert.Equal(2, a.Player.ComboCount);
    }

    [Fact]
    public void DashJumpXZ_DivesForwardWithSuperArmor_UntilLanding()
    {
        var a = new Arena().StartDash().Hold(Right | Jump).Hold(Right, 15).Hold(Right | AttackX).Hold(Right, 3).Hold(Right | AttackZ);
        a.UntilMove(MoveId.DashJumpXZ, Right);
        var move = Moves[MoveId.DashJumpXZ];
        Assert.Equal((1, move.AirOverrideVelS, false), (a.Player.MoveTick, a.Player.VelS, a.Player.DashMomentum));
        Assert.Equal(move.AirOverrideVelY!.Value - (Spec.Gravity * FighterSim.Dt), a.Player.VelY, 0.001f);

        // 真下へ落ちる X2 と違い、前へ進みながら、↓の急降下に劣らない速さで落ちる。
        Assert.True(move.DiveVelS > move.AirOverrideVelS);
        Assert.True(move.DiveVelY < -15f);

        var (s, y, ticks) = (a.Player.S, a.Player.Y, 1);
        for (; !a.Player.Grounded; ticks++)
        {
            var diving = ticks >= move.DiveStartTick;
            Assert.Equal((MoveId.DashJumpXZ, diving ? move.DiveVelS : move.AirOverrideVelS), (a.Player.ActiveMove, a.Player.VelS));
            Assert.Equal(diving, a.Player.VelY == move.DiveVelY);
            Assert.True(a.Player.IsSuperArmor);
            Assert.Equal(ticks >= move.Hitbox.StartTick, CombatBox.TryGetHitbox(a.Player, Spec, out _));
            Assert.True(a.Player.Y < y + 0.1f, "ほとんど浮かずに落ちる。");

            // 逆方向を入れても、前へ進む軌道は変わらない。
            a.Hold(diving ? Left : Right);
        }

        Assert.True(ticks > move.Hitbox.StartTick);
        Assert.True(a.Player.S > s + 1f, $"{s} -> {a.Player.S}");
        Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
        Assert.Equal(
            (MoveId.DashJumpLandingShockwave, Loco.Attack, false),
            (a.Player.ActiveMove, a.Player.Locomotion, a.Player.IsSuperArmor));
    }

    [Fact]
    public void DashJumpXZ_KeepsSuperArmor_WhileHoldingFinalPose()
    {
        var a = Attacking(MoveId.DashJumpXZ).Until(x => x.Player.MoveTick == Moves[MoveId.DashJumpXZ].TotalTicks);
        for (var tick = 0; !a.Player.Grounded; tick++)
        {
            Assert.True(a.Player.IsSuperArmor, $"最終ポーズの{tick}F目");
            a.Hold(None);
        }

        Assert.False(a.Player.IsSuperArmor);
    }

    /// <summary>空中ダッシュ中のプレイヤーと、その前方で浮いているカカシ。</summary>
    private static Arena AirDashing(float distance)
    {
        var a = new Arena(30f + distance);
        a.Player = a.Player with
        {
            Y = 2.5f, VelY = -6f, VelS = Spec.AirDashSpeed, Grounded = false, Locomotion = Loco.AirDash, DashMomentum = true,
        };
        a.Dummy = a.Dummy with { Y = 2.5f, Grounded = false, Locomotion = Loco.Launch, HitstunTimer = 60, VelY = 2f };
        return a;
    }

    // ---- 4. 着地キャンセル ----

    [Theory]
    [InlineData(MoveId.JumpZ)]
    [InlineData(MoveId.JumpX)]
    [InlineData(MoveId.DashJumpZ1)]
    [InlineData(MoveId.DashJumpZ2)]
    [InlineData(MoveId.DashJumpZ3)]
    [InlineData(MoveId.DashJumpX1)]
    [InlineData(MoveId.DashJumpX2)]
    [InlineData(MoveId.DashJumpXZ)]
    public void AirMoves_LandingCancelsIntoZ1(MoveId id)
    {
        foreach (var held in (InputButtons[])[None, Right])
        {
            // 着地の少し前に押した Z が、着地直後の Z1 になる。
            var a = AboutToLand(id).Hold(held | AttackZ).Until(x => x.Player.Grounded, held, limit: 10);
            Assert.True((a.Events[0] & FighterEvents.Landed) != 0);
            Assert.Equal((MoveId.None, Loco.Landing), (a.Player.ActiveMove, a.Player.Locomotion));

            a.Hold(held);
            Assert.Equal((MoveId.Z1, 1), (a.Player.ActiveMove, a.Player.MoveTick));
        }
    }

    [Fact]
    public void AirMove_LandingWithJumpHeld_BufferedZWinsOverAutoJump()
    {
        Arena Landing(InputButtons beforeLanding) =>
            AboutToLand(MoveId.JumpZ).Hold(Jump | beforeLanding).Until(x => (x.Events[0] & FighterEvents.Landed) != 0, Jump);

        Assert.Equal(MoveId.Z1, Landing(AttackZ).Hold(Jump).Player.ActiveMove);

        // 攻撃の先行入力がなければ、着地したティックで跳び直す。
        Assert.Equal(Loco.Jump, Landing(None).Player.Locomotion);
    }

    [Fact]
    public void JumpZ_HitThenLand_ComboContinuesWithZ1()
    {
        var a = new Arena(31.2f);
        a.Player = a.Player with { Y = 1.1f, VelY = -6f, Grounded = false, Locomotion = Loco.Fall };
        a.Hold(AttackZ).UntilPlayerHits().Until(x => x.Player.Grounded).Hold(AttackZ);
        Assert.Equal(MoveId.Z1, a.Player.ActiveMove);
        a.UntilPlayerHits();
        Assert.Equal(2, a.Player.ComboCount);
    }

    /// <summary>空中技の途中で、あと数ティックで着地する状態。</summary>
    private static Arena AboutToLand(MoveId id)
    {
        var a = new Arena();
        a.Player = a.Player with
        {
            Y = 0.5f, VelY = -8f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = id, MoveTick = 1, AttackInstanceId = 1,
            PrevButtons = Jump,
        };
        return a;
    }

    // ---- 空中攻撃の持続と急降下 ----

    public static TheoryData<MoveId> AirMoves() =>
        [.. GreatswordAndEnemyMoves.Where(id => Moves[id].IsAirMove)];

    /// <summary>自前で突っ込む急降下攻撃以外の空中技。↓で急降下できる。</summary>
    public static TheoryData<MoveId> FastFallableAirMoves() =>
        [.. GreatswordAndEnemyMoves.Where(id => Moves[id] is { IsAirMove: true, DiveStartTick: 0 })];

    [Fact]
    public void AirMoves_AreTheEightAerials() => Assert.Equal(
        [
            MoveId.JumpZ, MoveId.JumpX, MoveId.DashJumpZ1, MoveId.DashJumpZ2, MoveId.DashJumpZ3,
            MoveId.DashJumpX1, MoveId.DashJumpX2, MoveId.DashJumpXZ,
        ],
        GreatswordAndEnemyMoves.Where(id => Moves[id].IsAirMove));

    [Theory]
    [MemberData(nameof(AirMoves))]
    public void AirMove_HoldsFinalPoseAndHitbox_UntilLanding(MoveId id)
    {
        var move = Moves[id];
        var a = Attacking(id);
        var heldTicks = 0;
        for (var tick = 1; !a.Player.Grounded; tick++)
        {
            Assert.Equal((Loco.Attack, id, Math.Min(tick, move.TotalTicks)), (a.Player.Locomotion, a.Player.ActiveMove, a.Player.MoveTick));
            Assert.Equal(tick >= move.Hitbox.StartTick, CombatBox.TryGetHitbox(a.Player, Spec, out _));
            heldTicks += tick > move.TotalTicks ? 1 : 0;
            a.Hold(None);
        }

        Assert.True(heldTicks > 10, $"最終ポーズの維持: {heldTicks}F");
        Assert.True((a.Events[0] & FighterEvents.Landed) != 0);
        Assert.Equal((MoveId.None, Loco.Landing), (a.Player.ActiveMove, a.Player.Locomotion));
        Assert.False(CombatBox.TryGetHitbox(a.Player, Spec, out _));
    }

    [Theory]
    [InlineData(MoveId.JumpZ, AttackZ | AttackX)]
    [InlineData(MoveId.JumpX, AttackZ | AttackX)]
    [InlineData(MoveId.DashJumpZ1, AttackX)] // Z は次段への派生。
    [InlineData(MoveId.DashJumpZ3, AttackZ | AttackX)]
    [InlineData(MoveId.DashJumpX2, AttackZ | AttackX)]
    [InlineData(MoveId.DashJumpXZ, AttackZ | AttackX)]
    public void AirMove_WhileHoldingFinalPose_AcceptsNoOtherAirAction(MoveId id, InputButtons attacks)
    {
        // ダブルタップ・ジャンプ・逆方向・派生のない攻撃を順に入れ続ける。
        InputButtons[] inputs = [Right, None, Right, Jump, None, Left, None, Left, AttackZ & attacks, None, AttackX & attacks, None];
        var a = Attacking(id).Until(x => x.Player.MoveTick == Moves[id].TotalTicks);
        var instance = a.Player.AttackInstanceId;
        for (var i = 0; !a.Player.Grounded; i++)
        {
            Assert.Equal((Loco.Attack, id, instance, 1), (a.Player.Locomotion, a.Player.ActiveMove, a.Player.AttackInstanceId, a.Player.Facing));
            a.Hold(inputs[i % inputs.Length]);

            // 着地したティックだけは、先行入力のジャンプが出てよい。
            Assert.Equal(FighterEvents.None, a.Events[0] & (FighterEvents.AttackStarted | FighterEvents.DashStarted));
            if ((a.Events[0] & FighterEvents.Landed) != 0)
            {
                return;
            }
        }
    }

    [Theory]
    [MemberData(nameof(AirMoves))]
    public void AirMove_HitsJustBeforeLanding_WhileHoldingFinalPose_OnlyOnce(MoveId id)
    {
        // 先に空振りで着地させて、着地の直前のティックを調べる。
        var whiff = Attacking(id);
        var beforeLanding = whiff.Player;
        while (!whiff.Player.Grounded)
        {
            beforeLanding = whiff.Player;
            whiff.Hold(None);
        }

        Assert.Equal(Moves[id].TotalTicks, beforeLanding.MoveTick);

        // その1つ前に戻し、着地の直前で初めて届く位置にカカシを置く。
        Assert.True(CombatBox.TryGetHitbox(beforeLanding, Spec, out var hitbox));
        var a = new Arena(hitbox.CenterS + 0.4f);
        a.Player = beforeLanding with
        {
            S = beforeLanding.S - (beforeLanding.VelS * FighterSim.Dt),
            Y = beforeLanding.Y - (beforeLanding.VelY * FighterSim.Dt),
        };
        a.Hold(None);
        Assert.False(a.Player.Grounded);
        Assert.True((a.Events[0] & FighterEvents.HitLanded) != 0);
        Assert.True((a.Events[1] & FighterEvents.HitReceived) != 0);
        Assert.Equal(Moves[id].TotalTicks, a.Player.MoveTick);

        a.Until(x => x.Player.Grounded);
        Assert.Equal(1, a.Player.ComboCount);
        Assert.Equal(MoveId.None, a.Player.ActiveMove);
    }

    [Fact]
    public void AirMove_HeldHitbox_HitsSecondDummyLater_ButNotTheFirstAgain()
    {
        var a = new Arena(31f, 40f);
        a.Player = a.Player with { Y = 6f, VelY = 0f, VelS = 0f, Grounded = false, Locomotion = Loco.Fall };
        a.Fighters[1] = a.Fighters[1] with { Y = 6f, Grounded = false, Locomotion = Loco.Launch, HitstunTimer = 60 };
        a.Hold(AttackZ).UntilPlayerHits().Until(x => x.Player.MoveTick == Moves[MoveId.JumpZ].TotalTicks);
        Assert.Equal(1, a.Player.ComboCount);

        // 1体目は判定の中に置き直しても当たらず、後から触れた2体目には当たる。
        a.Fighters[1] = a.Fighters[1] with { S = a.Player.S + 0.8f, Y = a.Player.Y };
        a.Hold(None);
        Assert.Equal(1, a.Player.ComboCount);
        a.Fighters[2] = a.Fighters[2] with { S = a.Player.S + 0.8f, Y = a.Player.Y, Grounded = false, Locomotion = Loco.Launch };
        a.Hold(None);
        Assert.Equal(2, a.Player.ComboCount);
        Assert.True((a.Events[2] & FighterEvents.HitReceived) != 0);
    }

    [Fact]
    public void AirChains_ContinueFromHeldFinalPose()
    {
        foreach (var (button, ids) in ((InputButtons, MoveId[])[])
            [
                (AttackZ, [MoveId.DashJumpZ1, MoveId.DashJumpZ2, MoveId.DashJumpZ3]),
                (AttackX, [MoveId.DashJumpX1, MoveId.DashJumpX2]),
                (AttackZ, [MoveId.DashJumpX1, MoveId.DashJumpXZ]),
            ])
        {
            var a = Attacking(ids[0]);
            foreach (var next in ids[1..])
            {
                // 最終ポーズで数ティック止まってからでも、押した瞬間に次段が出る。
                var current = a.Player.ActiveMove;
                a.Until(x => x.Player.MoveTick == Moves[current].TotalTicks).Hold(None, 5);
                Assert.Equal((current, Moves[current].TotalTicks), (a.Player.ActiveMove, a.Player.MoveTick));
                var instance = a.Player.AttackInstanceId;
                a.Hold(button);
                Assert.Equal((next, 1, instance + 1), (a.Player.ActiveMove, a.Player.MoveTick, a.Player.AttackInstanceId));
                Assert.True(a.Player.VelY > 0f);
            }
        }
    }

    [Theory]
    [MemberData(nameof(FastFallableAirMoves))]
    public void AirAttack_Down_FastFallsWithoutInterruptingTheMove(MoveId id)
    {
        var move = Moves[id];

        // 出した直後・振っている途中・最終ポーズのどこで押しても、押したティックから落ちる。
        foreach (var pressTick in (int[])[2, move.Hitbox.StartTick, move.TotalTicks, move.TotalTicks + 4])
        {
            var a = Attacking(id).Hold(None, pressTick - 2);
            Assert.True(a.Player.VelY > Spec.FastFallMaxVelY || pressTick > 8);
            a.Hold(Down);
            Assert.True((a.Events[0] & FighterEvents.FastFallStarted) != 0);
            for (var tick = pressTick; !a.Player.Grounded; tick++)
            {
                Assert.Equal((Loco.Attack, id, Math.Min(tick, move.TotalTicks)), (a.Player.Locomotion, a.Player.ActiveMove, a.Player.MoveTick));
                Assert.True(a.Player.IsFastFalling);
                Assert.Equal(Spec.FastFallVelocity, a.Player.VelY);
                Assert.Equal(tick >= move.Hitbox.StartTick, CombatBox.TryGetHitbox(a.Player, Spec, out _));

                // 押し直しても、始まりの通知は繰り返さない。
                a.Hold(tick % 2 == 0 ? None : Down);
                Assert.False((a.Events[0] & FighterEvents.FastFallStarted) != 0);
            }

            Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
            Assert.Equal((MoveId.None, Loco.Landing, false), (a.Player.ActiveMove, a.Player.Locomotion, a.Player.IsFastFalling));
        }
    }

    [Fact]
    public void AirAttack_FastFalling_HitsDummyOnTheWayDown()
    {
        var a = new Arena(31f);
        a.Player = a.Player with { Y = 6f, VelY = 4f, Grounded = false, Locomotion = Loco.Jump };
        a.Hold(AttackZ).Hold(Down).UntilPlayerHits();
        Assert.False(a.Player.Grounded);
        Assert.Equal((Loco.Attack, MoveId.JumpZ, true), (a.Player.Locomotion, a.Player.ActiveMove, a.Player.IsFastFalling));

        // ヒットストップが明けたら、そのまま落ち続けて着地する。
        a.Until(x => x.Player.HitstopTimer == 0).Hold(None);
        Assert.Equal(Spec.FastFallVelocity, a.Player.VelY);
        a.Until(x => x.Player.Grounded);
        Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
        Assert.Equal(1, a.Player.ComboCount);
    }

    [Fact]
    public void AirAttack_DownWithOrRightAfterAttack_FastFallsFromDashJumpZ1()
    {
        // →→↑Z↓ を続けて入れる。Z と同じティックの ↓ も取りこぼさない。
        foreach (var attack in (InputButtons[])[AttackZ, AttackZ | Down])
        {
            var a = new Arena().StartDash().Hold(Right | Jump).Hold(Right, 3).Hold(Right | attack);
            if (attack == AttackZ)
            {
                Assert.True(a.Player.VelY > 0f);
                a.Hold(Right | Down);
            }

            Assert.Equal((MoveId.DashJumpZ1, true, Spec.FastFallVelocity), (a.Player.ActiveMove, a.Player.AttackFastFalling, a.Player.VelY));
        }
    }

    [Fact]
    public void AirAttack_DownHeldSinceBeforeAttack_DoesNotFastFall()
    {
        var a = new Arena();
        a.Player = a.Player with { Y = 6f, Grounded = false, Locomotion = Loco.Fall, PrevButtons = Down };
        a.Hold(Down | AttackZ);
        while (!a.Player.Grounded)
        {
            Assert.False(a.Player.IsFastFalling);
            a.Hold(Down);
        }

        Assert.False((a.Events[0] & FighterEvents.FastFallLanded) != 0);
    }

    [Fact]
    public void AirAttack_DownTappedDuringHitstop_FastFallsAfterwards()
    {
        var a = new Arena(31f);
        a.Player = a.Player with { Y = 1.5f, VelY = 6f, Grounded = false, Locomotion = Loco.Jump };
        a.Dummy = a.Dummy with { Y = 1.5f, Grounded = false, Locomotion = Loco.Launch, HitstunTimer = 60, VelY = 6f };
        a.Hold(AttackZ).UntilPlayerHits();
        var y = a.Player.Y;
        a.Hold(Down);
        Assert.True(a.Player.HitstopTimer > 0);
        Assert.Equal(y, a.Player.Y);
        a.Until(x => x.Player.HitstopTimer == 0).Hold(None);
        Assert.Equal((MoveId.JumpZ, true, Spec.FastFallVelocity), (a.Player.ActiveMove, a.Player.IsFastFalling, a.Player.VelY));
    }

    [Fact]
    public void AirChain_NextStage_ReleasesFastFall_AndCanFastFallAgain()
    {
        var a = Attacking(MoveId.DashJumpZ1).Hold(Down).Until(x => x.Player.MoveTick == Moves[MoveId.DashJumpZ1].ComboCancelStartTick - 1);
        Assert.True(a.Player.AttackFastFalling);

        a.Hold(AttackZ);
        Assert.Equal((MoveId.DashJumpZ2, false), (a.Player.ActiveMove, a.Player.AttackFastFalling));
        Assert.True(a.Player.VelY > 0f);

        a.Hold(Down);
        Assert.Equal((MoveId.DashJumpZ2, true, Spec.FastFallVelocity), (a.Player.ActiveMove, a.Player.AttackFastFalling, a.Player.VelY));
        Assert.True((a.Events[0] & FighterEvents.FastFallStarted) != 0);
    }

    [Fact]
    public void AirAttack_StartedDuringFastFall_KeepsFalling()
    {
        var a = new Arena();
        a.Player = a.Player with { Y = 8f, Grounded = false, Locomotion = Loco.Fall };
        a.Hold(Down).Hold(AttackX);
        while (!a.Player.Grounded)
        {
            Assert.Equal((MoveId.JumpX, true, Spec.FastFallVelocity), (a.Player.ActiveMove, a.Player.IsFastFalling, a.Player.VelY));
            a.Hold(None);
        }

        Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
    }

    [Fact]
    public void AttackFastFalling_ResetsOnLandingAndOnHit()
    {
        // 着地したティックで跳び直しても、次の滞空には持ち越さない。
        var landed = AboutToLand(MoveId.JumpZ).Hold(Down);
        Assert.True(landed.Player.AttackFastFalling);
        landed.Until(x => (x.Events[0] & FighterEvents.Landed) != 0, Jump);
        Assert.True((landed.Events[0] & FighterEvents.FastFallLanded) != 0);
        Assert.Equal((false, Loco.Jump), (landed.Player.IsFastFalling, landed.Player.Locomotion));

        var hit = new Arena(31f);
        hit.Player = hit.Player with
        {
            Y = 0.8f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = MoveId.JumpX, MoveTick = 1, AttackInstanceId = 1,
            AttackFastFalling = true, HitstopTimer = 10,
        };
        hit.Hold(None, 1, AttackZ).Until(x => (x.Events[0] & FighterEvents.HitReceived) != 0, limit: 20);
        Assert.False(hit.Player.AttackFastFalling);
        Assert.False(hit.Player.IsFastFalling);
    }

    [Fact]
    public void DashJumpX2_IgnoresDown_AndDivesToTheEnd()
    {
        var a = Attacking(MoveId.DashJumpX2);
        for (var tick = 2; !a.Player.Grounded; tick++)
        {
            Assert.Equal(MoveId.DashJumpX2, a.Player.ActiveMove);
            a.Hold(tick % 2 == 0 ? Down : None);
            Assert.False((a.Events[0] & FighterEvents.FastFallStarted) != 0);
            Assert.False(a.Player.IsFastFalling);
        }

        Assert.True((a.Events[0] & FighterEvents.FastFallLanded) != 0);
    }

    /// <summary>高い位置で上昇しながら空中技を出した直後の状態。</summary>
    private static Arena Attacking(MoveId id)
    {
        var a = new Arena();
        a.Player = a.Player with
        {
            Y = 20f, VelY = 14f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = id, MoveTick = 1, AttackInstanceId = 1,
        };
        return a;
    }

    // ---- 5. ダッシュキャンセル ----

    [Theory]
    [InlineData(1, MoveId.Z1)]
    [InlineData(2, MoveId.Z2)]
    [InlineData(3, MoveId.Z3)]
    public void DashCancel_AfterHit(int stage, MoveId id)
    {
        var a = new Arena(31.2f).Hold(AttackZ);
        for (var i = 1; i < stage; i++)
        {
            a.UntilPlayerHits().Hold(AttackZ).UntilMove((MoveId)((int)MoveId.Z1 + i));
        }

        Assert.Equal(id, a.Player.ActiveMove);

        // ヒットストップ中に入れ終えた →→ も、キャンセル可能になったティックで出る。
        a.UntilPlayerHits().Hold(Right).Hold(None).Hold(Right);
        a.Until(x => x.Player.MoveTick == Moves[id].DashCancelStartTick - 1, Right);
        Assert.Equal(Loco.Attack, a.Player.Locomotion);
        a.Hold(Right);
        Assert.Equal(Loco.Dash, a.Player.Locomotion);
        Assert.Equal(MoveId.None, a.Player.ActiveMove);

        // そのまま Z で次のコンボへ戻れる。
        a.Hold(Right | AttackZ);
        Assert.Equal(MoveId.DashZ, a.Player.ActiveMove);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1.2f)]
    [InlineData(1.9f)]
    public void DashCancel_ZZLoopKeepsComboGoing(float distance)
    {
        var a = new Arena(30f + distance).Hold(AttackZ).UntilPlayerHits().Hold(AttackZ).UntilMove(MoveId.Z2).UntilPlayerHits();
        a.Hold(Right).Hold(None).Hold(Right).Until(x => x.Player.Locomotion == Loco.Dash, Right);
        a.Hold(Right | AttackZ).UntilPlayerHits().Hold(AttackZ).UntilMove(MoveId.DashZ2).UntilPlayerHits();
        Assert.Equal(4, a.Player.ComboCount);
        Assert.Equal(10f + 12f + 12f + 14f, a.Dummy.Kd);
    }

    [Theory]
    [InlineData(MoveId.Z1)]
    [InlineData(MoveId.Z2)]
    [InlineData(MoveId.Z3)]
    public void DashCancel_NotAllowedOnWhiff(MoveId id)
    {
        var a = new Arena().Hold(AttackZ);
        while (a.Player.ActiveMove != id)
        {
            a.Hold(None).Hold(AttackZ);
        }

        var instance = a.Player.AttackInstanceId;
        a.Until(x => x.Player.MoveTick == Moves[id].DashCancelStartTick - 3).Hold(Right).Hold(None).Hold(Right);
        a.Until(x => x.Player.MoveTick == Moves[id].TotalTicks, Right);
        Assert.Equal(id, a.Player.ActiveMove);
        Assert.Equal(instance, a.Player.AttackInstanceId);
    }

    // ---- 6. ヒットストップ ----

    [Fact]
    public void Hitstop_FreezesBoth_AndKeepsBufferedAttack()
    {
        var a = new Arena(31.2f).Hold(AttackZ).UntilPlayerHits();
        var player = a.Player;
        var dummy = a.Dummy;
        var hitstop = Moves[MoveId.Z1].Hitbox.HitstopTicks;
        Assert.Equal(hitstop, player.HitstopTimer);
        Assert.Equal(hitstop, dummy.HitstopTimer);

        for (var i = 1; i <= hitstop; i++)
        {
            a.Hold(i == 1 ? AttackZ : None);
            Assert.Equal((player.S, player.Y, player.MoveTick), (a.Player.S, a.Player.Y, a.Player.MoveTick));
            Assert.Equal((dummy.S, dummy.Y, dummy.HitstunTimer), (a.Dummy.S, a.Dummy.Y, a.Dummy.HitstunTimer));
            Assert.Equal(hitstop - i, a.Player.HitstopTimer);
            Assert.Equal(Spec.AttackBufferFrames, a.Player.AttackBufferTimer);
        }

        a.Hold(None);
        Assert.Equal(player.MoveTick + 1, a.Player.MoveTick);
        Assert.Equal(dummy.HitstunTimer - 1, a.Dummy.HitstunTimer);
        a.UntilMove(MoveId.Z2);
        Assert.Equal(player.AttackInstanceId + 1, a.Player.AttackInstanceId);
    }

    [Fact]
    public void Hitstop_KeepsBufferedXAndJump()
    {
        var x = new Arena(31.2f).Hold(AttackZ).UntilPlayerHits().Hold(AttackX);
        x.Until(a => a.Player.AttackInstanceId == 2);
        Assert.Equal(MoveId.X1, x.Player.ActiveMove);

        var jump = LaunchWithZZX().Hold(Jump);
        Assert.True(jump.Player.HitstopTimer > 0);
        jump.Until(a => a.Player.Locomotion == Loco.Jump, limit: 20);
    }

    // ---- 7. ダウン値 ----

    [Fact]
    public void Knockdown_FullCycle_ResetsKd()
    {
        var a = new Arena(31.2f);
        a.Dummy.Kd = 95f;
        a.Hold(AttackZ).UntilPlayerHits();
        Assert.Equal(105f, a.Dummy.Kd);
        Assert.Equal(Loco.Launch, a.Dummy.Locomotion);
        const FighterEvents expected = FighterEvents.HitReceived | FighterEvents.Launched | FighterEvents.KnockedDown;
        Assert.Equal(expected, a.Events[1] & expected);

        a.Until(x => x.Dummy.Locomotion == Loco.Down);
        Assert.True(a.Dummy.Grounded);

        // ダウン開始から復帰直後の無敵が切れるまで、どの攻撃も当たらない。
        var hits = a.Player.ComboCount;
        a.Player = FighterState.CreateGrounded(FlatMap, a.Dummy.S - 1f) with { AttackInstanceId = 50 };
        var ticks = 0;
        var wokeUp = false;
        while (a.Dummy.IsInvincible)
        {
            a.Hold(ticks % 2 == 0 ? AttackZ : None);
            Assert.Equal(FighterEvents.None, a.Events[1] & FighterEvents.HitReceived);
            wokeUp |= (a.Events[1] & FighterEvents.WakeupStarted) != 0;
            ticks++;

            if (ticks == Spec.DownFrames)
            {
                Assert.Equal(Loco.Wakeup, a.Dummy.Locomotion);
            }
            else if (ticks == Spec.DownFrames + Spec.WakeupFrames)
            {
                Assert.Equal(Loco.Idle, a.Dummy.Locomotion);
                Assert.Equal(0f, a.Dummy.Kd);
                Assert.False(a.Dummy.WillKnockdown);
            }
        }

        Assert.True(wokeUp);
        Assert.Equal(1, hits);
        Assert.True(a.Player.AttackInstanceId > 50);
        Assert.InRange(
            ticks,
            Spec.DownFrames + Spec.WakeupFrames + Spec.WakeupInvincibleFrames - 1,
            Spec.DownFrames + Spec.WakeupFrames + Spec.WakeupInvincibleFrames);
    }

    [Fact]
    public void Kd_AccumulatesDuringCombo_AndResetsAfterRecovery()
    {
        var a = new Arena(31.2f).Hold(AttackZ).UntilPlayerHits().Hold(AttackZ).UntilMove(MoveId.Z2).UntilPlayerHits();
        Assert.Equal(22f, a.Dummy.Kd);

        a.Until(x => x.Dummy.Locomotion == Loco.Idle);
        a.Hold(None, Spec.KdResetDelayFrames - 1);
        Assert.Equal(22f, a.Dummy.Kd);
        a.Hold(None);
        Assert.Equal(0f, a.Dummy.Kd);
    }

    // ---- 8. 複数ヒット ----

    [Fact]
    public void Attack_HitsMultipleDummies_OnlyOnceEach()
    {
        var a = new Arena(31f, 31.4f, 40f).Hold(AttackZ).UntilPlayerHits();
        Assert.Equal(2, a.Player.ComboCount);
        Assert.Equal(a.Player.AttackInstanceId, a.Fighters[1].LastHitAttackId);
        Assert.Equal(a.Player.AttackInstanceId, a.Fighters[2].LastHitAttackId);
        Assert.Equal(0f, a.Fighters[3].Kd);

        // 判定が残っている間も同じ攻撃は二度当たらない。
        while (a.Player.ActiveMove == MoveId.Z1)
        {
            a.Hold(None);
            Assert.Equal(FighterEvents.None, a.Events[0] & FighterEvents.HitLanded);
        }

        Assert.Equal(10f, a.Fighters[1].Kd);
        Assert.Equal(10f, a.Fighters[2].Kd);
    }

    [Fact]
    public void SimultaneousAttacks_TradeRegardlessOfOrder()
    {
        var a = new Arena(31.2f).Hold(AttackZ, dummyButtons: AttackZ).UntilPlayerHits();
        Assert.Equal(FighterEvents.HitLanded | FighterEvents.HitReceived, a.Events[0]);
        Assert.Equal(a.Events[0], a.Events[1]);
        foreach (var f in a.Fighters)
        {
            Assert.Equal(Loco.Hitstun, f.Locomotion);
            Assert.Equal(MoveId.None, f.ActiveMove);
            Assert.False(f.MoveHitConnected);
            Assert.Equal(10f, f.Kd);
        }
    }

    // ---- 足場の端 ----

    public static TheoryData<MoveId> GroundMoves() =>
        // 着地衝撃波と攻撃起き上がりは入力で直接出す技ではないので除く。
        [.. GreatswordAndEnemyMoves.Where(id => id is not (MoveId.DashJumpLandingShockwave or MoveId.WakeupAttack)
            && Moves[id] is { IsAirMove: false, IsSkill: false })];

    [Theory]
    [MemberData(nameof(GroundMoves))]
    public void GroundAttack_SteppingOffPlatformEdge_CancelsAndFalls(MoveId id)
    {
        foreach (var facing in (int[])[1, -1])
        {
            var a = new Arena(CompactMap, []);
            a.Player = FighterState.CreateGrounded(CompactMap, facing > 0 ? 5.95f : 1.05f, facing) with
            {
                Y = PlatformY, Locomotion = Loco.Attack, ActiveMove = id, MoveTick = 1, AttackInstanceId = 1,
            };
            a.Until(x => !x.Player.Grounded, limit: Moves[id].Hitbox.EndTick);
            Assert.Equal((Loco.Fall, MoveId.None, 0), (a.Player.Locomotion, a.Player.ActiveMove, a.Player.MoveTick));
            Assert.True((a.Events[0] & FighterEvents.LeftGround) != 0);
            Assert.True(facing > 0 ? a.Player.S > 6f : a.Player.S < 1f);
            Assert.False(CombatBox.TryGetHitbox(a.Player, Spec, out _));

            a.Until(x => x.Player.Grounded);
            Assert.Equal(0f, a.Player.Y);
        }
    }

    [Theory]
    [InlineData(AttackZ, 4.9f)]
    [InlineData(AttackX, 4.9f)]
    public void GroundCombo_WalksOffPlatformEdge(InputButtons button, float startS)
    {
        // 1段目では届かず、連打で前へ進むうちに端を越える。
        var a = new Arena(CompactMap, []);
        a.Player = FighterState.CreateGrounded(CompactMap, startS) with { Y = PlatformY };
        a.Tap(button);
        for (var i = 0; a.Player.Grounded && i < 120; i++)
        {
            a.Hold(i % 4 == 0 ? button : None);
        }

        Assert.True(a.Player.AttackInstanceId >= 2);
        Assert.Equal((false, Loco.Fall, MoveId.None), (a.Player.Grounded, a.Player.Locomotion, a.Player.ActiveMove));
        Assert.True(a.Player.S > 6f);
    }

    [Theory]
    [InlineData(Loco.Down)]
    [InlineData(Loco.Wakeup)]
    public void DownedSlide_StillStopsAtPlatformEdge(Loco loco)
    {
        var a = new Arena(CompactMap, []);
        a.Player = FighterState.CreateGrounded(CompactMap, 5.95f) with
        {
            Y = PlatformY, VelS = 6f, Locomotion = loco, DownTimer = 60, WakeupTimer = 60,
        };
        a.Hold(None, 20);
        Assert.Equal((true, PlatformY, loco, 0f), (a.Player.Grounded, a.Player.Y, a.Player.Locomotion, a.Player.VelS));
        Assert.InRange(a.Player.S, 5.9f, 6f);
    }

    // ---- 空中攻撃中の台乗り ----

    [Theory]
    [MemberData(nameof(AirMoves))]
    public void AirAttack_RisingThroughPlatform_LandsOnItImmediately(MoveId id)
    {
        var a = new Arena(CompactMap, [], 3f);
        a.Player = a.Player with
        {
            Y = PlatformY - 0.3f, VelY = 8f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = id, MoveTick = 1, AttackInstanceId = 1,
        };
        while (!a.Player.Grounded)
        {
            Assert.True(a.Player.VelY > 0f);
            Assert.True(a.Player.Y < PlatformY);
            a.Hold(None);
        }

        AssertLandedOnPlatform(a);
    }

    [Theory]
    [InlineData(AttackZ, MoveId.JumpZ)]
    [InlineData(AttackX, MoveId.JumpX)]
    public void JumpAttack_FromGround_LandsOnPlatformWhileRising(InputButtons button, MoveId expected)
    {
        var a = new Arena(CompactMap, [], 3f).Hold(Jump).Hold(None, 4).Hold(button);
        Assert.Equal(expected, a.Player.ActiveMove);
        a.Until(x => x.Player.VelY <= 0f, limit: 20);
        AssertLandedOnPlatform(a);

        // 着地後は、地上の始動技へそのままつながる。
        Assert.Equal(MoveId.Z1, a.Hold(AttackZ).Player.ActiveMove);
    }

    [Fact]
    public void DashJumpZ1_FromGround_LandsOnPlatformWhileRising()
    {
        var a = new Arena(CompactMap, [], 0.5f).StartDash().Hold(Right | Jump).Until(x => x.Player.Y > 1.8f, Right);
        a.Hold(Right | AttackZ);
        Assert.Equal(MoveId.DashJumpZ1, a.Player.ActiveMove);
        a.Until(x => x.Player.VelY <= 0f, Right, limit: 20);
        AssertLandedOnPlatform(a);
    }

    private static void AssertLandedOnPlatform(Arena a)
    {
        Assert.Equal((true, PlatformY, 0f), (a.Player.Grounded, a.Player.Y, a.Player.VelY));
        Assert.Equal((Loco.Landing, MoveId.None), (a.Player.Locomotion, a.Player.ActiveMove));
        Assert.Equal(FighterEvents.Landed, a.Events[0] & (FighterEvents.Landed | FighterEvents.FastFallLanded));
        Assert.False(CombatBox.TryGetHitbox(a.Player, Spec, out _));
    }

    [Theory]
    [InlineData(false, AttackZ)]
    [InlineData(false, AttackX)]
    [InlineData(true, AttackZ)]
    [InlineData(true, AttackX)]
    public void AirAttack_RightAfterJumpingOffPlatform_IsNotPulledBack(bool dash, InputButtons button)
    {
        var a = new Arena(CompactMap, []);
        a.Player = FighterState.CreateGrounded(CompactMap, 2f) with { Y = PlatformY };
        if (dash)
        {
            a.StartDash();
        }

        a.Hold(Right | Jump).Hold(Right | button);
        Assert.Equal(Loco.Attack, a.Player.Locomotion);
        for (var i = 0; i < 6; i++)
        {
            var y = a.Player.Y;
            a.Hold(Right);
            Assert.Equal((false, Loco.Attack), (a.Player.Grounded, a.Player.Locomotion));
            Assert.True(a.Player.Y > y && y > PlatformY);
        }
    }

    [Theory]
    [InlineData(false, Loco.Jump)]
    [InlineData(true, Loco.DashJump)]
    public void JumpWithoutAttack_StillPassesUpThroughPlatform(bool dash, Loco expected)
    {
        var a = new Arena(CompactMap, [], 1.5f);
        if (dash)
        {
            a.StartDash();
        }

        a.Hold(Right | Jump).Until(x => x.Player.Y > PlatformY, Right, limit: 30);
        Assert.Equal((false, expected), (a.Player.Grounded, a.Player.Locomotion));
        Assert.True(a.Player.VelY > 0f);
    }

    [Fact]
    public void AirAttack_WhileDroppingThrough_IgnoresThatPlatform()
    {
        var a = new Arena(CompactMap, [], 3f);
        a.Player = a.Player with
        {
            Y = PlatformY - 0.05f, VelY = 8f, Grounded = false, Locomotion = Loco.Attack, ActiveMove = MoveId.JumpZ, MoveTick = 1,
            DropThroughTimer = 10, DropThroughY = PlatformY,
        };
        a.Hold(None);
        Assert.False(a.Player.Grounded);
        Assert.True(a.Player.Y > PlatformY);
    }

    [Fact]
    public void TryFindStepUpLanding_PicksLowestCrossedPlatform()
    {
        var map = new LineMap(0f, 10f, 0f, [new PlatformDef(0f, 5f, 3f), new PlatformDef(0f, 5f, 2f), new PlatformDef(0f, 5f, 2.5f, IsOneWay: false)]);
        Assert.True(map.TryFindStepUpLanding(1f, 1f, 4f, null, out var y));
        Assert.Equal(2f, y);
        Assert.True(map.TryFindStepUpLanding(1f, 1f, 4f, 2f, out y));
        Assert.Equal(2.5f, y);

        // すり抜け中でも、固定足場は無視しない。
        Assert.True(map.TryFindStepUpLanding(1f, 2.2f, 2.5f, 2.5f, out y));
        Assert.Equal(2.5f, y);

        Assert.False(map.TryFindStepUpLanding(1f, 3f, 4f, null, out _)); // 上面から跳んだ直後。
        Assert.False(map.TryFindStepUpLanding(1f, 1f, 1.9f, null, out _)); // まだ届いていない。
        Assert.False(map.TryFindStepUpLanding(6f, 1f, 4f, null, out _)); // 足場の外。
    }

    // ---- 体の押し出し ----

    private static readonly float BodyWidth = Spec.PushboxWidth;

    /// <summary>1体でも重なっていれば失敗する（計算誤差は許す）。</summary>
    private static void AssertNoOverlap(Arena a)
    {
        for (var i = 0; i < a.Fighters.Length; i++)
        {
            for (var j = i + 1; j < a.Fighters.Length; j++)
            {
                Assert.True(MathF.Abs(a.Fighters[i].S - a.Fighters[j].S) >= BodyWidth - 0.001f, $"{a.Fighters[i].S} / {a.Fighters[j].S}");
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pushbox_WalkingAndDashing_PushesWithoutPassing(bool dash)
    {
        var a = new Arena(33f);
        if (dash)
        {
            a.StartDash();
        }

        for (var i = 0; i < 120; i++)
        {
            a.Hold(Right);
            AssertNoOverlap(a);
            Assert.True(a.Player.S < a.Dummy.S);
        }

        Assert.True(a.Dummy.S > 33.5f);
    }

    [Fact]
    public void Pushbox_BothWalkingTowardEachOther_StopInTheMiddle()
    {
        var a = new Arena(32f).Hold(Right, 60, dummyButtons: Left);
        AssertNoOverlap(a);
        Assert.Equal(31f, (a.Player.S + a.Dummy.S) * 0.5f, 0.01f);
        Assert.Equal(BodyWidth, a.Dummy.S - a.Player.S, 0.01f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Pushbox_AtStageEdge_StopsPlayerInsteadOfOverlapping(int dir)
    {
        var edge = dir > 0 ? FlatMap.MaxS : FlatMap.MinS;
        var button = dir > 0 ? Right : Left;
        var a = new Arena(FlatMap, [edge], edge - (dir * 3f));
        for (var i = 0; i < 90; i++)
        {
            a.Hold(button);
            AssertNoOverlap(a);
        }

        Assert.Equal(edge, a.Dummy.S);
        Assert.Equal(edge - (dir * BodyWidth), a.Player.S, 0.001f);

        // 自分が壁際なら、壁側は動かず相手だけが押し出される。
        var pinned = new Arena(FlatMap, [edge - (dir * 0.2f)], edge).Hold(None);
        Assert.Equal(edge, pinned.Player.S);
        Assert.Equal(edge - (dir * BodyWidth), pinned.Dummy.S, 0.001f);
    }

    [Fact]
    public void Pushbox_SamePosition_SeparatesByIndexOrder()
    {
        var a = new Arena(30f).Hold(None);
        Assert.Equal(30f - (BodyWidth * 0.5f), a.Player.S, 0.001f);
        Assert.Equal(30f + (BodyWidth * 0.5f), a.Dummy.S, 0.001f);

        foreach (var edge in (float[])[FlatMap.MinS, FlatMap.MaxS])
        {
            var wall = new Arena(FlatMap, [edge], edge).Hold(None);
            AssertNoOverlap(wall);
            Assert.True(wall.Player.S < wall.Dummy.S);
        }
    }

    [Fact]
    public void Pushbox_ManyFightersAgainstWall_Settle()
    {
        var a = new Arena(FlatMap, [58f, 58.4f, 58.8f], 56f).StartDash();
        for (var i = 0; i < 240; i++)
        {
            // 押し込み続けている間も、並び順は入れ替わらない。
            a.Hold(Right);
            for (var j = 1; j < a.Fighters.Length; j++)
            {
                Assert.True(a.Fighters[j].S - a.Fighters[j - 1].S > BodyWidth * 0.5f);
            }
        }

        a.Hold(None, 10);
        AssertNoOverlap(a);
        Assert.Equal(FlatMap.MaxS, a.Fighters[3].S);

        // 落ち着いた後は細かく震えない。
        FighterState[] settled = [.. a.Fighters];
        a.Hold(None, 5);
        for (var i = 0; i < settled.Length; i++)
        {
            Assert.Equal(settled[i].S, a.Fighters[i].S, 0.001f);
        }
    }

    [Fact]
    public void Pushbox_JumpPassesOverHead()
    {
        var a = new Arena(31.5f).Hold(Right | Jump).Until(x => x.Player.Grounded, Right);
        Assert.Equal(31.5f, a.Dummy.S);
        Assert.True(a.Player.S > a.Dummy.S + BodyWidth);
    }

    [Theory]
    [InlineData(Loco.Down)]
    [InlineData(Loco.Wakeup)]
    [InlineData(Loco.Idle)] // 起き上がり直後の無敵。
    public void Pushbox_PassesThroughDownedOrInvincible(Loco loco)
    {
        var a = new Arena(31f);
        a.Dummy = a.Dummy with { Locomotion = loco, DownTimer = 90, WakeupTimer = 90, InvincibleTimer = 90 };
        a.Hold(Right, 40);
        Assert.Equal(31f, a.Dummy.S);
        Assert.True(a.Player.S > 32f);
    }

    [Fact]
    public void Pushbox_PushedOffPlatformDuringAttack_Falls()
    {
        // 足場の端で攻撃中に押し出されても、宙に浮いたまま残らない。
        var a = new Arena(CompactMap, [5.7f], 5.9f);
        a.Player.Y = a.Dummy.Y = PlatformY;
        a.Hold(Left | AttackX, 2);
        Assert.True(a.Player.S > 6f);
        Assert.False(a.Player.Grounded);
        Assert.Equal(MoveId.None, a.Player.ActiveMove);
        a.Until(x => x.Player.Grounded);
        Assert.Equal(0f, a.Player.Y);
    }

    [Fact]
    public void GroundCombo_PushesDummyForward_AndKeepsConnectingAtWall()
    {
        // 当たった後も踏み込みが続き、相手を押し込みながら前へ出る。
        var a = new Arena(30.7f).Hold(AttackZ).UntilPlayerHits();
        var (player, dummy) = (a.Player.S, a.Dummy.S);
        a.Until(x => x.Player.MoveTick == Moves[MoveId.Z1].TotalTicks);
        Assert.True(a.Player.S > player);
        Assert.True(a.Dummy.S > dummy);

        foreach (var button in (InputButtons[])[AttackZ, AttackX])
        {
            var wall = new Arena(FlatMap, [FlatMap.MaxS], FlatMap.MaxS - 1f);
            var stages = button == AttackZ ? 4 : 3;
            for (var i = 1; i <= stages; i++)
            {
                wall.Hold(button).Until(x => x.Player.AttackInstanceId == i).UntilPlayerHits();
                AssertNoOverlap(wall);
            }

            Assert.Equal(stages, wall.Player.ComboCount);
        }
    }

    // ---- 9. 決定論 ----

    [Fact]
    public void Determinism_WorldStepsAreIdentical_AndCoverCombat()
    {
        var inputs = CreateInputs(seed: 4244, count: 30000);
        var a = CreateWorld();
        var b = CreateWorld();
        var seen = FighterEvents.None;
        var seenMoves = new HashSet<MoveId>();
        for (var i = 0; i < inputs.Length; i++)
        {
            seen |= StepWorld(a, inputs[i]);
            seenMoves.Add(a[0].ActiveMove);
        }

        for (var i = 0; i < inputs.Length; i++)
        {
            StepWorld(b, inputs[i]);
        }

        Assert.Equal(a, b);
        const FighterEvents combat = FighterEvents.AttackStarted | FighterEvents.HitLanded | FighterEvents.HitReceived
            | FighterEvents.Launched | FighterEvents.KnockedDown | FighterEvents.WakeupStarted;
        Assert.Equal(combat, seen & combat);

        // スキルと敵専用技は、この入力列では出ない（Phase3CombatTests で検証する）。攻撃起き上がりも出ない。
        Assert.Equal(Enum.GetValues<MoveId>().Count(id => id < MoveId.SkillRush && id != MoveId.WakeupAttack), seenMoves.Count(id => id < MoveId.SkillRush));
    }

    [Fact]
    public void Determinism_RollbackAndResimulateMatches()
    {
        var inputs = CreateInputs(seed: 99, count: 2000);
        var history = new FighterState[inputs.Length + 1][];
        history[0] = CreateWorld();
        for (var i = 0; i < inputs.Length; i++)
        {
            history[i + 1] = [.. history[i]];
            StepWorld(history[i + 1], inputs[i]);
        }

        for (var start = 0; start + 8 < history.Length; start++)
        {
            FighterState[] world = [.. history[start]];
            for (var i = 0; i < 8; i++)
            {
                StepWorld(world, inputs[start + i]);
            }

            Assert.Equal(history[start + 8], world);
        }
    }

    [Fact]
    public void Step_DoesNotAllocate()
    {
        var inputs = CreateInputs(seed: 7, count: 2000);
        var world = CreateWorld();
        var specs = new[] { Spec, Spec, Spec };
        var events = new FighterEvents[3];
        var frame = new InputFrame[3];
        void Run()
        {
            foreach (var input in inputs)
            {
                (frame[0], frame[1]) = input;
                CombatWorld.Step(world, frame, specs, CompactMap, events);
            }
        }

        Run();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static FighterState[] CreateWorld() =>
    [
        FighterState.CreateGrounded(CompactMap, 6f),
        FighterState.CreateGrounded(CompactMap, 8f, -1),
        FighterState.CreateGrounded(CompactMap, 11f, -1),
    ];

    private static FighterEvents StepWorld(FighterState[] world, (InputFrame Player, InputFrame Rival) input)
    {
        Span<FighterEvents> events = stackalloc FighterEvents[3];
        CombatWorld.Step(world, [input.Player, input.Rival, InputFrame.Empty], [Spec, Spec, Spec], CompactMap, events);
        return events[0] | events[1] | events[2];
    }

    /// <summary>攻撃連打を多めに含む2人分の擬似乱数入力列。相手側はまばらに反撃する。</summary>
    private static (InputFrame Player, InputFrame Rival)[] CreateInputs(int seed, int count)
    {
        InputButtons[] choices =
        [
            None, Right, None, Right, Left, None, Left, Right | Jump, Left | Jump, Down,
            AttackZ, None, AttackZ, None, AttackX, None, Right | AttackZ, Left | AttackZ, Right | AttackX, Left | AttackX,
        ];
        var random = new Random(seed);
        var player = Generate(1);
        var rival = Generate(5);
        return player.Zip(rival).ToArray();

        InputFrame[] Generate(int idleWeight)
        {
            var frames = new InputFrame[count];
            for (var i = 0; i < count;)
            {
                var buttons = random.Next(idleWeight) == 0 ? choices[random.Next(choices.Length)] : None;
                for (var n = random.Next(1, 8); n > 0 && i < count; n--)
                {
                    frames[i++] = new InputFrame(buttons);
                }
            }

            return frames;
        }
    }
}
