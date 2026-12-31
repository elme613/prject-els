using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

public class MotivationTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly LineMap Map = new(0f, 60f, 0f);

    [Fact]
    public void PlayerHpAndMp_Are1000And400()
    {
        Assert.Equal((1000, 400f), (Spec.MaxHp, Spec.MaxMp));
    }

    [Fact]
    public void Gauge_FillsIntoStacks_UpToThree()
    {
        var state = new FighterState();
        state.AddMotivation(250f);
        Assert.Equal((2, 50f), (state.MotivationStacks, state.MotivationGauge));
        state.AddMotivation(1000f);
        Assert.Equal((3, FighterState.MotivationGaugeMax), (state.MotivationStacks, state.MotivationGauge));
    }

    [Fact]
    public void SeriousMode_FreezesOthers_TransformThen30FrameAdvantage_AndBoostsDamage()
    {
        var fighters = new[]
        {
            FighterState.CreateGrounded(Map, 10f, Spec) with { MotivationStacks = 1 },
            FighterState.CreateGrounded(Map, 20f, Spec, facing: -1, team: FighterState.EnemyTeam),
        };
        var specs = new[] { Spec, Spec };
        var events = new FighterEvents[2];
        var world = new WorldState();
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];

        void Step(InputButtons p1, InputButtons p2) =>
            CombatWorld.Step(fighters, [new InputFrame(p1), new InputFrame(p2)], specs, Map, events, ref world, projectiles);

        Step(SeriousMode, None);
        Assert.Equal(0, fighters[0].MotivationStacks);
        Assert.True(world.IsSkillFreezing);
        Assert.Equal(FighterState.SeriousFreezeTicks, world.SkillFreezeTicks);

        // 変身の1秒は本人も動けず、相手も止まったまま。
        for (var i = 0; i < FighterState.SeriousTransformTicks; i++)
        {
            Step(Right, Left);
        }

        Assert.Equal(10f, fighters[0].S);
        Assert.Equal(20f, fighters[1].S);
        Assert.True(fighters[0].IsSeriousMode);
        Assert.Equal(FighterState.SeriousDamageScale, fighters[0].DamageScale);

        // 残りの暗転30fは本人だけが動ける（有利フレーム）。
        var advantage = 0;
        while (world.IsSkillFreezing)
        {
            var before = fighters[0].S;
            Step(Right, Left);
            if (fighters[0].S > before)
            {
                advantage++;
            }

            Assert.Equal(20f, fighters[1].S);
        }

        Assert.Equal(30, advantage);
    }

    [Fact]
    public void SeriousMode_AdvantageWalk_DoesNotPassThroughOpponent()
    {
        var fighters = new[]
        {
            FighterState.CreateGrounded(Map, 10f, Spec) with { MotivationStacks = 1 },
            FighterState.CreateGrounded(Map, 11f, Spec, facing: -1, team: FighterState.EnemyTeam),
        };
        var specs = new[] { Spec, Spec };
        var events = new FighterEvents[2];
        var world = new WorldState();
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];

        void Step(InputButtons p1) =>
            CombatWorld.Step(fighters, [new InputFrame(p1), new InputFrame(None)], specs, Map, events, ref world, projectiles);

        Step(SeriousMode);
        while (world.IsSkillFreezing)
        {
            Step(Right | Dash);
        }

        Assert.Equal(11f, fighters[1].S);
        Assert.True(fighters[0].S < fighters[1].S, $"owner passed through: {fighters[0].S}");
    }

    [Fact]
    public void SeriousMode_AdvantageAttack_HitsFrozenOpponent()
    {
        var fighters = new[]
        {
            FighterState.CreateGrounded(Map, 10f, Spec) with { MotivationStacks = 1 },
            FighterState.CreateGrounded(Map, 11f, Spec, facing: -1, team: FighterState.EnemyTeam),
        };
        var specs = new[] { Spec, Spec };
        var events = new FighterEvents[2];
        var world = new WorldState();
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        var hpBefore = fighters[1].Hp;

        void Step(InputButtons p1) =>
            CombatWorld.Step(fighters, [new InputFrame(p1), new InputFrame(None)], specs, Map, events, ref world, projectiles);

        Step(SeriousMode);
        for (var i = 0; i < FighterState.SeriousTransformTicks; i++)
        {
            Step(None);
        }

        // 有利中に攻撃すると、暗転が明ける前に当たる。
        Step(AttackZ);
        while (world.IsSkillFreezing && fighters[1].Hp >= hpBefore)
        {
            Step(None);
        }

        Assert.True(world.IsSkillFreezing);
        Assert.True(fighters[1].Hp < hpBefore, $"hp {fighters[1].Hp} / {hpBefore}");
    }

    [Fact]
    public void SeriousMode_NeedsAStack()
    {
        var state = FighterState.CreateGrounded(Map, 10f, Spec);
        state = FighterSim.Step(state, new InputFrame(SeriousMode), Spec, Map, out var events);
        Assert.Equal(FighterEvents.None, events & FighterEvents.SeriousModeActivated);
        Assert.Equal(0, state.SeriousModeTimer);
    }

    [Fact]
    public void SeriousMode_CancelsCommandAttack_LikeSkill()
    {
        var state = FighterState.CreateGrounded(Map, 10f, Spec);
        state.MotivationStacks = 1;
        state = FighterSim.Step(state, new InputFrame(AttackZ), Spec, Map, out _);
        Assert.NotEqual(MoveId.None, state.ActiveMove);
        state = FighterSim.Step(state, new InputFrame(SeriousMode), Spec, Map, out var events);
        Assert.NotEqual(FighterEvents.None, events & FighterEvents.SeriousModeActivated);
        Assert.Equal(MoveId.None, state.ActiveMove);
        Assert.Equal(0, state.MotivationStacks);
    }

    [Fact]
    public void DashButton_InAir_StartsAirDash_AndReleaseCancels()
    {
        var state = FighterState.CreateGrounded(Map, 10f, Spec);
        state = FighterSim.Step(state, new InputFrame(Jump), Spec, Map, out _);
        for (var i = 0; i < 10; i++)
        {
            state = FighterSim.Step(state, new InputFrame(None), Spec, Map, out _);
        }

        Assert.False(state.Grounded);
        state = FighterSim.Step(state, new InputFrame(Right | Dash), Spec, Map, out _);
        Assert.Equal(FighterLocomotionState.AirDash, state.Locomotion);
        Assert.True(state.DashMomentum);
        Assert.True(state.VelS >= Spec.AirDashSpeed);

        state = FighterSim.Step(state, new InputFrame(Right), Spec, Map, out _);
        Assert.False(state.DashMomentum);
    }

    [Fact]
    public void BalanceValues_Phoenix_GigaFlare_ManaPillar_StaffDashJumpAngle()
    {
        var phoenix = FighterSpec.ForWeapon(WeaponKind.Bow).Moves[MoveId.BowSkillPhoenixStrike].Projectile!;
        Assert.Equal((8.5f, 1.95f, 1.725f), (phoenix.VelS, phoenix.HalfWidth, phoenix.HalfHeight));

        var giga = FighterSpec.ForWeapon(WeaponKind.Staff).Moves[MoveId.StaffSkillGigaFlare];
        Assert.True(giga.Projectile!.MultiHitIntervalTicks > 0);
        Assert.False(giga.Hitbox.ForceKnockdown);
        Assert.True(giga.Hitbox.KnockbackS < 5f);

        var pillar = SkillTable.Staff[1]!;
        Assert.Equal((75f, 480), (pillar.MpCost, pillar.CooldownTicks));

        foreach (var id in (MoveId[])[MoveId.StaffDashJumpX1, MoveId.StaffDashJumpX2, MoveId.StaffDashJumpX3])
        {
            var shot = FighterSpec.ForWeapon(WeaponKind.Staff).Moves[id].Projectile!;
            Assert.Equal(shot.VelS, -shot.VelY);
        }
    }
}
