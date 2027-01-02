using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

public class WakeupCounterTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly LineMap Map = new(0f, 60f, 0f);

    private sealed class World
    {
        public readonly FighterState[] Fighters;
        public readonly FighterSpec[] Specs;
        public readonly FighterEvents[] Events = new FighterEvents[2];
        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public WorldState State;

        public World(FighterState p1, FighterState p2, FighterSpec? spec1 = null, FighterSpec? spec2 = null)
        {
            Fighters = [p1, p2];
            Specs = [spec1 ?? Spec, spec2 ?? Spec];
        }

        public void Step(InputButtons p1, InputButtons p2 = None) =>
            CombatWorld.Step(Fighters, [new InputFrame(p1), new InputFrame(p2)], Specs, Map, Events, ref State, Projectiles);

        public void Hold(InputButtons p1, int ticks, InputButtons p2 = None)
        {
            for (var i = 0; i < ticks; i++)
            {
                Step(p1, p2);
            }
        }
    }

    private static FighterState Downed(float s = 10f) =>
        FighterState.CreateGrounded(Map, s, Spec) with
        {
            Locomotion = FighterLocomotionState.Down,
            DownTimer = 2,
            InvincibleTimer = 60,
            WillKnockdown = true,
        };

    private static FighterState Enemy(float s) =>
        FighterState.CreateGrounded(Map, s, Spec, facing: -1, team: FighterState.EnemyTeam);

    [Fact]
    public void Wakeup_WithDirection_RollsThatWayInvincible()
    {
        var w = new World(Downed(), Enemy(30f));
        w.Hold(Right, 3);
        Assert.Equal(FighterLocomotionState.Roll, w.Fighters[0].Locomotion);
        Assert.True(w.Fighters[0].VelS > 0f);
        Assert.True(w.Fighters[0].IsInvincible);
        var s = w.Fighters[0].S;
        w.Hold(Right, 25);
        Assert.True(w.Fighters[0].S > s + 1f);
        Assert.Equal(FighterLocomotionState.Walk, w.Fighters[0].Locomotion);
    }

    [Fact]
    public void Wakeup_WithAttackButton_AttacksInvincible()
    {
        var w = new World(Downed(), Enemy(30f));
        w.Hold(AttackZ, 3);
        Assert.Equal(MoveId.WakeupAttack, w.Fighters[0].ActiveMove);
        Assert.True(w.Fighters[0].IsInvincible);
    }

    [Fact]
    public void WakeupAttack_HitsBehindToo()
    {
        var w = new World(Downed(), Enemy(8.4f));
        w.Hold(AttackZ, 45);
        Assert.True(w.Fighters[1].Hp < Spec.MaxHp);
    }

    [Fact]
    public void Wakeup_WithoutInput_NormalWakeup()
    {
        var w = new World(Downed(), Enemy(30f));
        w.Hold(None, 3);
        Assert.Equal(FighterLocomotionState.Wakeup, w.Fighters[0].Locomotion);
    }

    private static World CounterWorld()
    {
        var spec = Spec with { Skills = SkillLoadout.Default.WithSlot(0, 6).ApplyTo(SkillTable.Default) };
        var p1 = FighterState.CreateGrounded(Map, 10f, spec) with { Mp = 400f };
        return new World(p1, Enemy(11.2f), spec1: spec);
    }

    [Fact]
    public void Counter_Melee_StaggersAttackerAndSlashesUp()
    {
        var w = CounterWorld();
        w.Step(Skill1);
        Assert.Equal(MoveId.SkillCounter, w.Fighters[0].ActiveMove);
        var hp = w.Fighters[0].Hp;
        w.Hold(None, 20);
        w.Hold(None, 80, AttackZ);
        Assert.Equal(hp, w.Fighters[0].Hp);
        Assert.True(w.Fighters[0].CounterTriggered);
        Assert.True(w.Fighters[1].Hp < Spec.MaxHp);
    }

    [Fact]
    public void Counter_Projectile_ReflectsDiagonallyUp()
    {
        var bow = FighterSpec.ForWeapon(WeaponKind.Bow);
        var spec = Spec with { Skills = SkillLoadout.Default.WithSlot(0, 6).ApplyTo(SkillTable.Default) };
        var p1 = FighterState.CreateGrounded(Map, 10f, spec) with { Mp = 400f };
        var p2 = FighterState.CreateGrounded(Map, 14f, bow, facing: -1, team: FighterState.EnemyTeam) with { Mp = 400f };
        var w = new World(p1, p2, spec1: spec, spec2: bow);
        w.Step(Skill1, AttackX);
        var hp = w.Fighters[0].Hp;
        var reflected = false;
        for (var i = 0; i < 90 && !reflected; i++)
        {
            w.Step(None);
            reflected = w.Projectiles.Any(p => p.Active && p.Team == FighterState.PlayerTeam && p.VelY > 0f && p.VelS > 0f);
        }

        Assert.True(reflected);
        Assert.Equal(hp, w.Fighters[0].Hp);
    }

    [Fact]
    public void Counter_FreezeSkill_CannotBeCountered()
    {
        var w = CounterWorld();
        w.Fighters[1].Mp = 400f;
        w.Step(Skill1, Skill2);
        var hp = w.Fighters[0].Hp;
        w.Hold(None, 80);
        Assert.False(w.Fighters[0].CounterTriggered);
        Assert.True(w.Fighters[0].Hp < hp);
    }

    [Fact]
    public void Counter_Whiff_NoSlashAndNoCooldown()
    {
        var w = CounterWorld();
        w.Step(Skill1);
        w.Hold(None, 100);
        Assert.Equal(MoveId.None, w.Fighters[0].ActiveMove);
        Assert.Equal(0, w.Fighters[0].GetSkillCooldown(0));
        Assert.Equal(Spec.MaxHp, w.Fighters[1].Hp);
    }

    [Fact]
    public void PhantomBlade_HitboxGrows()
    {
        var normal = FighterState.CreateGrounded(Map, 10f, Spec) with { ActiveMove = MoveId.Z1, MoveTick = 10 };
        var giant = normal with { PhantomBladeTimer = 900 };
        Assert.True(CombatBox.TryGetHitbox(normal, Spec, out var a));
        Assert.True(CombatBox.TryGetHitbox(giant, Spec, out var b));
        Assert.True(b.Width > a.Width * 2f);
        Assert.True(b.MaxS > a.MaxS);
    }

    [Fact]
    public void PowerSlash_WithoutClassChange_HasNoPhantomBlade()
    {
        var spec = Spec with { Skills = SkillLoadout.Default.WithSlot(0, 7).ApplyTo(SkillTable.Default) };
        var p1 = FighterState.CreateGrounded(Map, 10f, spec) with { Mp = 400f };
        var w = new World(p1, Enemy(30f), spec1: spec);
        w.Step(Skill1);
        Assert.Equal(MoveId.SkillArmageddonBlade, w.Fighters[0].ActiveMove);
        Assert.Equal(("パワースラッシュ", "POWER SLASH"), (spec.Moves[MoveId.SkillArmageddonBlade].Name, spec.Skills[0]!.DisplayName));
        Assert.Equal(0, w.Fighters[0].PhantomBladeTimer);
    }
}
