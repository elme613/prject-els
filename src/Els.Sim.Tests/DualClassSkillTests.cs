using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

/// <summary>転職によるスキルの進化。名前・説明・技の性質と、それが実際の戦闘で働くことを確かめる。</summary>
public class DualClassSkillTests
{
    private const WeaponKind Knight = WeaponKind.Greatsword;
    private const WeaponKind Mage = WeaponKind.Staff;
    private const WeaponKind Ranger = WeaponKind.Bow;
    private const float PlayerS = 30f;

    private static readonly LineMap Map = new(0f, 60f, 0f);

    /// <summary>途中で倒れないカカシ。</summary>
    private static readonly FighterSpec Dummy = FighterSpec.EnemyDefault with { MaxHp = 100000 };

    /// <summary>進化させたいスキルを枠1に入れたプレイヤー(0番)と、何もしない敵(1番以降)の戦闘。</summary>
    private sealed class Battle
    {
        public readonly FighterState[] Fighters;
        public readonly FighterSpec[] Specs;
        public readonly FighterEvents[] Events;
        public readonly ProjectileState[] Projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        public WorldState World;
        private readonly InputFrame[] _inputs;

        public Battle(MoveId skill, WeaponKind? secondary, params float[] enemyDistances)
            : this(CreateSpec(skill, secondary), enemyDistances)
        {
        }

        public Battle(FighterSpec spec, params float[] enemyDistances)
        {
            Fighters =
            [
                FighterState.CreateGrounded(Map, PlayerS, spec) with { Mp = spec.MaxMp },
                .. enemyDistances.Select(d => FighterState.CreateGrounded(Map, PlayerS + d, Dummy, -1, FighterState.EnemyTeam)),
            ];
            Specs = [spec, .. enemyDistances.Select(_ => Dummy)];
            Events = new FighterEvents[Fighters.Length];
            _inputs = new InputFrame[Fighters.Length];
        }

        public ref FighterState Player => ref Fighters[0];

        public MoveDef Move => Specs[0].Moves[Player.ActiveMove];

        public IEnumerable<ProjectileState> Live => Projectiles.Where(p => p.Active);

        public int Damage(int enemy) => Dummy.MaxHp - Fighters[enemy].Hp;

        public Battle Hold(InputButtons player, int ticks = 1, InputButtons enemy = None)
        {
            for (var i = 0; i < ticks; i++)
            {
                Array.Fill(_inputs, new InputFrame(enemy));
                _inputs[0] = new InputFrame(player);
                CombatWorld.Step(Fighters, _inputs, Specs, Map, Events, ref World, Projectiles);
            }

            return this;
        }

        public Battle Until(Func<Battle, bool> condition, int limit = 400)
        {
            for (var i = 0; i < limit; i++)
            {
                if (condition(this))
                {
                    return this;
                }

                Hold(None);
            }

            throw new Xunit.Sdk.XunitException($"{limit}ティック以内に条件が成立しませんでした: {Player}");
        }

        /// <summary>技と弾がすべて終わるまで進め、敵1人ずつの被弾回数を数える。</summary>
        public int[] CountHits(int limit = 400)
        {
            var hits = new int[Fighters.Length];
            for (var i = 0; i < limit && (Player.ActiveMove != MoveId.None || Live.Any()); i++)
            {
                var before = Array.ConvertAll(Fighters, f => f.Hp);
                Hold(None);
                for (var t = 1; t < hits.Length; t++)
                {
                    hits[t] += Fighters[t].Hp < before[t] ? 1 : 0;
                }
            }

            return hits;
        }

        /// <summary>このティックまでに出た弾を、発射された順に重複なく集める。</summary>
        public List<ProjectileState> CollectShots(int limit = 300)
        {
            var shots = new List<ProjectileState>();
            for (var i = 0; i < limit && Player.ActiveMove != MoveId.None; i++)
            {
                Hold(None);
                foreach (var shot in Live.Where(p => !shots.Any(s => s.IsSameShot(p))).OrderBy(p => p.ShotIndex).ToArray())
                {
                    shots.Add(shot);
                }
            }

            return shots;
        }
    }

    private static WeaponKind WeaponOf(MoveId skill) =>
        Enum.GetValues<WeaponKind>().First(w => SkillTable.ForWeapon(w).Pool.Any(s => s.MoveId == skill));

    /// <summary>枠1に <paramref name="skill"/> を入れた性能。職業の倍率は掛けず、スキルの進化だけを反映する。</summary>
    private static FighterSpec CreateSpec(MoveId skill, WeaponKind? secondary)
    {
        var weapon = WeaponOf(skill);
        var table = SkillTable.ForWeapon(weapon);
        var index = table.Pool.ToList().FindIndex(s => s.MoveId == skill);
        var spec = FighterSpec.ForWeapon(weapon) with { Skills = SkillLoadout.Default.WithSlot(0, index).ApplyTo(table) };
        return spec.ApplyBuild(new BuildModifiers { SecondaryWeapon = secondary });
    }

    public static TheoryData<SkillEvolution> Evolutions => [.. SkillEvolutionTable.All.Select(e => e.Id)];

    private static SkillEvolutionDef Def(SkillEvolution id) => SkillEvolutionTable.All.Single(e => e.Id == id);

    private static Battle Start(SkillEvolution id, params float[] enemyDistances) =>
        new Battle(Def(id).MoveId, Def(id).Secondary, enemyDistances).Hold(Skill1);

    // ---- 名前・説明 ----

    [Theory]
    [InlineData(MoveId.SkillArmageddonBlade, null, "パワースラッシュ", "POWER SLASH")]
    [InlineData(MoveId.SkillArmageddonBlade, Knight, "アルマゲドンブレード", "ARMAGEDDON BLADE")]
    [InlineData(MoveId.SkillArmageddonBlade, Mage, "ビッグバンブレード", "BIG BANG BLADE")]
    [InlineData(MoveId.SkillArmageddonBlade, Ranger, "ブレードレイン", "BLADE RAIN")]
    [InlineData(MoveId.SkillGrandCross, null, "グランドクロス", "GRAND CROSS")]
    [InlineData(MoveId.SkillGrandCross, Knight, "ギガンティックスラッシュ", "GIGANTIC SLASH")]
    [InlineData(MoveId.SkillGrandCross, Mage, "ギャラクシーノヴァ", "GALAXY NOVA")]
    [InlineData(MoveId.SkillGrandCross, Ranger, "ソードバスター", "SWORD BUSTER")]
    [InlineData(MoveId.SkillTripleGeyser, null, "パワーゲイザー", "POWER GEYSER")]
    [InlineData(MoveId.SkillTripleGeyser, Knight, "ソードウェーブ", "SWORD WAVE")]
    [InlineData(MoveId.SkillTripleGeyser, Mage, "インフィニティソード", "INFINITY SWORD")]
    [InlineData(MoveId.SkillTripleGeyser, Ranger, "ブレードダンス", "BLADE DANCE")]
    public void KnightTable_NamesMatchSpecification(MoveId skill, WeaponKind? secondary, string name, string displayName)
    {
        var spec = CreateSpec(skill, secondary);
        Assert.Equal((name, displayName, skill), (spec.Moves[skill].Name, spec.Skills[0]!.DisplayName, spec.Skills[0]!.MoveId));
    }

    [Fact]
    public void Table_CoversEverySkillAndClass_WithUniqueNames()
    {
        var skills = Enum.GetValues<WeaponKind>().SelectMany(w => SkillTable.ForWeapon(w).Pool).ToArray();
        Assert.Equal(16, skills.Length);
        Assert.Equal(
            skills.SelectMany(s => Enum.GetValues<WeaponKind>().Select(w => (s.MoveId, w))).Order(),
            SkillEvolutionTable.All.Select(e => (e.MoveId, e.Secondary)).Order());

        // 名前は、進化どうしでも、進化前のスキルとも重ならない。
        string[] names = [.. SkillEvolutionTable.All.Select(e => e.Name), .. skills.Select(s => MoveTable.Default[s.MoveId].Name)];
        string[] displayNames = [.. SkillEvolutionTable.All.Select(e => e.DisplayName), .. skills.Select(s => s.DisplayName)];
        Assert.Equal(64, names.Distinct().Count());
        Assert.Equal(64, displayNames.Distinct().Count());
        Assert.Equal(48, SkillEvolutionTable.All.Select(e => e.Id).Distinct().Count());
        Assert.Equal(48, SkillEvolutionTable.All.Select(e => e.Description).Distinct().Count());
        Assert.DoesNotContain(SkillEvolution.None, SkillEvolutionTable.All.Select(e => e.Id));
    }

    [Theory]
    [MemberData(nameof(Evolutions))]
    public void Evolution_ChangesNameAndMove_ButKeepsCost(SkillEvolution id)
    {
        var evolution = Def(id);
        var before = CreateSpec(evolution.MoveId, null);
        var after = CreateSpec(evolution.MoveId, evolution.Secondary);
        var (baseSkill, skill) = (before.Skills[0]!, after.Skills[0]!);
        Assert.Equal((evolution.DisplayName, evolution.Description), (skill.DisplayName, skill.Description));
        Assert.Equal((baseSkill.MoveId, baseSkill.MpCost, baseSkill.CooldownTicks, baseSkill.AllowAir), (skill.MoveId, skill.MpCost, skill.CooldownTicks, skill.AllowAir));
        Assert.Equal(skill.DisplayName, after.Skills.Pool.Single(s => s.MoveId == evolution.MoveId).DisplayName);

        var (baseMove, move) = (before.Moves[evolution.MoveId], after.Moves[evolution.MoveId]);
        Assert.Equal((evolution.Name, id), (move.Name, move.Evolution));
        Assert.Equal(SkillEvolution.None, baseMove.Evolution);

        // 名前だけでなく、性質も変わっている（派生技だけが変わるものも含む）。
        var changed = move with { Name = baseMove.Name, Evolution = SkillEvolution.None } != baseMove;
        if (move.NextOnHit != MoveId.None)
        {
            var (baseFinish, finish) = (before.Moves[move.NextOnHit], after.Moves[move.NextOnHit]);
            Assert.Equal((evolution.Name + " 蹴り上げ", id), (finish.Name, finish.Evolution));
            changed |= finish with { Name = baseFinish.Name, Evolution = SkillEvolution.None } != baseFinish;
        }

        Assert.True(changed);
    }

    [Fact]
    public void WithoutClassChange_NothingEvolves()
    {
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            var spec = FighterSpec.ForWeapon(weapon);
            Assert.Same(spec, spec.ApplyBuild(BuildModifiers.None));
            var built = spec.ApplyBuild(new BuildModifiers { DamageMultiplier = 2f });
            Assert.All(built.Skills.Pool, s => Assert.Equal(SkillEvolution.None, built.Moves[s.MoveId].Evolution));
            Assert.Equal(spec.Skills.Pool.Select(s => s.DisplayName), built.Skills.Pool.Select(s => s.DisplayName));
        }
    }

    [Theory]
    [InlineData(Knight, Mage)]
    [InlineData(Ranger, Ranger)]
    [InlineData(Mage, Knight)]
    public void ClassChange_InRun_EvolvesEquippedSkills_AndClearsOldBuffs(WeaponKind primary, WeaponKind secondary)
    {
        var rules = new RunRules(Map, FighterSpec.ForWeapon(primary));
        var state = new RunSnapshot();
        RunSim.Start(rules, 1, state);
        Assert.True(RunSim.DebugJumpToRoute(rules, state, 1, 1));
        state.Run.Route0 = NodeKind.Rest;
        Assert.True(RunSim.ChooseRoute(rules, state, 0));
        (state.Fighters[0].PhantomBladeTimer, state.Fighters[0].AttackBuffTimer) = (300, 300);
        Assert.True(RunSim.UseRestClassChange(rules, state, secondary));
        Assert.Equal((0, 0), (state.Fighters[0].PhantomBladeTimer, state.Fighters[0].AttackBuffTimer));

        // 未習得のスキルも、覚える前から進化後の名前で見せられる。2つ目の職業のスキルは進化しない。
        var spec = rules.GetSpecs(state.Run)[RunRules.Player];
        var equipped = Enumerable.Range(0, SkillTable.SlotCount).Select(slot => spec.Skills[slot]).OfType<SkillDef>().ToArray();
        Assert.Equal(2, equipped.Length);
        Assert.Equal(primary != secondary, spec.Skills.Pool.Any(s => s.IsSubClass));
        foreach (var skill in equipped.Concat(spec.Skills.Pool.Where(s => !s.IsSubClass)))
        {
            var evolution = SkillEvolutionTable.Find(skill.MoveId, secondary)!;
            Assert.Equal((evolution.DisplayName, evolution.Name), (skill.DisplayName, spec.Moves[evolution.MoveId].Name));
        }
    }

    // ---- パワースラッシュ ----

    [Fact]
    public void ArmageddonBlade_LastsFifteenSeconds()
    {
        var b = Start(SkillEvolution.ArmageddonBlade);
        Assert.Equal((900, true), (b.Player.PhantomBladeTimer, b.Player.HasPhantomBlade));
        b.Hold(None, 899);
        Assert.Equal((1, true), (b.Player.PhantomBladeTimer, b.Player.HasPhantomBlade));
        b.Hold(None);
        Assert.False(b.Player.HasPhantomBlade);

        foreach (var other in (WeaponKind?[])[null, Mage, Ranger])
        {
            Assert.False(new Battle(MoveId.SkillArmageddonBlade, other).Hold(Skill1).Player.HasPhantomBlade);
        }
    }

    [Fact]
    public void ArmageddonBlade_BoostsReachAndDamageOfMelee()
    {
        // 通常攻撃の1段目は、普段は3m先へ届かない。
        var z1 = MoveTable.Default[MoveId.Z1].Hitbox;
        int Slash(float distance, int timer)
        {
            var b = new Battle(MoveId.SkillArmageddonBlade, Knight, distance);
            b.Player.PhantomBladeTimer = timer;
            b.Hold(AttackZ).Hold(None, 30);
            return b.Damage(1);
        }

        Assert.Equal((0, (int)MathF.Round(z1.Damage * 1.3f)), (Slash(3f, 0), Slash(3f, 900)));
        Assert.Equal((z1.Damage, (int)MathF.Round(z1.Damage * 1.3f)), (Slash(1.2f, 0), Slash(1.2f, 900)));

        // 近接斬撃のスキルにも乗り、飛び道具には乗らない。
        int Use(int slot, int timer)
        {
            var b = new Battle(MoveId.SkillTripleGeyser, Knight, 2f);
            b.Player.PhantomBladeTimer = timer;
            b.Hold((InputButtons)((uint)Skill1 << slot)).CountHits();
            return b.Damage(1);
        }

        Assert.True(Use(1, 900) > Use(1, 0) * 1.25f);
        Assert.Equal(Use(0, 0), Use(0, 900));
    }

    [Fact]
    public void BigBangBlade_DropsGiantSword_AndHitsManyTimes()
    {
        var b = Start(SkillEvolution.BigBangBlade, 3.5f);
        b.Until(x => x.Live.Any());
        var sword = Assert.Single(b.Live);
        Assert.Equal(ProjectileKind.GiantSword, sword.Kind);
        Assert.True(sword.Y > 8f && sword.VelY < 0f);
        b.Until(x => !x.Live.Any());
        Assert.InRange(b.Projectiles.First(p => p.Kind == ProjectileKind.GiantSword).Y, 0f, 0.01f);

        var falling = b.Damage(1);
        Assert.True(falling >= 30, $"落下中のダメージ: {falling}");
        Assert.InRange(b.CountHits()[1], 4, 6);
        Assert.InRange(Start(SkillEvolution.BigBangBlade, 3.5f).CountHits()[1], 6, 12);
        Assert.Equal(1, new Battle(MoveId.SkillArmageddonBlade, null, 2f).Hold(Skill1).CountHits()[1]);
    }

    [Fact]
    public void BladeRain_FiresManySwordsForward()
    {
        var shots = Start(SkillEvolution.BladeRain).CollectShots();
        Assert.Equal(16, shots.Count);
        Assert.All(shots, s => Assert.Equal((ProjectileKind.SwordShot, true, 0f), (s.Kind, s.VelS > 20f, s.VelY)));
        Assert.True(shots.Select(s => s.Y).Distinct().Count() >= 10);
        Assert.InRange(Start(SkillEvolution.BladeRain, 8f).CountHits()[1], 10, 16);
    }

    // ---- グランドクロス ----

    [Fact]
    public void GiganticSlash_SecondSwingIsHuge_WithThreeStageShockwave()
    {
        var b = Start(SkillEvolution.GiganticSlash);
        var (before, after) = (MoveTable.Default[MoveId.SkillGrandCross].SecondHitbox!.Value, b.Move.SecondHitbox!.Value);
        Assert.True(after.Width > before.Width * 1.5f && after.Height > before.Height * 1.4f);
        b.Until(x => x.Player.MoveTick >= after.StartTick);
        Assert.Empty(b.Live);

        // 手前から奥へ、段を追うごとに大きくなる。同時には出ない。
        var spawnTicks = new List<int>();
        var shots = new List<ProjectileState>();
        while (b.Player.ActiveMove != MoveId.None)
        {
            b.Hold(None);
            foreach (var wave in b.Live.Where(p => !shots.Any(s => s.IsSameShot(p))).ToArray())
            {
                shots.Add(wave);
                spawnTicks.Add(b.Player.MoveTick);
            }
        }

        Assert.Equal(3, shots.Count);
        Assert.All(shots, s => Assert.Equal(ProjectileKind.ShockwaveBurst, s.Kind));
        Assert.Equal(3, spawnTicks.Distinct().Count());
        for (var i = 1; i < 3; i++)
        {
            Assert.True(shots[i].S > shots[i - 1].S + 2f);
            Assert.True(shots[i].HalfWidth > shots[i - 1].HalfWidth && shots[i].HalfHeight > shots[i - 1].HalfHeight);
        }

        // 剣の届かない奥の敵にも、3段目の衝撃波が当たる。
        var far = Start(SkillEvolution.GiganticSlash, 10f);
        Assert.Equal(1, far.CountHits()[1]);
        Assert.Equal(0, new Battle(MoveId.SkillGrandCross, null, 10f).Hold(Skill1).CountHits()[1]);
    }

    [Fact]
    public void GalaxyNova_PullsEnemiesWithinTenMeters_ThenExplodes()
    {
        // 重力場の中心は、プレイヤーの約1.6m前。
        var b = Start(SkillEvolution.GalaxyNova, -7.5f, 10.5f, 13.5f);
        var field = b.Move.GravityField!.Value;
        var second = b.Move.SecondHitbox!.Value;
        Assert.Equal(10f, field.Radius);
        b.Until(x => x.Player.MoveTick >= field.StartTick);
        Assert.True(b.Player.GravityFieldTicks > 0);
        var center = b.Player.GravityFieldS;
        Assert.InRange(center, PlayerS + 1.4f, PlayerS + 1.9f);
        Assert.InRange(MathF.Abs(b.Fighters[1].S - center), 8.5f, 10f);
        var outside = b.Fighters[3].S;

        b.Until(x => x.Player.MoveTick == second.StartTick - 1);
        Assert.True(b.Player.GravityFieldTicks > 0);
        Assert.InRange(MathF.Abs(b.Fighters[1].S - center), 0f, 1.5f);
        Assert.InRange(MathF.Abs(b.Fighters[2].S - center), 0f, 1.5f);
        Assert.Equal(outside, b.Fighters[3].S);
        Assert.Equal((0, 0), (b.Damage(1), b.Damage(2)));

        // 2撃目で重力場が解け、集めた敵がまとめて爆発に巻き込まれる。
        b.Hold(None);
        Assert.Equal(0, b.Player.GravityFieldTicks);
        b.CountHits();
        Assert.Equal((second.Damage, second.Damage, 0), (b.Damage(1), b.Damage(2), b.Damage(3)));
        Assert.True(second.Width >= 12f);
    }

    [Fact]
    public void GravityField_IgnoresImmovableBoss_AndEndsWhenInterrupted()
    {
        var b = new Battle(MoveId.SkillGrandCross, Mage, 8f, -5f);
        b.Specs[1] = FighterSpec.AreaBossDefault;
        b.Fighters[1].Hp = FighterSpec.AreaBossDefault.MaxHp;
        b.Hold(Skill1).Until(x => x.Player.GravityFieldTicks > 20);
        Assert.Equal(PlayerS + 8f, b.Fighters[1].S);
        Assert.True(b.Fighters[2].S > PlayerS - 4f);

        FighterSim.CancelAttack(ref b.Player, 0, b.Specs[0], ref b.World);
        Assert.Equal(0, b.Player.GravityFieldTicks);
        var s = b.Fighters[2].S;
        b.Hold(None, 10);
        Assert.Equal(s, b.Fighters[2].S);
    }

    [Fact]
    public void SwordBuster_MarksWithinTenMeters_AndAlwaysHitsMarked()
    {
        var b = Start(SkillEvolution.SwordBuster, 2f, 9.5f, 11.5f, -3f);
        var (first, second) = (b.Move.Hitbox, b.Move.SecondHitbox!.Value);
        Assert.Equal(10f, b.Move.MarkRange);
        b.Until(x => x.Player.MoveTick > first.EndTick);
        Assert.Equal(0b0110u, b.Player.MarkedTargets);
        Assert.True(b.Player.HasMarked(1) && b.Player.HasMarked(2) && !b.Player.HasMarked(3) && !b.Player.HasMarked(4));
        Assert.Equal((first.Damage, first.Damage, 0, 0), (b.Damage(1), b.Damage(2), b.Damage(3), b.Damage(4)));

        // マークした相手は、遠くへ離れても無敵になっていても、2撃目が必ず当たる。
        b.Until(x => x.Player.MoveTick == second.StartTick - 1);
        b.Fighters[1].S = PlayerS - 25f;
        b.Fighters[2].S = PlayerS + 25f;
        b.Fighters[2].InvincibleTimer = 100;
        b.CountHits();
        var total = first.Damage + second.Damage;
        Assert.Equal((total, total, 0, 0), (b.Damage(1), b.Damage(2), b.Damage(3), b.Damage(4)));
        Assert.Equal(0u, b.Player.MarkedTargets);
    }

    [Fact]
    public void SwordBuster_HitsNearbyMarkedEnemyOnlyOncePerStrike()
    {
        var b = Start(SkillEvolution.SwordBuster, 1.5f);
        var total = b.Move.Hitbox.Damage + b.Move.SecondHitbox!.Value.Damage;
        Assert.Equal(2, b.CountHits()[1]);
        Assert.Equal(total, b.Damage(1));
    }

    [Fact]
    public void Marks_AreClearedWhenInterrupted()
    {
        var b = Start(SkillEvolution.SwordBuster, 5f).Until(x => x.Player.MarkedTargets != 0);
        FighterSim.CancelAttack(ref b.Player, 0, b.Specs[0], ref b.World);
        Assert.Equal(0u, b.Player.MarkedTargets);
        var damage = b.Damage(1);
        b.Hold(None, 150);
        Assert.Equal(damage, b.Damage(1));
    }

    // ---- パワーゲイザー ----

    [Fact]
    public void PowerGeyser_RaisesThreeStandingPillars_WithMultiHit()
    {
        var shots = new Battle(MoveId.SkillTripleGeyser, null).Hold(Skill1).CollectShots();
        Assert.Equal(3, shots.Count);
        Assert.All(shots, s => Assert.Equal((ProjectileKind.GeyserWave, 0f, 0f), (s.Kind, s.VelS, s.VelY)));
        Assert.Equal(shots.Select(s => s.S).Order(), shots.Select(s => s.S));
        Assert.True(new Battle(MoveId.SkillTripleGeyser, null, 1.5f).Hold(Skill1).CountHits()[1] >= 3);
    }

    [Fact]
    public void SwordWave_PiercesEveryEnemyAhead()
    {
        var b = Start(SkillEvolution.SwordWave, 4f, 8f, 13f);
        b.Until(x => x.Live.Any());
        var wave = Assert.Single(b.Live);
        Assert.Equal((ProjectileKind.CrescentWave, true), (wave.Kind, wave.Piercing));
        Assert.True(wave.HalfHeight > 1.5f && wave.VelS > 10f);
        Assert.Equal([0, 1, 1, 1], b.CountHits());
    }

    [Fact]
    public void InfinitySword_RaisesManySwordPillars()
    {
        var shots = Start(SkillEvolution.InfinitySword).CollectShots();
        Assert.Equal(7, shots.Count);
        Assert.All(shots, s => Assert.Equal((ProjectileKind.SwordPillar, 0f, 0f), (s.Kind, s.VelS, s.VelY)));
        Assert.True(shots[^1].S - shots[0].S > 7f);
        Assert.All(Start(SkillEvolution.InfinitySword, 2f, 5f, 8.5f).CountHits().Skip(1), hits => Assert.True(hits >= 3));
    }

    [Fact]
    public void StandingPillars_BeyondStageEdge_DoNotPileUp()
    {
        var b = new Battle(MoveId.SkillTripleGeyser, Mage);
        b.Player.S = Map.MaxS - 3f;
        var shots = b.Hold(Skill1).CollectShots();
        Assert.Equal(2, shots.Count);
        Assert.Equal(2, shots.Select(s => s.S).Distinct().Count());
    }

    [Fact]
    public void BladeDance_HomesSmoothlyOnNearestLivingEnemy()
    {
        // 前を向いて撃っても、背後の敵へ回り込んで当たる。倒れた敵は、近くても追わない。
        var b = Start(SkillEvolution.BladeDance, -6f, 3f, -14f);
        b.Specs[2] = Dummy with { VanishesOnDefeat = true };
        b.Fighters[2] = FighterState.CreateVanished(Map, PlayerS + 3f);
        b.Until(x => x.Live.Any());
        Assert.All(b.Live, s => Assert.Equal(ProjectileKind.HomingSlash, s.Kind));
        for (var i = 0; i < 300 && b.Live.Any(); i++)
        {
            var previous = (ProjectileState[])b.Projectiles.Clone();
            b.Hold(None);
            for (var p = 0; p < previous.Length; p++)
            {
                if (previous[p].Active && b.Projectiles[p].Active && previous[p].IsSameShot(b.Projectiles[p]) && b.Projectiles[p].VelY != 0f)
                {
                    var (from, to) = (previous[p], b.Projectiles[p]);
                    var speed = MathF.Sqrt((from.VelS * from.VelS) + (from.VelY * from.VelY));
                    var dot = ((from.VelS * to.VelS) + (from.VelY * to.VelY)) / (speed * speed);
                    Assert.Equal(speed, MathF.Sqrt((to.VelS * to.VelS) + (to.VelY * to.VelY)), 2);
                    Assert.True(dot >= MathF.Cos(from.Homing * 1.02f * MathF.PI / 180f), $"一度に曲がりすぎています: {dot}");
                }
            }
        }

        Assert.Equal(6 * b.Specs[0].Moves[MoveId.SkillTripleGeyser].Hitbox.Damage, b.Damage(1));
        Assert.Equal(0, b.Damage(3));
    }

    // ---- 仮の進化 ----

    /// <summary>進化したスキルを使ったときに、外から見える出来事のまとめ。</summary>
    private static string Observe(MoveId skill, WeaponKind? secondary)
    {
        var b = new Battle(skill, secondary, 1.3f, -3f, 6f, 11f);
        var seen = new System.Text.StringBuilder();
        b.Player.Hp = 500;

        // カウンターだけは、敵に殴らせてから返す。
        b.Hold(Skill1, 1, skill == MoveId.SkillCounter ? AttackZ : None);
        for (var i = 0; i < 260; i++)
        {
            b.Hold(None);
            seen.Append(b.Live.Count()).Append(',');
        }

        var player = b.Player;
        seen.Append($"|{player.S:F2}|{player.PhantomBladeTimer}|{player.AttackBuffTimer}|{player.MpGainBuffTimer}|{player.Hp}|");
        seen.AppendJoin('|', Enumerable.Range(1, 4).Select(i => $"{b.Damage(i)}@{b.Fighters[i].S:F2}"));
        return seen.ToString();
    }

    public static TheoryData<MoveId> AllSkills => [.. Enum.GetValues<WeaponKind>().SelectMany(w => SkillTable.ForWeapon(w).Pool).Select(s => s.MoveId)];

    [Theory]
    [MemberData(nameof(AllSkills))]
    public void EveryClass_PlaysDifferently(MoveId skill)
    {
        string[] results = [Observe(skill, null), Observe(skill, Knight), Observe(skill, Mage), Observe(skill, Ranger)];
        Assert.Equal(4, results.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(Evolutions))]
    public void Evolution_ActuallyAffectsBattle(SkillEvolution id)
    {
        var counter = Def(id).MoveId == MoveId.SkillCounter;
        var b = new Battle(Def(id).MoveId, Def(id).Secondary, 1.3f, 4f).Hold(Skill1, 1, counter ? AttackZ : None);
        Assert.Equal(id, b.Move.Evolution);
        b.CountHits();
        if (b.Specs[0].Moves[Def(id).MoveId].IsSupport)
        {
            Assert.True(b.Player.MpGainBuffTimer > 0 || b.Player.AttackBuffTimer > 0);
        }
        else
        {
            Assert.True(b.Damage(1) + b.Damage(2) > 0);
        }
    }

    [Theory]
    [InlineData(SkillEvolution.SonicBurst, 2f, 2)]
    [InlineData(SkillEvolution.FlameRush, 2f, 5)]
    [InlineData(SkillEvolution.GaleRush, 4f, 2)]
    [InlineData(SkillEvolution.DragonRise, 2f, 2)]
    [InlineData(SkillEvolution.VolcanicRise, 2f, 5)]
    [InlineData(SkillEvolution.SkyPiercer, 2f, 5)]
    [InlineData(SkillEvolution.GigantBreak, 2f, 4)]
    [InlineData(SkillEvolution.MeteorFall, 2f, 2)]
    [InlineData(SkillEvolution.StardustBreak, 2f, 6)]
    [InlineData(SkillEvolution.OverkillSlash, 2f, 2)]
    [InlineData(SkillEvolution.GravitySlash, 2f, 5)]
    [InlineData(SkillEvolution.SonicWave, 2f, 2)]
    [InlineData(SkillEvolution.HyperRailgun, 2f, 3)]
    [InlineData(SkillEvolution.BreakDrive, 2f, 3)]
    [InlineData(SkillEvolution.FlareKick, 2f, 5)]
    [InlineData(SkillEvolution.TwinAssault, 2f, 6)]
    [InlineData(SkillEvolution.StardustRain, 2f, 12)]
    [InlineData(SkillEvolution.HellPhoenix, 2f, 5)]
    [InlineData(SkillEvolution.GodPhoenix, 2f, 3)]
    [InlineData(SkillEvolution.PhantomStep, 7f, 4)]
    [InlineData(SkillEvolution.ManaStorm, 2f, 4)]
    [InlineData(SkillEvolution.MeteorSwarm, 2f, 2)]
    [InlineData(SkillEvolution.ShootingStar, 2f, 4)]
    [InlineData(SkillEvolution.FlareBlade, 2f, 3)]
    [InlineData(SkillEvolution.SuperNova, 2f, 5)]
    [InlineData(SkillEvolution.HomingFlare, 2f, 3)]
    public void ProvisionalEvolution_HitsMoreOftenThanBase(SkillEvolution id, float distance, int atLeast)
    {
        int Hits(WeaponKind? secondary)
        {
            var b = new Battle(Def(id).MoveId, secondary, distance).Hold(Skill1);
            var (hits, combo) = (0, 0);
            for (var i = 0; i < 300; i++)
            {
                b.Hold(None);
                hits += Math.Max(b.Player.ComboCount - combo, 0);
                combo = b.Player.ComboCount;
            }

            return hits;
        }

        var (evolved, before) = (Hits(Def(id).Secondary), Hits(null));
        Assert.True(evolved >= atLeast && evolved > before, $"当たった回数: 進化前 {before}、進化後 {evolved}");
    }

    [Theory]
    [InlineData(SkillEvolution.MeteorFall, 6f)]
    [InlineData(SkillEvolution.GravitySlash, 6.5f)]
    public void ProvisionalGravity_GathersDistantEnemies(SkillEvolution id, float distance)
    {
        var pulled = Start(id, distance, -4f);
        Assert.True(pulled.CountHits().Skip(1).All(h => h > 0));
        Assert.Equal(0, new Battle(Def(id).MoveId, null, distance, -4f).Hold(Skill1).CountHits()[2]);
    }

    [Theory]
    [InlineData(SkillEvolution.RevengeBlade)]
    [InlineData(SkillEvolution.ReflectNova)]
    [InlineData(SkillEvolution.ShadowCounter)]
    public void CounterEvolutions_OnlyTriggerWhenStruck(SkillEvolution id)
    {
        var whiff = Start(id, 1.3f);
        whiff.CountHits();
        Assert.Equal((0, 0), (whiff.Damage(1), whiff.Player.AttackBuffTimer));

        var b = new Battle(Def(id).MoveId, Def(id).Secondary, 1.3f).Hold(Skill1, 1, AttackZ);
        var hits = b.CountHits()[1];
        Assert.True(b.Damage(1) > MoveTable.Default[MoveId.SkillCounter].Hitbox.Damage);
        Assert.Equal(id != SkillEvolution.RevengeBlade, hits > 1);
        Assert.Equal(id == SkillEvolution.RevengeBlade, b.Player.AttackBuffTimer > 400);
    }

    [Fact]
    public void AttackBuff_RaisesDamage()
    {
        int Slash(int timer)
        {
            var b = new Battle(MoveId.SkillMegaSlash, Knight, 1.2f);
            b.Player.AttackBuffTimer = timer;
            b.Hold(AttackZ).Hold(None, 30);
            return b.Damage(1);
        }

        Assert.Equal((int)MathF.Round(Slash(0) * 1.25f), Slash(200));
    }

    [Fact]
    public void ManaPillarEvolutions_SupportAllies()
    {
        (FighterState Near, FighterState Far) Cast(WeaponKind secondary)
        {
            var b = new Battle(MoveId.StaffSkillManaPillar, secondary, 5.5f, 9f);
            for (var i = 1; i <= 2; i++)
            {
                b.Fighters[i].Team = FighterState.PlayerTeam;
                b.Fighters[i].Hp = 1000;
            }

            b.Hold(Skill1);
            return (b.Fighters[1], b.Fighters[2]);
        }

        var (near, far) = Cast(Knight);
        Assert.Equal((1200, 0), (near.AttackBuffTimer, far.AttackBuffTimer));
        (near, far) = Cast(Mage);
        Assert.Equal((3600, 3600), (near.MpGainBuffTimer, far.MpGainBuffTimer));
        Assert.Equal((11000, 11000), (near.Hp, far.Hp));
    }

    [Fact]
    public void TeleportEvolutions_StillTeleport()
    {
        foreach (var (secondary, distance) in ((WeaponKind?, float)[])[(null, 5f), (Knight, 5f), (Mage, 8f), (Ranger, 5f)])
        {
            var b = new Battle(MoveId.StaffSkillTeleport, secondary).Hold(Skill1);
            Assert.Equal(PlayerS + distance, b.Player.S, 3);
            Assert.True(b.Player.IsInvincible);
        }
    }

    [Theory]
    [InlineData(SkillEvolution.LightningStinger)]
    [InlineData(SkillEvolution.MeteorArrow)]
    [InlineData(SkillEvolution.SwordRain)]
    [InlineData(SkillEvolution.GigantMeteor)]
    [InlineData(SkillEvolution.MeteorSwarm)]
    [InlineData(SkillEvolution.SuperNova)]
    [InlineData(SkillEvolution.HomingFlare)]
    public void ExplosiveEvolutions_CatchNeighbours(SkillEvolution id)
    {
        var b = Start(id, 5f, 6.2f);
        b.CountHits();
        Assert.True(b.Damage(1) > 0 && b.Damage(2) > 0);
    }

    [Fact]
    public void SuperNova_EndsWithStrongerExplosion()
    {
        var b = Start(SkillEvolution.SuperNova);
        var blast = b.Move.Projectile!.BlastHitbox!.Value.Damage;
        b.Until(x => x.Live.Any(p => p.LifeTicks == 1));
        var ball = b.Live.Single();

        // 弾には触れず、爆発の範囲にだけ入る敵。
        var late = new Battle(b.Specs[0], 0f) { World = b.World };
        late.Fighters[1].S = ball.S + 3.5f;
        late.Fighters[0] = b.Player;
        late.Projectiles[0] = ball;
        late.Hold(None);
        Assert.Equal(blast, late.Damage(1));
    }

    [Fact]
    public void Evolution_StacksWithCardsAndUpgrades()
    {
        var wide = FighterSpec.Default with { Skills = SkillLoadout.Default.WithSlot(0, 7).ApplyTo(SkillTable.Default) };
        var build = new BuildModifiers
        {
            SecondaryWeapon = Mage, SkillLevel0 = 2, WideSlashWidthMultiplier = 1.3f, WideSlashDamageMultiplier = 1.3f, SkillDamageMultiplier = 1.2f,
        };
        var move = wide.ApplyBuild(build).Moves[MoveId.SkillArmageddonBlade];
        var plain = CreateSpec(MoveId.SkillArmageddonBlade, Mage).Moves[MoveId.SkillArmageddonBlade];
        Assert.Equal(1.5f * 1.3f * 1.2f, move.DamageMultiplier, 4);
        Assert.Equal(plain.SecondHitbox!.Value.Width * 1.3f, move.SecondHitbox!.Value.Width, 4);
        Assert.Equal(plain.Projectile!.HalfWidth * 1.3f, move.Projectile!.HalfWidth, 4);

        // 弓の進化は、矢を強化するカードとも両立する。
        foreach (var secondary in Enum.GetValues<WeaponKind>())
        {
            var cards = default(UpgradeStackCounts).Add(UpgradeId.PiercingPrecision).Add(UpgradeId.TripleShot);
            var bow = FighterSpec.ForWeapon(Ranger).ApplyBuild(BuildModifiers.Create(cards, default) with { SecondaryWeapon = secondary });
            Assert.All(bow.Skills.Pool, s => Assert.InRange(bow.Moves[s.MoveId].Projectile?.LifeTicks ?? 1, 1, 200));
        }
    }

    // ---- ロールバック・決定論・アロケーション ----

    private static readonly (WeaponKind Primary, WeaponKind Secondary, int Loadout)[] Matchups =
    [
        .. Enum.GetValues<WeaponKind>().SelectMany(p => Enum.GetValues<WeaponKind>().Select(s => (p, s, 0))),
        .. Enum.GetValues<WeaponKind>().Select(s => (Knight, s, 4)),
    ];

    /// <summary>両陣営とも転職済みの、4人の乱戦。</summary>
    private static Battle CreateMelee((WeaponKind Primary, WeaponKind Secondary, int Loadout) matchup)
    {
        var loadout = new SkillLoadout();
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            loadout = loadout.WithSlot(slot, slot + matchup.Loadout);
        }

        var spec = (FighterSpec.ForWeapon(matchup.Primary) with { Skills = loadout.ApplyTo(SkillTable.ForWeapon(matchup.Primary)) })
            .ApplyBuild(new BuildModifiers { SecondaryWeapon = matchup.Secondary });
        var b = new Battle(spec, 3f, -4f, 8f);
        for (var i = 1; i < b.Fighters.Length; i++)
        {
            b.Specs[i] = spec;
            b.Fighters[i] = FighterState.CreateGrounded(Map, b.Fighters[i].S, spec, -1, (byte)(i % 2));
        }

        b.World.ZeroCooldowns = b.World.InfiniteHpMp = true;
        return b;
    }

    private static InputFrame[][] RandomInputs(int count, int fighters, int seed)
    {
        var random = new Random(seed);
        InputButtons[] choices = [Left, Right, Jump, Up, Down, AttackZ, AttackX, Skill1, Skill2, Skill3, Skill4];
        var held = new InputButtons[fighters];
        var inputs = new InputFrame[count][];
        for (var i = 0; i < count; i++)
        {
            for (var f = 0; f < fighters; f++)
            {
                held[f] ^= random.Next(4) == 0 ? choices[random.Next(choices.Length)] : None;
            }

            inputs[i] = Array.ConvertAll(held, b => new InputFrame(b));
        }

        return inputs;
    }

    private static void Step(Battle b, InputFrame[] inputs)
    {
        for (var i = 0; i < b.Fighters.Length; i++)
        {
            b.Fighters[i].Mp = b.Specs[i].MaxMp;
        }

        CombatWorld.Step(b.Fighters, inputs, b.Specs, Map, b.Events, ref b.World, b.Projectiles);
    }

    public static TheoryData<int> MatchupIndices => [.. Enumerable.Range(0, Matchups.Length)];

    [Theory]
    [MemberData(nameof(MatchupIndices))]
    public void EvolvedSkills_RollbackMatches(int index)
    {
        var b = CreateMelee(Matchups[index]);
        var inputs = RandomInputs(2400, b.Fighters.Length, index + 1);
        var history = new List<(FighterState[] Fighters, ProjectileState[] Projectiles, WorldState World)>();
        var used = new HashSet<SkillEvolution>();
        foreach (var input in inputs)
        {
            history.Add(((FighterState[])b.Fighters.Clone(), (ProjectileState[])b.Projectiles.Clone(), b.World));
            Step(b, input);
            used.UnionWith(b.Fighters.Where(f => f.ActiveMove != MoveId.None).Select(f => b.Specs[0].Moves[f.ActiveMove].Evolution));
        }

        var (fighters, projectiles, world) = ((FighterState[])b.Fighters.Clone(), (ProjectileState[])b.Projectiles.Clone(), b.World);
        Assert.Equal(SkillTable.SlotCount, used.Count(e => e != SkillEvolution.None));
        foreach (var from in (int[])[0, 777, 1600, 2390])
        {
            history[from].Fighters.CopyTo(b.Fighters, 0);
            history[from].Projectiles.CopyTo(b.Projectiles, 0);
            b.World = history[from].World;
            for (var i = from; i < inputs.Length; i++)
            {
                Step(b, inputs[i]);
            }

            Assert.Equal(fighters, b.Fighters);
            Assert.Equal(projectiles, b.Projectiles);
            Assert.Equal(world, b.World);
        }
    }

    [Fact]
    public void EvolvedSkills_StepWithoutAllocation()
    {
        var melees = Array.ConvertAll(Matchups, CreateMelee);
        var inputs = RandomInputs(600, melees[0].Fighters.Length, 7);

        long Run()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (var melee in melees)
            {
                foreach (var input in inputs)
                {
                    Step(melee, input);
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Run();
        Assert.Equal(0, Run());
    }
}
