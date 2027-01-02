using System.Reflection;
using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class Phase5RogueliteTests
{
    private static readonly MoveTable Moves = MoveTable.Default;

    /// <summary>本編と同じ足場の並び。</summary>
    private static readonly LineMap StageMap = new(1f, 59f, 0f,
    [
        new(8f, 14f, 2.3f), new(12f, 18f, 4.6f), new(24f, 27f, 2.3f), new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f), new(44f, 54f, 2.3f), new(46f, 52f, 4.6f),
    ]);

    private static UpgradeStackCounts Cards(params UpgradeId[] ids) => ids.Aggregate(default(UpgradeStackCounts), (c, id) => c.Add(id));

    private static FighterSpec Build(WeaponKind weapon, params UpgradeId[] ids) =>
        FighterSpec.ForWeapon(weapon).ApplyBuild(BuildModifiers.Create(Cards(ids), default));

    private static int Scaled(int damage, float scale) => (int)MathF.Round(damage * scale);

    /// <summary>カードを反映したプレイヤー(0番)と、動かないカカシ(1番〜)の戦い。</summary>
    private sealed class Battle
    {
        private static readonly LineMap Map = new(0f, 60f, 0f);
        private static readonly FighterSpec Dummy = FighterSpec.EnemyDefault with { MaxHp = 5000 };
        private readonly FighterSpec[] _specs;
        private readonly InputFrame[] _inputs;
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;
        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public WorldState World = new();

        public Battle(FighterSpec spec, params float[] distances)
        {
            Spec = spec;
            _specs = [spec, .. distances.Select(_ => Dummy)];
            Fighters =
            [
                FighterState.CreateGrounded(Map, 20f, spec) with { Mp = spec.MaxMp },
                .. distances.Select(d => FighterState.CreateGrounded(Map, 20f + d, Dummy, -1, FighterState.EnemyTeam)),
            ];
            _inputs = new InputFrame[Fighters.Length];
            Events = new FighterEvents[Fighters.Length];
        }

        public FighterSpec Spec { get; }

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState Enemy => ref Fighters[1];

        public int Damage => Dummy.MaxHp - Enemy.Hp;

        public ProjectileState[] Live => [.. Projectiles.Where(p => p.Active)];

        public Battle Hold(InputButtons buttons, int ticks = 1, InputButtons enemy = None)
        {
            for (var i = 0; i < ticks; i++)
            {
                _inputs[0] = new InputFrame(buttons);
                if (_inputs.Length > 1)
                {
                    _inputs[1] = new InputFrame(enemy);
                }

                CombatWorld.Step(Fighters, _inputs, _specs, Map, Events, ref World, Projectiles);
            }

            return this;
        }

        public Battle Until(Func<Battle, bool> condition, InputButtons buttons = None, int limit = 300)
        {
            for (var i = 0; i < limit && !condition(this); i++)
            {
                Hold(buttons);
            }

            Assert.True(condition(this), $"{limit}ティック以内に条件が成立しませんでした: {Player}");
            return this;
        }

        /// <summary>ボタンを1回押し、最初に当たるまで進める。</summary>
        public Battle Strike(InputButtons button) => Hold(button).Until(b => b.Damage > 0);
    }

    // ---- 1. カードの効果 ----

    [Fact]
    public void Catalog_HasFifteenCards_InIdOrder()
    {
        Assert.Equal(15, UpgradeCatalog.All.Count);
        Assert.Equal(Enum.GetValues<UpgradeId>().Skip(1), UpgradeCatalog.All.Select(c => c.Id));
        Assert.All(UpgradeCatalog.All, c => Assert.Same(c, UpgradeCatalog.Get(c.Id)));
        Assert.Equal(9, UpgradeCatalog.All.Count(c => c.Weapon is null));
        Assert.All(Enum.GetValues<WeaponKind>(), w => Assert.Equal(2, UpgradeCatalog.All.Count(c => c.Weapon == w)));
    }

    [Fact]
    public void NoCards_KeepsSpecUntouched_AndBuildCannotBeAppliedTwice()
    {
        Assert.Equal(BuildModifiers.None, BuildModifiers.Create(default, default));
        Assert.Same(FighterSpec.Default, Build(WeaponKind.Greatsword));
        var built = Build(WeaponKind.Greatsword, UpgradeId.PowerCrest);
        Assert.Throws<InvalidOperationException>(() => built.ApplyBuild(BuildModifiers.None));
    }

    [Fact]
    public void StackCounts_StopAtLimit_AndAccumulate()
    {
        var counts = Cards(UpgradeId.PowerCrest, UpgradeId.PowerCrest, UpgradeId.DeepMeditation, UpgradeId.DeepMeditation);
        Assert.Equal((2, 1, 0, 3), (counts[UpgradeId.PowerCrest], counts[UpgradeId.DeepMeditation], counts[UpgradeId.TwinFire], counts.Total));
        Assert.Equal(1.4f, BuildModifiers.Create(counts, default).DamageMultiplier, 4);
    }

    [Fact]
    public void PowerCrest_RaisesDamage()
    {
        Assert.Equal(10, new Battle(Build(WeaponKind.Greatsword), 1f).Strike(AttackZ).Damage);
        Assert.Equal(12, new Battle(Build(WeaponKind.Greatsword, UpgradeId.PowerCrest), 1f).Strike(AttackZ).Damage);
    }

    [Fact]
    public void ManaSpring_RaisesRegenAndGain()
    {
        var b = new Battle(Build(WeaponKind.Greatsword, UpgradeId.ManaSpring), 1f);
        b.Player.Mp = 0f;
        b.Hold(None, 60);
        Assert.Equal(2.7f, b.Player.Mp, 2);

        b.Player.Mp = 0f;
        var ticks = b.Player.Tick;
        b.Strike(AttackZ);
        Assert.Equal((4f * 1.25f) + (2.7f * (b.Player.Tick - ticks) / 60f), b.Player.Mp, 2);
    }

    [Fact]
    public void GaleFeather_RaisesSpeed_AndShortensCooldown()
    {
        var spec = Build(WeaponKind.Greatsword, UpgradeId.GaleFeather);
        var b = new Battle(spec).Hold(Right, 5);
        Assert.Equal(4.5f * 1.12f, b.Player.VelS, 3);
        b.Hold(Right | Dash, 2);
        Assert.Equal(8.5f * 1.12f, b.Player.VelS, 3);

        b = new Battle(spec).Hold(Skill1);
        Assert.Equal(204, b.Player.SkillCd0);
    }

    [Fact]
    public void GuardCrystal_RaisesMaxHp_AndReducesDamageTaken()
    {
        var spec = Build(WeaponKind.Greatsword, UpgradeId.GuardCrystal);
        Assert.Equal(1060, spec.MaxHp);
        var b = new Battle(spec, 1f).Hold(None, 1, AttackX).Until(x => x.Player.Hp < 1060);
        Assert.Equal(Scaled(28, 0.85f), 1060 - b.Player.Hp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArmorBreaker_OnlyBoostsAgainstSuperArmor(bool armored)
    {
        var b = new Battle(Build(WeaponKind.Greatsword, UpgradeId.ArmorBreaker), 1f);
        b.Enemy.SuperArmorTimer = armored ? 100 : 0;
        Assert.Equal(armored ? 15 : 10, b.Strike(AttackZ).Damage);
    }

    [Theory]
    [InlineData(8, 10)]
    [InlineData(9, 14)]
    [InlineData(20, 14)]
    public void ComboMastery_BoostsFromTenthHit(int previousCombo, int expected)
    {
        var b = new Battle(Build(WeaponKind.Greatsword, UpgradeId.ComboMastery), 1f);
        (b.Player.ComboCount, b.Player.ComboTimer) = (previousCombo, 90);
        Assert.Equal(expected, b.Strike(AttackZ).Damage);
    }

    [Theory]
    [InlineData(WeaponKind.Greatsword)]
    [InlineData(WeaponKind.Bow)]
    public void VampiricEdge_HealsOnKill_WithMeleeAndProjectile(WeaponKind weapon)
    {
        var b = new Battle(Build(weapon, UpgradeId.VampiricEdge), 1f);
        (b.Player.Hp, b.Enemy.Hp) = (500, 1);
        b.Hold(AttackX).Until(x => x.Enemy.IsDefeated);
        Assert.Equal(525, b.Player.Hp);
        b.Hold(None, 60);
        Assert.Equal(525, b.Player.Hp);
    }

    [Theory]
    [InlineData(13, 500)]
    [InlineData(14, 510)]
    [InlineData(29, 510)]
    public void VampiricEdge_HealsEveryFifteenCombo(int previousCombo, int expected)
    {
        var b = new Battle(Build(WeaponKind.Greatsword, UpgradeId.VampiricEdge), 1f);
        (b.Player.Hp, b.Player.ComboCount, b.Player.ComboTimer) = (500, previousCombo, 90);
        Assert.Equal(expected, b.Strike(AttackZ).Player.Hp);

        // 最大HPは超えない。
        b = new Battle(b.Spec, 1f);
        (b.Player.ComboCount, b.Player.ComboTimer) = (14, 90);
        Assert.Equal(b.Spec.MaxHp, b.Strike(AttackZ).Player.Hp);
    }

    [Fact]
    public void VampiricEdge_DoesNotReviveTradedAttacker()
    {
        var b = new Battle(Build(WeaponKind.Greatsword, UpgradeId.VampiricEdge), 1f);
        (b.Player.Hp, b.Enemy.Hp) = (1, 1);

        // 敵の前斬りは12F目、Z1 は6F目に判定が出る。同じティックに当て合わせる。
        b.Hold(None, 6, AttackZ).Hold(AttackZ).Until(x => x.Enemy.IsDefeated);
        Assert.Equal((true, 0), (b.Player.IsDefeated, b.Player.Hp));
    }

    [Theory]
    [InlineData(WeaponKind.Greatsword, 1)]
    [InlineData(WeaponKind.Bow, 2)]
    public void SkyWalker_AddsAirJump(WeaponKind weapon, int expectedJumps)
    {
        var b = new Battle(Build(weapon, UpgradeId.SkyWalker)).Hold(Jump).Hold(None, 8);
        for (var i = 1; i <= expectedJumps; i++)
        {
            b.Hold(Jump);
            Assert.Equal(i, b.Player.AirJumpsUsed);
            Assert.True(b.Player.VelY > 10f);
            b.Hold(None, 8);
        }

        b.Hold(Jump);
        Assert.Equal(expectedJumps, b.Player.AirJumpsUsed);
    }

    [Fact]
    public void SkyWalker_BoostsOnlyAirAttacks_IncludingShotsFiredInAir()
    {
        var sword = Build(WeaponKind.Greatsword, UpgradeId.SkyWalker);
        Assert.Equal(10, new Battle(sword, 1f).Strike(AttackZ).Damage);
        Assert.Equal(Scaled(11, 1.25f), new Battle(sword, 0.9f).Hold(Jump).Strike(AttackZ).Damage);

        var bow = Build(WeaponKind.Bow, UpgradeId.SkyWalker);
        Assert.Equal(14, new Battle(bow, 2f).Strike(AttackX).Damage);
        Assert.Equal(Scaled(17, 1.25f), new Battle(bow, 2.5f).Hold(Jump).Strike(AttackX).Damage);
    }

    [Fact]
    public void Overdrive_BoostsOnlySkills_AndShortensCooldown()
    {
        var spec = Build(WeaponKind.Greatsword, UpgradeId.Overdrive);
        Assert.Equal(10, new Battle(spec, 1f).Strike(AttackZ).Damage);
        var b = new Battle(spec, 1.5f).Hold(Skill1);
        Assert.Equal(168, b.Player.SkillCd0);
        Assert.Equal(Scaled(35, 1.3f), b.Until(x => x.Damage > 0).Damage);
    }

    [Fact]
    public void CooldownCards_KeepSkillLoadout()
    {
        var spec = FighterSpec.Default with { Skills = SkillLoadout.Default.WithSlot(0, 7).ApplyTo(SkillTable.Default) };
        var built = spec.ApplyBuild(BuildModifiers.Create(Cards(UpgradeId.Overdrive), default));
        Assert.Equal((MoveId.SkillArmageddonBlade, 0, 504), (built.Skills[0]!.MoveId, built.Skills[0]!.Slot, built.Skills[0]!.CooldownTicks));
    }

    [Fact]
    public void IronGreatsword_GivesSuperArmorToGroundHeavies_AndBoostsAllHeavies()
    {
        var spec = Build(WeaponKind.Greatsword, UpgradeId.IronGreatsword);
        foreach (var id in (MoveId[])[MoveId.X1, MoveId.X2, MoveId.X3, MoveId.DashX])
        {
            var move = spec.Moves[id];
            Assert.True(move.HasSuperArmorAt(1) && move.HasSuperArmorAt(move.TotalTicks));
            Assert.Equal(1.25f, move.DamageMultiplier);
        }

        Assert.False(spec.Moves[MoveId.JumpX].HasSuperArmorAt(10));
        Assert.Equal(1.25f, spec.Moves[MoveId.JumpX].DamageMultiplier);
        Assert.Same(Moves[MoveId.Z1], spec.Moves[MoveId.Z1]);
        Assert.Equal(Scaled(22, 1.25f), new Battle(spec, 1.2f).Strike(AttackX).Damage);

        // 敵の攻撃を受けても、強攻撃を止められずに当て返せる。素の状態では止められる。
        Assert.Equal((MoveId.X1, true), Trade(spec));
        Assert.Equal((MoveId.None, false), Trade(FighterSpec.Default));

        static (MoveId, bool) Trade(FighterSpec spec)
        {
            var b = new Battle(spec, 1.2f).Hold(None, 5, AttackZ).Hold(AttackX).Until(x => x.Player.Hp < 1000);
            var move = b.Player.ActiveMove;
            b.Hold(None, 25);
            return (move, b.Damage > 0);
        }
    }

    [Fact]
    public void WideSlash_WidensAndBoostsTargets()
    {
        var spec = Build(WeaponKind.Greatsword, UpgradeId.WideSlash);
        foreach (var id in (MoveId[])[MoveId.Z4, MoveId.X3, .. SkillTable.Default.Pool.Select(s => s.MoveId)])
        {
            Assert.Equal(1.3f, spec.Moves[id].DamageMultiplier);
            Assert.Equal(Moves[id].Hitbox.Width * 1.3f, spec.Moves[id].Hitbox.Width, 4);
        }

        Assert.Equal(4.6f * 1.3f, spec.Moves[MoveId.SkillGrandCross].SecondHitbox!.Value.Width, 4);
        Assert.Equal(0.75f * 1.3f, spec.Moves[MoveId.SkillTripleGeyser].Projectile!.HalfWidth, 4);
        Assert.Same(Moves[MoveId.X1], spec.Moves[MoveId.X1]);

        // メガスラッシュは前方 3.9m → 約5.1m まで届く。
        var loadout = SkillLoadout.Default.WithSlot(0, 4);
        Assert.Equal(0, Swing(FighterSpec.Default with { Skills = loadout.ApplyTo(SkillTable.Default) }));
        Assert.Equal(Scaled(85, 1.3f), Swing(spec with { Skills = loadout.ApplyTo(spec.Skills) }));

        static int Swing(FighterSpec spec) => new Battle(spec, 5.4f).Hold(Skill1).Hold(None, 60).Damage;
    }

    [Fact]
    public void TripleShot_FiresThreeArrowsAtOnce_TenDegreesApart()
    {
        var spec = Build(WeaponKind.Bow, UpgradeId.TripleShot);
        var b = new Battle(spec);
        var mp = b.Player.Mp;
        b.Hold(AttackX).Until(x => x.Live.Length > 0);
        Assert.Equal(3, b.Live.Length);
        Assert.Equal([-10f, 0f, 10f], b.Live.Select(p => MathF.Round(MathF.Atan2(p.VelY, p.VelS) * 180f / MathF.PI, 1)));
        Assert.InRange(b.Player.Mp, mp - 7.5f, mp - 7f);

        // 密着なら3本とも当たる。スキルの矢は増えない。
        b = new Battle(spec, 1f).Hold(AttackX).Hold(None, 30);
        Assert.Equal(14 * 3, b.Damage);
        Assert.Equal(1, spec.Moves[MoveId.BowSkillRailStinger].Projectile!.Count);
    }

    [Fact]
    public void PiercingPrecision_PiercesExtendsRange_AndChargesTwiceAsFast()
    {
        var spec = Build(WeaponKind.Bow, UpgradeId.PiercingPrecision);
        Assert.All(
            Enum.GetValues<MoveId>().Where(id => id.ToString().StartsWith("Bow", StringComparison.Ordinal) && Moves[id].Projectile is not null),
            id => Assert.True(spec.Moves[id].Projectile!.Piercing));

        var (range, extended) = (MaxRange(FighterSpec.ForWeapon(WeaponKind.Bow)), MaxRange(spec));
        Assert.InRange(extended - range, 4f, 4.5f);

        var b = new Battle(spec, 1.5f, 3f).Hold(AttackX).Hold(None, 40);
        Assert.Equal([4986, 4986], b.Fighters.Skip(1).Select(f => f.Hp));

        var (normal, fast) = (FullChargeTicks(FighterSpec.ForWeapon(WeaponKind.Bow)), FullChargeTicks(spec));
        Assert.InRange(fast, (normal / 2) - 1, (normal / 2) + 1);

        static float MaxRange(FighterSpec spec)
        {
            var b = new Battle(spec).Hold(AttackX).Until(x => x.Live.Length > 0);
            var start = b.Live[0].S;
            b.Until(x => x.Live.Length == 0);
            return b.Projectiles[0].S - start;
        }

        static int FullChargeTicks(FighterSpec spec)
        {
            var b = new Battle(spec).Until(x => x.Live.Length > 0, Skill1);
            return b.Player.Tick;
        }
    }

    [Fact]
    public void TwinFire_FiresTwice_AndExtendsRange()
    {
        var spec = Build(WeaponKind.Staff, UpgradeId.TwinFire);
        var b = new Battle(spec).Hold(AttackX).Until(x => x.Live.Length == 1);
        b.Until(x => x.Live.Length == 2, limit: 5).Hold(None, 10);
        Assert.Equal(2, b.Live.Length);
        Assert.Equal(17 * 2, new Battle(spec, 2f).Hold(AttackX).Hold(None, 40).Damage);

        foreach (var id in (MoveId[])[MoveId.StaffX1, MoveId.StaffX2, MoveId.StaffX3, MoveId.StaffDashX, MoveId.StaffJumpX, MoveId.StaffDashJumpX1])
        {
            var (before, after) = (Moves[id].Projectile!, spec.Moves[id].Projectile!);
            Assert.Equal(2, after.Count);
            Assert.InRange((after.LifeTicks - before.LifeTicks) * before.VelS / 60f, 3f, 3.5f);

            // 最速で派生しても、2発目は必ず出る。
            Assert.True(spec.Moves[id].ComboCancelStartTick == 0 || after.LastSpawnTick < spec.Moves[id].ComboCancelStartTick);
        }

        Assert.Equal(1, spec.Moves[MoveId.StaffSkillGigaFlare].Projectile!.Count);
    }

    [Fact]
    public void DeepMeditation_StartsInFortyTwoTicks_WithFiveTimesRegen()
    {
        var b = new Battle(Build(WeaponKind.Staff, UpgradeId.DeepMeditation)).Hold(None, 41);
        Assert.False(b.Player.IsMeditating);
        Assert.True(b.Hold(None).Player.IsMeditating);
        b.Player.Mp = 0f;
        b.Hold(None, 60);
        Assert.Equal(1.5f * 5f, b.Player.Mp, 2);
        Assert.False(b.Hold(Right).Player.IsMeditating);
    }

    [Fact]
    public void DeepMeditation_BoostsDamage_ForThreeSecondsAfterTeleport()
    {
        var spec = Build(WeaponKind.Staff, UpgradeId.DeepMeditation);
        var b = new Battle(spec, 6f).Hold(Skill1);
        Assert.Equal(180, b.Player.TeleportBuffTimer);
        b.Hold(None, 20);
        Assert.Equal(Scaled(7, 1.4f), b.Strike(AttackZ).Damage);

        // 180F で切れ、元のダメージに戻る。
        b = new Battle(spec, 6f).Hold(Skill1).Hold(None, 179);
        Assert.Equal(1, b.Player.TeleportBuffTimer);
        b.Hold(None);
        Assert.Equal((0, 7), (b.Player.TeleportBuffTimer, b.Strike(AttackZ).Damage));
        Assert.Equal(0, new Battle(FighterSpec.ForWeapon(WeaponKind.Staff)).Hold(Skill1).Player.TeleportBuffTimer);
    }

    // ---- 2. 抽選 ----

    [Fact]
    public void RollDraft_IsDeterministic_Distinct_AndFitsWeapon()
    {
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            var seen = new HashSet<UpgradeId>();
            for (var seed = 0u; seed < 500; seed++)
            {
                var cards = Roll(seed, weapon, default);
                Assert.Equal(cards, Roll(seed, weapon, default));
                Assert.Equal(3, cards.Distinct().Count());
                Assert.All(cards, id => Assert.True(UpgradeCatalog.Get(id).Weapon is null || UpgradeCatalog.Get(id).Weapon == weapon));
                seen.UnionWith(cards);
            }

            Assert.Equal(11, seen.Count);
        }
    }

    [Fact]
    public void RollDraft_SkipsMaxedCards_AndLeavesEmptySlotsWhenExhausted()
    {
        var owned = Cards(UpgradeId.Overdrive, UpgradeId.WideSlash);
        for (var seed = 0u; seed < 300; seed++)
        {
            Assert.DoesNotContain(Roll(seed, WeaponKind.Greatsword, owned), id => id is UpgradeId.Overdrive or UpgradeId.WideSlash);
        }

        var all = UpgradeCatalog.All.SelectMany(c => Enumerable.Repeat(c.Id, c.MaxStacks)).Where(id => id != UpgradeId.PowerCrest);
        Assert.Equal([UpgradeId.PowerCrest, UpgradeId.None, UpgradeId.None], Roll(1, WeaponKind.Bow, Cards([.. all])));
    }

    private static UpgradeId[] Roll(uint seed, WeaponKind weapon, UpgradeStackCounts owned)
    {
        UpgradeCatalog.RollDraft(seed, weapon, owned, out var c0, out var c1, out var c2);
        return [c0, c1, c2];
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    public void Reroll_ConsumesLimitedUses(int level, int uses)
    {
        var r = new Run(new RunRules(StageMap, FighterSpec.Default, new MetaUpgrades { RerollLevel = level }));
        Assert.False(RunSim.RerollDraft(r.Rules, r.State));
        r.ReachDraft();
        var draws = new HashSet<(UpgradeId, UpgradeId, UpgradeId)> { r.Draft };
        for (var i = 1; i <= uses; i++)
        {
            Assert.True(RunSim.RerollDraft(r.Rules, r.State));
            Assert.Equal((uses - i, i), (r.State.Run.RerollsLeft, r.State.Run.RerollsUsed));
            draws.Add(r.Draft);
        }

        Assert.True(draws.Count > 1);
        var last = r.State.Run;
        Assert.False(RunSim.RerollDraft(r.Rules, r.State));
        Assert.Equal(last, r.State.Run);
    }

    // ---- 3. ラン ----

    private sealed class Run
    {
        public readonly RunRules Rules;
        public readonly RunSnapshot State = new();
        public readonly FighterEvents[] Events = new FighterEvents[RunRules.FighterCount];

        public Run(RunRules rules, uint seed = 1)
        {
            Rules = rules;
            RunSim.Start(rules, seed, State);
        }

        public ref FighterState Player => ref State.Fighters[RunRules.Player];

        public (UpgradeId, UpgradeId, UpgradeId) Draft => (State.Run.Draft0, State.Run.Draft1, State.Run.Draft2);

        public Run Step(InputButtons buttons = None, int ticks = 1, bool ai = false)
        {
            for (var i = 0; i < ticks; i++)
            {
                RunSim.Step(Rules, State, new InputFrame(buttons), Events, ai);
            }

            return this;
        }

        /// <summary>残りの敵をその場に倒し、ステージを突破させる。</summary>
        public Run ClearFloor()
        {
            foreach (ref var enemy in State.Fighters.AsSpan(RunRules.FirstMinion))
            {
                if (!enemy.IsDefeated)
                {
                    (enemy.Hp, enemy.Locomotion, enemy.DownTimer) = (0, Loco.Down, 1);
                }
            }

            return Step();
        }

        /// <summary>1-8 を突破し、カードの選択まで進める。</summary>
        public Run ReachDraft()
        {
            Assert.True(RunSim.DebugJumpToStage(Rules, State, 1, 8));
            Step(None, DungeonRules.BossIntroTicks).ClearFloor().Step(None, RunRules.WipeoutTicks);
            Assert.True(State.Run.IsAwaitingDraft);
            return this;
        }
    }

    [Fact]
    public void Draft_PausesRun_AndAppliesCardOnce()
    {
        var r = new Run(new RunRules(StageMap, FighterSpec.Default));
        r.Player.Hp = 400;
        r.ReachDraft();
        Assert.Equal(400, r.Player.Hp);
        var paused = r.State.ComputeChecksum();
        r.Step(Right | AttackZ, 30, ai: true);
        Assert.Equal(paused, r.State.ComputeChecksum());
        Assert.False(RunSim.ChooseDraft(r.Rules, r.State, 3));

        (r.State.Run.Draft1, r.State.Run.DraftSkill1) = (UpgradeId.GuardCrystal, 0);
        Assert.True(RunSim.ChooseDraft(r.Rules, r.State, 1));
        Assert.Equal((RunPhase.Combat, 2, 1), (r.State.Run.Phase, r.State.Run.Chapter, r.State.Run.Stage));
        Assert.Equal((460, 1060), (r.Player.Hp, r.Rules.GetSpecs(r.State.Run)[0].MaxHp));
        Assert.False(RunSim.ChooseDraft(r.Rules, r.State, 0));
    }

    [Fact]
    public void PlayerDefeat_EndsRun_EvenWhenLastEnemyFallsTogether()
    {
        var r = new Run(new RunRules(StageMap, FighterSpec.Default));
        (r.Player.Hp, r.Player.Locomotion, r.Player.DownTimer) = (0, Loco.Down, 100);
        r.ClearFloor();
        Assert.Equal(RunPhase.GameOver, r.State.Run.Phase);
        r.Step(AttackZ, 200);
        Assert.True(r.Player.IsDefeated);
        Assert.False(RunSim.GetResult(r.Rules, r.State.Run).Cleared);
    }

    [Fact]
    public void Elite_AttacksMoreOften()
    {
        Assert.True(CountAttacks(elite: true) > CountAttacks(elite: false));

        static int CountAttacks(bool elite)
        {
            var enemy = FighterState.CreateGrounded(StageMap, 21f, FighterSpec.EnemyDefault, -1, FighterState.EnemyTeam);
            var target = FighterState.CreateGrounded(StageMap, 20f);
            var ai = EnemyAiState.Create(0);
            var count = 0;
            for (var i = 0; i < 1200; i++)
            {
                count += (EnemyAi.DecideInput(enemy, target, new WorldState(), ref ai, elite).Buttons & (AttackZ | AttackX)) != 0 ? 1 : 0;
            }

            return count;
        }
    }

    /// <summary>最も近い敵へ寄って、攻撃とスキルを振り続ける操作。</summary>
    private static InputFrame Bot(RunRules rules, RunSnapshot state)
    {
        ref readonly var player = ref state.Fighters[RunRules.Player];
        var (nearest, distance) = (-1, float.MaxValue);
        for (var i = RunRules.FirstMinion; i < state.Fighters.Length; i++)
        {
            if (!state.Fighters[i].IsDefeated && MathF.Abs(state.Fighters[i].S - player.S) is var d && d < distance)
            {
                (nearest, distance) = (i, d);
            }
        }

        if (nearest < 0)
        {
            return InputFrame.Empty;
        }

        var tick = player.Tick;
        var toward = state.Fighters[nearest].S > player.S ? Right : Left;
        if (ChangeRoute(rules.GetActiveMap(state.Run), player, state.Fighters[nearest], toward) is { } route)
        {
            return new InputFrame(route);
        }

        if (distance > 1.6f)
        {
            return new InputFrame(toward);
        }

        if (state.Fighters[nearest].Y > player.Y + 1f)
        {
            return new InputFrame(tick % 40 < 2 ? Jump : tick % 6 == 0 ? AttackZ : None);
        }

        var facing = player.Facing == (toward == Right ? 1 : -1) ? None : toward;
        return new InputFrame(facing | (tick % 6 != 0 ? None : tick % 240 == 0 ? Skill1 : tick % 48 < 24 ? AttackZ : AttackX));
    }

    /// <summary>道中分岐で相手が別の道にいるとき、入口へ戻って同じ道へ入り直す操作。同じ道で戦えるなら null。</summary>
    private static InputButtons? ChangeRoute(LineMap map, in FighterState player, in FighterState enemy, InputButtons toward)
    {
        if (!map.IsDepthSeparated(enemy.S) || map.MidSplit is not { } split)
        {
            return null;
        }

        if (map.IsDepthSeparated(player.S))
        {
            return player.DepthLane == enemy.DepthLane ? null : Left;
        }

        if (!split.ContainsS(player.S))
        {
            return toward;
        }

        // 奥へは合流部で地面からデッキへ跳び乗り、手前へは合流部のデッキから↓で降りる。
        if ((player.DepthLane != 0) == (enemy.DepthLane != 0))
        {
            return player.DepthLane == 0 || player.Grounded ? toward : None;
        }

        var change = enemy.DepthLane != 0 ? Jump : Down;
        return player.Grounded && (player.PrevButtons & change) == 0 ? change : None;
    }

    /// <summary>決着するまで自動で戦う。</summary>
    private static void PlayToEnd(RunRules rules, RunSnapshot state, FighterEvents[] events, int limit = 400000)
    {
        for (var i = 0; i < limit && !state.Run.IsFinished; i++)
        {
            if (state.Run.IsAwaitingDraft)
            {
                // 残りのカードが少なく、その位置が空いていれば先頭を取る。
                _ = RunSim.ChooseDraft(rules, state, (int)(state.Run.Seed % 3)) || RunSim.ChooseDraft(rules, state, 0);
            }

            RunSim.ChooseRoute(rules, state, Math.Min((int)(state.Run.Seed % 2), state.Run.RouteCount - 1));
            RunSim.CompleteSpecialNode(rules, state);

            RunSim.Step(rules, state, Bot(rules, state), events);
        }
    }

    public static TheoryData<WeaponKind> Weapons => [.. Enum.GetValues<WeaponKind>()];

    private static RunRules CreateToughRules(WeaponKind weapon) =>
        new(StageMap, FighterSpec.ForWeapon(weapon) with { MaxHp = 200000 }, new MetaUpgrades { AttackLevel = 5 });

    [Theory]
    [MemberData(nameof(Weapons))]
    public void RealCombat_ClearsWholeRun_Deterministically(WeaponKind weapon)
    {
        // 性能の表も含めて別々に作り、同じ種から同じ結果になることを確かめる。
        var (a, b) = (new Run(CreateToughRules(weapon), 7), new Run(CreateToughRules(weapon), 7));
        PlayToEnd(a.Rules, a.State, a.Events);
        PlayToEnd(b.Rules, b.State, b.Events);
        Assert.Equal((RunPhase.StageClear, true), (a.State.Run.Phase, a.State.Run.IsAreaBoss));
        Assert.True(a.State.Run.Cards.Total > RunRules.ChapterCount * 2);
        Assert.True(a.State.Run is { MaxCombo: > 3, DamageTaken: > 0 });
        AssertSame(a.State, b.State);
    }

    [Theory]
    [MemberData(nameof(Weapons))]
    public void Rollback_AcrossDrafts_ReplaysToSameState(WeaponKind weapon)
    {
        var run = new Run(CreateToughRules(weapon), 11);
        var saved = new RunSnapshot();
        run.Step(None, 60, ai: true);
        saved.CopyFrom(run.State);
        PlayToEnd(run.Rules, run.State, run.Events);
        var end = new RunSnapshot();
        end.CopyFrom(run.State);

        // カードを何枚も取った後から、1枚もない時点まで戻す。
        run.State.CopyFrom(saved);
        AssertSame(saved, run.State);
        Assert.Equal(0, run.State.Run.Cards.Total);
        PlayToEnd(run.Rules, run.State, run.Events);
        AssertSame(end, run.State);
    }

    [Fact]
    public void Step_DoesNotAllocate()
    {
        var run = new Run(CreateToughRules(WeaponKind.Staff), 3);
        var saved = new RunSnapshot();
        saved.CopyFrom(run.State);

        // カードごとの性能の表は初めて使うときだけ作られるので、一度通しておく。
        PlayToEnd(run.Rules, run.State, run.Events);
        run.State.CopyFrom(saved);
        var before = GC.GetAllocatedBytesForCurrentThread();
        PlayToEnd(run.Rules, run.State, run.Events);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(RunPhase.StageClear, run.State.Run.Phase);
    }

    [Fact]
    public void Checksum_CoversEveryRunField()
    {
        var baseline = new RunSnapshot().ComputeChecksum();
        foreach (var field in typeof(RunState).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            object boxed = new RunState();
            field.SetValue(boxed, field.FieldType switch
            {
                var t when t.IsEnum => Enum.ToObject(t, 1),
                var t when t == typeof(int) => 1,
                var t when t == typeof(uint) => 1u,
                var t when t == typeof(ulong) => 1ul,
                var t when t == typeof(byte) => (byte)1,
                var t when t == typeof(ushort) => (ushort)1,
                var t when t == typeof(float) => 1f,
                var t when t == typeof(bool) => true,
                var t when t == typeof(UpgradeStackCounts) => Cards(UpgradeId.DeepMeditation),
                var t when t == typeof(RunSkillSlots) => default(RunSkillSlots).With(3, 0),
                var t => throw new NotSupportedException(t.Name),
            });
            Assert.True(new RunSnapshot { Run = (RunState)boxed }.ComputeChecksum() != baseline, field.Name);
        }
    }

    private static void AssertSame(RunSnapshot expected, RunSnapshot actual)
    {
        Assert.Equal(expected.Run, actual.Run);
        Assert.Equal(expected.Fighters, actual.Fighters);
        Assert.Equal(expected.Projectiles, actual.Projectiles);
        Assert.Equal(expected.MinionAi, actual.MinionAi);
        Assert.Equal(expected.Hazards, actual.Hazards);
        Assert.Equal(expected.Gimmick, actual.Gimmick);
        Assert.Equal(expected.BossAi, actual.BossAi);
        Assert.Equal(expected.World, actual.World);
        Assert.Equal(expected.ComputeChecksum(), actual.ComputeChecksum());
    }

    // ---- 4. メタ成長 ----

    [Fact]
    public void MetaUpgrades_AreReflectedAtRunStart()
    {
        var meta = new MetaUpgrades { HpLevel = 5, AttackLevel = 5, MpLevel = 5, RerollLevel = 2 };
        var r = new Run(new RunRules(StageMap, FighterSpec.Default, meta));
        Assert.Equal((1100, 200f, 3), (r.Player.Hp, r.Player.Mp, r.State.Run.RerollsLeft));
        Assert.Equal(1.25f, r.Rules.GetSpecs(r.State.Run)[0].Build.DamageMultiplier);
    }

    [Fact]
    public void Reward_LevelsUp_AcrossMultipleLevels_AndRecordsStats()
    {
        var result = new RunResult
        {
            Weapon = WeaponKind.Greatsword, Cleared = true, FloorReached = 4, EnemiesDefeated = 9, MaxCombo = 20, ElapsedTicks = 9000, Rank = DungeonRank.A,
        };
        var reward = MetaRules.ResolveRunReward(new MetaProgress(), result);
        Assert.Equal((342, 24 + 18 + 4 + 30 + 10), (reward.ExpGained, reward.ShardsGained));

        // Lv1→2 に 100、Lv2→3 に 150 を使い、92 が残る。
        Assert.Equal((2, 3, 92), (reward.LevelsGained, reward.After.Level, reward.After.Exp));
        Assert.Equal((86, 1, 1, 9000, 20, 4), (
            reward.After.Shards, reward.After.TotalRuns, reward.After.ClearCount, reward.After.BestClearTicks, reward.After.BestCombo, reward.After.BestFloor));

        var slower = MetaRules.ResolveRunReward(reward.After, result with { ElapsedTicks = 12000 });
        Assert.Equal((9000, 2), (slower.After.BestClearTicks, slower.After.ClearCount));
        Assert.Equal(0u, slower.NewUnlocks.Bits & reward.NewUnlocks.Bits);
    }

    [Fact]
    public void Reward_IsGivenOnDefeat_WithoutClearBonus()
    {
        var reward = MetaRules.ResolveRunReward(new MetaProgress(), new RunResult { FloorReached = 1, EnemiesDefeated = 1, MaxCombo = 5 });
        Assert.Equal((38, 9, 0), (reward.ExpGained, reward.ShardsGained, reward.LevelsGained));
        Assert.Equal((0u, 0, 0), (reward.NewUnlocks.Bits, reward.After.ClearCount, reward.After.BestClearTicks));
    }

    [Fact]
    public void Reward_StopsAtMaxLevel()
    {
        var after = MetaRules.ResolveRunReward(
            new MetaProgress { Level = MetaRules.MaxLevel - 1, Exp = 2490 }, new RunResult { FloorReached = 4 }).After;
        Assert.Equal((MetaRules.MaxLevel, 0), (after.Level, after.Exp));
    }

    public static TheoryData<UnlockId, RunResult, RunResult> Achievements()
    {
        var clear = new RunResult { Cleared = true, FloorReached = 4, Rank = DungeonRank.B };
        return new()
        {
            { UnlockId.HatCrown, clear, clear with { Cleared = false } },
            { UnlockId.HatWitch, new() { Weapon = WeaponKind.Staff, FloorReached = 3 }, new() { Weapon = WeaponKind.Bow, FloorReached = 3 } },
            { UnlockId.HatHalo, new() { FloorReached = 1, MaxCombo = 25 }, new() { FloorReached = 1, MaxCombo = 24 } },
            { UnlockId.OutfitMageCloak, clear with { Rank = DungeonRank.S }, clear with { Rank = DungeonRank.A } },
            { UnlockId.WeaponSkinCrystal, new() { FloorReached = 2 }, new() { FloorReached = 1 } },
            { UnlockId.WeaponSkinFlame, clear with { Weapon = WeaponKind.Bow }, clear with { Weapon = WeaponKind.Staff } },
        };
    }

    [Theory]
    [MemberData(nameof(Achievements))]
    public void Achievement_UnlocksOnlyWhenConditionIsMet(UnlockId id, RunResult met, RunResult unmet)
    {
        Assert.True(MetaRules.ResolveRunReward(new MetaProgress(), met).NewUnlocks.Contains(id));
        Assert.False(MetaRules.ResolveRunReward(new MetaProgress(), unmet).After.Unlocks.Contains(id));
    }

    [Fact]
    public void GoldSkin_UnlocksOnReachingLevelFive()
    {
        var run = new RunResult { FloorReached = 1 };
        Assert.False(MetaRules.ResolveRunReward(new MetaProgress { Level = 4, Exp = 229 }, run).NewUnlocks.Contains(UnlockId.WeaponSkinGold));
        Assert.True(MetaRules.ResolveRunReward(new MetaProgress { Level = 4, Exp = 230 }, run).NewUnlocks.Contains(UnlockId.WeaponSkinGold));
    }

    [Fact]
    public void BuyUpgrade_SpendsShards_UntilMaxLevel()
    {
        var meta = new MetaProgress { Shards = 29 };
        Assert.False(MetaRules.TryBuyUpgrade(ref meta, MetaUpgradeKind.Hp));
        Assert.Equal(29, meta.Shards);

        meta = new MetaProgress { Shards = 10000 };
        foreach (var kind in Enum.GetValues<MetaUpgradeKind>())
        {
            var max = kind == MetaUpgradeKind.Reroll ? 2 : 5;
            for (var level = 1; level <= max; level++)
            {
                Assert.True(MetaRules.TryBuyUpgrade(ref meta, kind));
                Assert.Equal(level, meta.Upgrades[kind]);
            }

            Assert.False(MetaRules.TryBuyUpgrade(ref meta, kind));
        }

        Assert.Equal(10000 - (450 * 3) - 300, meta.Shards);
    }

    [Theory]
    [InlineData(UnlockId.HatCrown, 120)]
    [InlineData(UnlockId.HatWitch, 100)]
    [InlineData(UnlockId.HatHalo, 100)]
    [InlineData(UnlockId.OutfitMageCloak, 150)]
    [InlineData(UnlockId.WeaponSkinCrystal, 60)]
    [InlineData(UnlockId.WeaponSkinFlame, 120)]
    [InlineData(UnlockId.WeaponSkinGold, 180)]
    public void BuyUnlock_SpendsShardsOnce(UnlockId id, int cost)
    {
        Assert.Equal(id, UnlockCatalog.Get(id).Id);
        var meta = new MetaProgress { Shards = cost - 1 };
        Assert.False(MetaRules.TryBuyUnlock(ref meta, id));
        meta = new MetaProgress { Shards = cost * 2 };
        Assert.True(MetaRules.TryBuyUnlock(ref meta, id));
        Assert.Equal((cost, true), (meta.Shards, meta.Unlocks.Contains(id)));
        Assert.False(MetaRules.TryBuyUnlock(ref meta, id));
        Assert.Equal(cost, meta.Shards);
    }

    [Fact]
    public void MetaProgress_SurvivesJsonRoundTrip()
    {
        var meta = new MetaProgress
        {
            Level = 7, Exp = 12, Shards = 34, Upgrades = new() { HpLevel = 2, RerollLevel = 1 }, Unlocks = default(UnlockSet).With(UnlockId.HatHalo), TotalRuns = 5,
        };
        Assert.Equal(meta, System.Text.Json.JsonSerializer.Deserialize<MetaProgress>(System.Text.Json.JsonSerializer.Serialize(meta)));
    }
}
