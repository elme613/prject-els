using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

/// <summary>敵の無敵にならないダウンと、動かないカカシの検証。</summary>
public class SuperArmorDownTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly LineMap Map = new(0f, 60f, 0f);

    private sealed class Duel(FighterSpec enemySpec, float enemyS = 11.2f)
    {
        public readonly FighterState[] Fighters =
        [
            FighterState.CreateGrounded(Map, 10f, Spec) with { Mp = 0f },
            FighterState.CreateGrounded(Map, enemyS, enemySpec, -1, FighterState.EnemyTeam),
        ];

        public readonly FighterEvents[] Events = new FighterEvents[2];
        private readonly FighterSpec[] _specs = [Spec, enemySpec];
        private WorldState _world = new();

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState Enemy => ref Fighters[1];

        public void Step(InputButtons player = None, InputButtons enemy = None) =>
            CombatWorld.Step(Fighters, [new InputFrame(player), new InputFrame(enemy)], _specs, Map, Events, ref _world);

        /// <summary>目の前に立ち直して Z1 を1回当てる。相手の位置は変えない。</summary>
        /// <returns>与えたダメージ。</returns>
        public int HitOnce(float distance = 1.2f)
        {
            Player = FighterState.CreateGrounded(Map, Enemy.S - distance, Spec) with { AttackInstanceId = Player.AttackInstanceId };
            var hp = Enemy.Hp;
            Step(AttackZ);
            for (var i = 0; i < 20 && Enemy.Hp == hp; i++)
            {
                Step();
            }

            return hp - Enemy.Hp;
        }

        public void Until(Func<Duel, bool> condition, InputButtons enemy = None)
        {
            for (var i = 0; i < 300; i++)
            {
                if (condition(this))
                {
                    return;
                }

                Step(None, enemy);
            }

            Assert.Fail("条件を満たしませんでした。");
        }
    }

    private static readonly int Z1Damage = Spec.Moves[MoveId.Z1].Hitbox.Damage;

    public static TheoryData<FighterSpec> DownableEnemies => [FighterSpec.EnemyDefault, FighterSpec.BossDefault, FighterSpec.LargeBossDefault];

    [Fact]
    public void Specs_OnlyEnemiesUseSuperArmorDown()
    {
        Assert.Equal((false, 0f), (Spec.UsesSuperArmorDown, Spec.DownDamageReduction));
        foreach (var spec in new[] { FighterSpec.EnemyDefault, FighterSpec.BossDefault, FighterSpec.LargeBossDefault, FighterSpec.AreaBossDefault })
        {
            Assert.Equal((true, 0.25f), (spec.UsesSuperArmorDown, spec.DownDamageReduction));
        }
    }

    [Theory]
    [MemberData(nameof(DownableEnemies))]
    public void EnemyDown_IsArmoredNotInvincible_UntilIdle(FighterSpec enemySpec)
    {
        var d = new Duel(enemySpec with { MaxHp = 5000 });
        d.Enemy.Kd = enemySpec.KdMax - 1f;
        Assert.Equal(Z1Damage, d.HitOnce());
        Assert.NotEqual(FighterEvents.None, d.Events[1] & FighterEvents.KnockedDown);

        // 攻撃・方向キーを入れていても、無敵の付く起き上がりにはならない。
        var seen = new HashSet<Loco>();
        while (d.Enemy.Locomotion != Loco.Idle)
        {
            Assert.True(d.Enemy.IsSuperArmor);
            Assert.False(d.Enemy.IsInvincible);
            Assert.Equal(0, d.Enemy.InvincibleTimer);
            seen.Add(d.Enemy.Locomotion);
            d.Step(None, AttackZ | Right);
            Assert.True(d.Enemy.Tick < 600);
        }

        Assert.Equal([Loco.Launch, Loco.Down, Loco.Wakeup], seen);
        Assert.Equal((false, false, false, 0f), (d.Enemy.IsSuperArmor, d.Enemy.IsInvincible, d.Enemy.WillKnockdown, d.Enemy.Kd));
        d.Step();
        Assert.Equal(Z1Damage, d.HitOnce());
        Assert.NotEqual(FighterEvents.None, d.Events[1] & FighterEvents.HitReceived);
    }

    [Theory]
    [InlineData(Loco.Launch)]
    [InlineData(Loco.Down)]
    [InlineData(Loco.Wakeup)]
    public void EnemyDown_TakesReducedDamage_WithoutFlinching(Loco phase)
    {
        var d = Knocked(FighterSpec.EnemyDefault with { MaxHp = 5000, DownFrames = 60, WakeupFrames = 60 }, phase);
        if (phase == Loco.Launch)
        {
            // 当てるまで空中に居続けるよう、高さを保つ。
            d.Enemy.VelY = 8f;
        }

        Assert.Equal((int)MathF.Round(Z1Damage * 0.75f), d.HitOnce());
        Assert.NotEqual(FighterEvents.None, d.Events[1] & FighterEvents.SuperArmorAbsorbed);
        Assert.Equal(FighterEvents.None, d.Events[1] & (FighterEvents.HitReceived | FighterEvents.Launched));
        Assert.Equal((phase, true), (d.Enemy.Locomotion, d.Enemy.SuperArmorDown));
    }

    [Fact]
    public void EnemyDown_DealsAtLeastOneDamage()
    {
        var d = Knocked(FighterSpec.EnemyDefault with { DownFrames = 60, DownDamageReduction = 1f }, Loco.Down);
        Assert.Equal(1, d.HitOnce());
    }

    [Fact]
    public void EnemyDown_CanBeDefeated()
    {
        var d = Knocked(FighterSpec.EnemyDefault with { DownFrames = 60 }, Loco.Down);
        d.Enemy.Hp = 1;
        Assert.Equal(1, d.HitOnce());
        Assert.Equal((true, false, true), (d.Enemy.IsDefeated, d.Enemy.SuperArmorDown, d.Enemy.IsInvincible));
        Assert.NotEqual(FighterEvents.None, d.Events[1] & FighterEvents.Defeated);
    }

    [Fact]
    public void ForceKnockdown_StartsArmoredDown()
    {
        var forced = Spec.Moves[MoveId.Z4];
        Assert.True(forced.Hitbox.ForceKnockdown);
        var d = new Duel(FighterSpec.EnemyDefault with { MaxHp = 5000 });
        d.Player = d.Player with { Locomotion = Loco.Attack, ActiveMove = MoveId.Z4, MoveTick = forced.Hitbox.StartTick - 1, AttackInstanceId = 1 };
        d.Step();
        Assert.Equal((true, true, false), (d.Enemy.WillKnockdown, d.Enemy.SuperArmorDown, d.Enemy.IsInvincible));
    }

    [Fact]
    public void PlayerDown_StaysInvincible()
    {
        var d = Knocked(Spec, Loco.Down);
        Assert.Equal((false, false, true), (d.Enemy.SuperArmorDown, d.Enemy.IsSuperArmor, d.Enemy.IsInvincible));
        Assert.Equal(0, d.HitOnce());
    }

    [Fact]
    public void EnemyDown_LosingFooting_FallsAndLiesDownAgain()
    {
        var spec = FighterSpec.EnemyDefault;
        var state = FighterState.CreateGrounded(Map, 10f, spec, -1, FighterState.EnemyTeam) with
        {
            Y = 2f, Locomotion = Loco.Down, DownTimer = 20, WillKnockdown = true, SuperArmorDown = true, Kd = 100f,
        };
        state = FighterSim.Step(state, InputFrame.Empty, spec, Map, out _);
        Assert.Equal((Loco.Launch, true), (state.Locomotion, state.IsSuperArmor));
        for (var i = 0; i < 60 && state.Locomotion == Loco.Launch; i++)
        {
            state = FighterSim.Step(state, InputFrame.Empty, spec, Map, out _);
        }

        Assert.Equal((Loco.Down, 0f, true), (state.Locomotion, state.Y, state.SuperArmorDown));
    }

    [Theory]
    [InlineData(1, 0.25f)]
    [InlineData(2, 0.35f)]
    [InlineData(3, 0.45f)]
    public void World_ScalesDownDamageReduction(int chapter, float expected)
    {
        var rules = new RunRules(Map, Spec);
        var specs = rules.GetSpecs(new RunState { Chapter = chapter, Stage = 7 });
        Assert.Equal(expected, specs[RunRules.FirstMinion].DownDamageReduction, 4);
        Assert.Equal(expected, specs[RunRules.Boss].DownDamageReduction, 4);
        Assert.Equal(expected, rules.GetSpecs(new RunState { Chapter = chapter, Stage = 8 })[RunRules.Boss].DownDamageReduction, 4);
        Assert.Equal(0f, specs[RunRules.Player].DownDamageReduction);
        Assert.Equal(0.5f, rules.GetSpecs(new RunState { Chapter = 3, Stage = 8, IsAreaBoss = true })[RunRules.Boss].DownDamageReduction, 4);
    }

    // ---- カカシ ----

    [Fact]
    public void Scarecrow_TakesHitsButNeverMoves()
    {
        var d = new Duel(FighterSpec.RestScarecrowDefault, 12f);
        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(Z1Damage, d.HitOnce(1.6f));
            Assert.Equal(1, d.Player.ComboCount);
            Assert.True(d.Player.HitstopTimer > 0 && d.Enemy.HitstopTimer > 0);
            Assert.True(d.Player.Mp > 0f);
            AssertPlanted(d);
        }

        foreach (var id in new[] { MoveId.Z4, MoveId.X3, MoveId.XXZ, MoveId.SkillRising })
        {
            var hp = d.Enemy.Hp;
            d.Player = FighterState.CreateGrounded(Map, 10.4f, Spec) with
            {
                Locomotion = Loco.Attack, ActiveMove = id, MoveTick = Spec.Moves[id].Hitbox.StartTick - 1, AttackInstanceId = d.Player.AttackInstanceId + 1,
            };
            for (var i = 0; i < 60; i++)
            {
                d.Step(None, Left | Jump);
                AssertPlanted(d);
            }

            Assert.True(d.Enemy.Hp < hp, $"{id} が当たっていません。");
        }

        static void AssertPlanted(Duel d)
        {
            Assert.Equal((12f, 0f, 0f, 0f, 0f), (d.Enemy.S, d.Enemy.Y, d.Enemy.VelS, d.Enemy.VelY, d.Enemy.Kd));
            Assert.True(d.Enemy is { Grounded: true, Facing: -1, Locomotion: Loco.Hitstun or Loco.Idle });
        }
    }

    [Fact]
    public void Scarecrow_IsNotPushed_AndBlocksPlayer()
    {
        var d = new Duel(FighterSpec.RestScarecrowDefault, 12f);
        for (var i = 0; i < 120; i++)
        {
            d.Step(Right | Dash);
        }

        Assert.Equal(12f, d.Enemy.S);
        Assert.Equal(12f - ((Spec.PushboxWidth + FighterSpec.RestScarecrowDefault.PushboxWidth) * 0.5f), d.Player.S, 2);
    }

    [Fact]
    public void Scarecrow_RefillsWhenHpRunsOut()
    {
        var d = new Duel(FighterSpec.RestScarecrowDefault, 12f);
        d.Enemy.Hp = 1;
        d.HitOnce(1.6f);
        Assert.Equal((FighterSpec.RestScarecrowDefault.MaxHp, false), (d.Enemy.Hp, d.Enemy.IsDefeated));
        Assert.Equal(FighterEvents.None, d.Events[1] & (FighterEvents.Defeated | FighterEvents.KnockedDown));
    }

    private static Duel Knocked(FighterSpec spec, Loco phase)
    {
        var d = new Duel(spec);
        d.Enemy.Kd = spec.KdMax - 1f;
        d.HitOnce();
        d.Until(x => x.Enemy.Locomotion == phase && x.Enemy.HitstopTimer == 0);
        return d;
    }
}
