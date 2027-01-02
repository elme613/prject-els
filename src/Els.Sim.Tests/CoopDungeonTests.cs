using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class CoopDungeonTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;

    /// <summary>本編と同じ足場の並び。</summary>
    private static readonly LineMap StageMap = new(1f, 59f, 0f,
    [
        new(8f, 14f, 2.3f), new(12f, 18f, 4.6f), new(24f, 27f, 2.3f), new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f), new(44f, 54f, 2.3f), new(46f, 52f, 4.6f),
    ]);

    /// <summary>複数人のダンジョンの実行器。</summary>
    private sealed class Party
    {
        public readonly DungeonRules Rules;
        public readonly FighterState[] Fighters;
        public readonly FighterEvents[] Events;
        public readonly EnemyAiState[] Ai;
        public readonly ProjectileState[] Projectiles = new ProjectileState[64];
        public BossAiState BossAi;
        public WorldState World;
        public DungeonState State;

        public Party(int players, float playerS = 5f)
            : this(playerS, [.. Enumerable.Repeat(Spec, players)])
        {
        }

        public Party(float playerS, params FighterSpec[] specs)
        {
            Rules = new DungeonRules(StageMap, specs);
            Fighters = new FighterState[Rules.TotalFighterCount];
            Events = new FighterEvents[Rules.TotalFighterCount];
            Ai = new EnemyAiState[Rules.MinionCount];
            DungeonSim.Start(Rules, playerS, Fighters, Ai, out BossAi, out World, out State);
        }

        public bool AiEnabled { get; init; }

        public Span<FighterState> Players => Fighters.AsSpan(0, Rules.PlayerCount);

        public ref FighterState Minion => ref Fighters[Rules.FirstMinionIndex];

        public ref FighterState Boss => ref Fighters[Rules.BossIndex];

        public void Step(ReadOnlySpan<InputFrame> inputs) =>
            DungeonSim.Step(Rules, inputs, AiEnabled, Fighters, Ai, ref BossAi, Events, ref World, ref State, Projectiles);

        /// <summary>各プレイヤーにボタンを押させて進める。足りない分は何も押さない。</summary>
        public Party Hold(int ticks, params InputButtons[] buttons)
        {
            var inputs = new InputFrame[Rules.PlayerCount];
            for (var i = 0; i < buttons.Length; i++)
            {
                inputs[i] = new InputFrame(buttons[i]);
            }

            for (var i = 0; i < ticks; i++)
            {
                Step(inputs);
            }

            return this;
        }

        public Party UntilPhase(DungeonPhase phase, int limit = 600)
        {
            for (var i = 0; i < limit && State.Phase != phase; i++)
            {
                Hold(1);
            }

            Assert.Equal(phase, State.Phase);
            return this;
        }

        public Party Defeat(int index)
        {
            Fighters[index].Hp = 0;
            Fighters[index].Locomotion = Loco.Down;
            Fighters[index].DownTimer = 1;
            return this;
        }

        public Party DefeatWave()
        {
            for (var i = Rules.FirstMinionIndex; i < Rules.TotalFighterCount; i++)
            {
                if (!Fighters[i].IsDefeated)
                {
                    Defeat(i);
                }
            }

            return this;
        }

        public Party SkipToBossFight()
        {
            DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
            Players[0].S = DungeonRules.Wave2TriggerS;
            UntilPhase(DungeonPhase.Wave2).DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
            Players[0].S = DungeonRules.BossTriggerS;
            return UntilPhase(DungeonPhase.BossFight);
        }
    }

    // ---- 1. 構成・初期配置 ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Layout_PlacesEnemiesAfterPlayers(int players)
    {
        var rules = new Party(players).Rules;
        var minions = players switch { 1 => 3, 2 => 9, 3 => 14, _ => 18 };
        Assert.Equal((minions, minions), (rules.MinionCount, DungeonRules.GetMaxMinionCount(players)));
        Assert.Equal(
            (players, players, players + minions, players + minions + 1),
            (rules.PlayerCount, rules.FirstMinionIndex, rules.BossIndex, rules.TotalFighterCount));
        Assert.True(rules.TotalFighterCount <= CombatWorld.MaxFighters);
        Assert.Equal(rules.TotalFighterCount, rules.Specs.Length);
        for (var i = 0; i < rules.TotalFighterCount; i++)
        {
            Assert.Equal(i >= players, rules.Specs[i].IsEnemy);
            Assert.Equal(i == rules.BossIndex, rules.Specs[i].IsBoss);
            Assert.True(rules.Specs[i].VanishesOnDefeat);
        }
    }

    [Fact]
    public void SinglePlayerLayout_MatchesConstants()
    {
        var rules = new DungeonRules(StageMap, Spec);
        Assert.Equal(
            (DungeonRules.FirstMinion, DungeonRules.Boss, DungeonRules.FighterCount),
            (rules.FirstMinionIndex, rules.BossIndex, rules.TotalFighterCount));
    }

    /// <summary>複数人では、敵の数とHPが 人数 × 1.5 倍になる。1人なら元のまま。</summary>
    [Theory]
    [InlineData(1, 1f, 2, 3)]
    [InlineData(2, 3f, 6, 9)]
    [InlineData(3, 4.5f, 9, 14)]
    [InlineData(4, 6f, 12, 18)]
    public void Enemies_ScaleWithPlayerCount(int players, float scale, int wave1, int wave2)
    {
        Assert.Equal(scale, DungeonRules.GetEnemyScale(players));
        var p = new Party(players);
        var minionHp = (int)(FighterSpec.EnemyDefault.MaxHp * scale);
        var bossHp = (int)(FighterSpec.BossDefault.MaxHp * scale);
        AssertWave(wave1, DungeonRules.Area1MinS, DungeonRules.Area1MaxS);

        p.DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        p.Players[0].S = DungeonRules.Wave2TriggerS;
        p.UntilPhase(DungeonPhase.Wave2);
        AssertWave(wave2, DungeonRules.Area2MinS, DungeonRules.Area2MaxS);

        p.DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
        p.Players[0].S = DungeonRules.BossTriggerS;
        p.UntilPhase(DungeonPhase.BossFight);
        Assert.Equal((bossHp, bossHp, 1), (p.Boss.Hp, p.Rules.Specs[p.Rules.BossIndex].MaxHp, p.State.WaveEnemiesAlive));

        // 同じ高さの敵と体が重ならず、範囲の中で偏らずに並ぶ。
        void AssertWave(int count, float minS, float maxS)
        {
            var minions = p.Fighters.Skip(p.Rules.FirstMinionIndex).Take(p.Rules.MinionCount).Where(f => !f.IsVanished).ToArray();
            Assert.Equal((count, count), (minions.Length, p.State.WaveEnemiesAlive));
            Assert.All(minions, f => Assert.Equal(minionHp, f.Hp));
            Assert.All(minions, f => Assert.InRange(f.S, minS, maxS));
            var sorted = minions.Select(f => f.S).Order().ToArray();
            var gaps = sorted.Zip(sorted.Skip(1), (a, b) => b - a).ToArray();
            Assert.All(gaps, gap => Assert.True(gap > FighterSpec.EnemyDefault.PushboxWidth, $"敵が重なっています: {gap}"));
            Assert.True(players == 1 || gaps.Max() - gaps.Min() < 0.01f);
        }
    }

    [Fact]
    public void Constructor_RejectsInvalidPlayerCount()
    {
        Assert.Throws<ArgumentException>(() => new DungeonRules(StageMap, ReadOnlySpan<FighterSpec>.Empty));
        Assert.Throws<ArgumentException>(() => new DungeonRules(StageMap, [Spec, Spec, Spec, Spec, Spec]));
    }

    [Fact]
    public void Step_RejectsWrongInputCount()
    {
        var p = new Party(2);
        Assert.Throws<ArgumentException>(() => p.Step([InputFrame.Empty]));
        Assert.Throws<ArgumentException>(() => p.Step([InputFrame.Empty, InputFrame.Empty, InputFrame.Empty]));
    }

    [Theory]
    [InlineData(2, 5f, 4.4f)]
    [InlineData(4, 5f, 3.2f)]
    [InlineData(4, 1f, 1f)]
    [InlineData(4, 30f, 18.4f)]
    public void Start_LinesUpPlayersInsideArea(int players, float playerS, float firstS)
    {
        var p = new Party(players, playerS);
        for (var i = 0; i < players; i++)
        {
            Assert.Equal(firstS + (i * DungeonRules.PlayerSpacing), p.Players[i].S, 4);
            Assert.InRange(p.Players[i].S, p.State.ActiveMinS, p.State.ActiveMaxS);
            Assert.Equal((FighterState.PlayerTeam, Spec.MaxHp), (p.Players[i].Team, p.Players[i].Hp));
        }

        Assert.Equal(players * 3, p.State.WaveEnemiesAlive);
        Assert.True(p.Boss.IsVanished);
    }

    [Fact]
    public void Start_UsesEachPlayersOwnSpec()
    {
        var p = new Party(5f, Spec, FighterSpec.ForWeapon(WeaponKind.Bow) with { MaxHp = 123 });
        Assert.Equal((Spec.MaxHp, 123), (p.Players[0].Hp, p.Players[1].Hp));
        Assert.Equal(WeaponKind.Bow, p.Rules.Specs[1].Weapon);
    }

    // ---- 2. 敵のターゲット ----

    [Theory]
    [InlineData(10f, 20f, Left)]
    [InlineData(20f, 10f, Left)]
    [InlineData(4f, 17f, Right)]
    [InlineData(9.5f, 17.5f, Left)]
    [InlineData(17.5f, 9.5f, Right)]
    public void Minion_ChasesNearestPlayer_LowerIndexOnTie(float firstS, float secondS, InputButtons expected)
    {
        var p = new Party(2) { AiEnabled = true };
        (p.Players[0].S, p.Players[1].S) = (firstS, secondS);
        p.Ai[0].Alerted = true;
        p.Minion.S = 13.5f;
        Assert.Equal(expected, p.Hold(1).Minion.PrevButtons);
    }

    [Fact]
    public void Minion_IgnoresDefeatedPlayer()
    {
        var p = new Party(2) { AiEnabled = true };
        (p.Players[0].S, p.Players[1].S) = (11f, 20f);
        p.Ai[0].Alerted = true;
        Assert.Equal(Right, p.Defeat(0).Hold(1).Minion.PrevButtons);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Minion_ChasesAfterProjectileHit_FromOutsideDetection(int minionFacing)
    {
        // 5.5m 離れた弓の射撃。敵が背を向けていても、当たれば気づく。
        var p = new Party(8f, FighterSpec.ForWeapon(WeaponKind.Bow)) { AiEnabled = true };
        p.Minion.Facing = minionFacing;
        p.Hold(60);
        Assert.False(p.Ai[0].Alerted);
        Assert.Equal((13.5f, None), (p.Minion.S, p.Minion.PrevButtons));

        p.Hold(1, AttackX).Hold(60);

        Assert.NotEqual(0, p.Minion.LastHitAttackId);
        Assert.True(p.Ai[0].Alerted);
        var hitS = p.Minion.S;
        p.Hold(60);
        Assert.True(p.Minion.S < hitS - 1f);

        // もう1体は撃たれていないので、気づかないまま。
        Assert.False(p.Ai[1].Alerted);
        Assert.Equal(17.5f, p.Fighters[p.Rules.FirstMinionIndex + 1].S);
    }

    [Fact]
    public void Boss_ChasesNearestLivingPlayer()
    {
        var p = new Party(3) { AiEnabled = true }.SkipToBossFight();
        p.Boss.S = 50f;
        (p.Players[0].S, p.Players[1].S, p.Players[2].S) = (57f, 47.5f, 40f);
        (p.BossAi.AttackCooldown, p.BossAi.DashStep) = (100, 0);
        Assert.Equal(Left, p.Hold(1).Boss.PrevButtons);

        p.Boss.S = 50f;
        p.Defeat(1).BossAi.DashStep = 0;
        Assert.Equal(Right, p.Hold(1).Boss.PrevButtons);
    }

    [Fact]
    public void SpawnedEnemies_FaceNearestPlayer()
    {
        var p = new Party(2).DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        (p.Players[0].S, p.Players[1].S) = (20f, 33f);
        p.UntilPhase(DungeonPhase.Wave2);

        // 左のプレイヤーは次のエリアへ入る前の位置 (20) にいるので、2人の中間の 26.5 を境に向きが変わる。
        var minions = p.Fighters.Skip(p.Rules.FirstMinionIndex).Take(p.Rules.MinionCount).ToArray();
        Assert.Equal(minions.Select(f => f.S < 26.5f || f.S >= 33f ? -1 : 1), minions.Select(f => f.Facing));
        Assert.Equal([-1, 1], minions.Select(f => f.Facing).Distinct());
    }

    [Fact]
    public void Players_NeverHitEachOther()
    {
        var p = new Party(2);
        p.Players[1].S = p.Players[0].S + 1f;
        p.Hold(1, AttackZ, AttackX).Hold(60);
        Assert.Equal((Spec.MaxHp, Spec.MaxHp), (p.Players[0].Hp, p.Players[1].Hp));
        Assert.Equal(0, p.State.MaxCombo);
    }

    // ---- 3. 敗北・記録 ----

    [Fact]
    public void Game_ContinuesUntilEveryPlayerIsDefeated()
    {
        var p = new Party(4);
        for (var i = 0; i < 3; i++)
        {
            p.Defeat(i).Hold(200);
            Assert.Equal(DungeonPhase.Wave1, p.State.Phase);
            Assert.True(p.Players[i].IsVanished);
        }

        // 最後の1人はまだ操作できる。
        var s = p.Players[3].S;
        Assert.True(p.Hold(30, None, None, None, Right).Players[3].S > s);
        Assert.Equal(DungeonPhase.GameOver, p.Defeat(3).Hold(1).State.Phase);
    }

    [Fact]
    public void DefeatedPlayer_DoesNotComeBackInNextArea()
    {
        var p = new Party(2).Defeat(1).SkipToBossFight();
        Assert.True(p.Players[1].IsVanished);
        Assert.Equal(DungeonPhase.StageClear, p.DefeatWave().Hold(1).State.Phase);
    }

    [Fact]
    public void Records_UseBestComboAndTotalDamage()
    {
        var p = new Party(2);
        (p.Players[0].S, p.Players[1].S) = (5f, 12.3f);
        p.Hold(1, None, AttackZ);
        while (p.Players[1].ActiveMove != MoveId.None)
        {
            p.Hold(1);
        }

        Assert.Equal((0, 1), (p.Players[0].ComboCount, p.Players[1].ComboCount));
        Assert.Equal(1, p.State.MaxCombo);

        // 2人のちょうど間で強撃を出し、両方へ同時に当てる。
        (p.Players[0].S, p.Players[1].S, p.Minion.S) = (5f, 5.7f, 6.7f);
        p.Minion = p.Minion with
        {
            Facing = -1, Locomotion = Loco.Attack, ActiveMove = MoveId.EnemyHeavySa, MoveTick = 1, AttackInstanceId = 50, HitstopTimer = 0,
        };
        p.Hold(60);
        var damage = p.Rules.Specs[p.Rules.FirstMinionIndex].Moves[MoveId.EnemyHeavySa].Hitbox.Damage;
        Assert.Equal((Spec.MaxHp - damage, Spec.MaxHp - damage), (p.Players[0].Hp, p.Players[1].Hp));
        Assert.Equal(damage * 2, p.State.DamageTaken);
    }

    // ---- 4. エリア進行 ----

    [Fact]
    public void AnyLivingPlayer_TriggersNextArea_AndOthersArePulledIn()
    {
        var p = new Party(4).DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        p.Players[2].S = DungeonRules.Wave2TriggerS;
        p.Hold(1);
        Assert.Equal(DungeonPhase.Wave2, p.State.Phase);

        // 置いていかれた人も、次のエリアの中へ入る。
        p.Hold(1);
        Assert.All(p.Players.ToArray(), f => Assert.InRange(f.S, DungeonRules.Area2MinS, DungeonRules.Area2MaxS));

        p.DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
        p.Players[3].S = DungeonRules.BossTriggerS;
        Assert.Equal(DungeonPhase.BossIntro, p.Hold(1).State.Phase);
        p.UntilPhase(DungeonPhase.BossFight);
        Assert.All(p.Players.ToArray(), f => Assert.InRange(f.S, DungeonRules.BossAreaMinS, StageMap.MaxS));
    }

    [Fact]
    public void DefeatedPlayer_DoesNotTriggerNextArea()
    {
        var p = new Party(2).DefeatWave().UntilPhase(DungeonPhase.GoToWave2).Defeat(1);
        p.Players[1].S = DungeonRules.Wave2TriggerS + 1f;
        Assert.Equal(DungeonPhase.GoToWave2, p.Hold(30).State.Phase);
    }

    [Fact]
    public void BossIntro_IgnoresEveryPlayersInput()
    {
        var p = new Party(2).DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        p.Players[0].S = DungeonRules.Wave2TriggerS;
        p.UntilPhase(DungeonPhase.Wave2).DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
        (p.Players[0].S, p.Players[1].S) = (DungeonRules.BossTriggerS, 45f);
        p.UntilPhase(DungeonPhase.BossIntro).Hold(DungeonRules.BossIntroTicks - 1, Right, AttackZ);
        Assert.Equal((DungeonRules.BossTriggerS, MoveId.None), (p.Players[0].S, p.Players[1].ActiveMove));
    }

    // ---- 5. 互換・決定論 ----

    [Fact]
    public void SingleInputOverload_MatchesSpanOverload()
    {
        var (a, b) = (new Party(1) { AiEnabled = true }, new Party(1) { AiEnabled = true });
        foreach (var input in InputScript.Create(5, 3000))
        {
            a.Step([input]);
            DungeonSim.Step(b.Rules, input, true, b.Fighters, b.Ai, ref b.BossAi, b.Events, ref b.World, ref b.State, b.Projectiles);
        }

        Assert.Equal(a.Fighters, b.Fighters);
        Assert.Equal(a.State, b.State);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void FullParty_IsDeterministic_AndDoesNotAllocate(int players)
    {
        var specs = Enumerable.Range(0, players).Select(i => FighterSpec.ForWeapon((WeaponKind)(i % 3)) with { MaxHp = 5000 }).ToArray();
        var (a, b) = (new Party(5f, specs) { AiEnabled = true }, new Party(5f, specs) { AiEnabled = true });
        var scripts = Enumerable.Range(0, players).Select(i => InputScript.Create(100 + i, 6000)).ToArray();
        Play(a);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Play(b);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        Assert.Equal(a.Fighters, b.Fighters);
        Assert.Equal(a.Ai, b.Ai);
        Assert.Equal(a.Projectiles, b.Projectiles);
        Assert.Equal((a.BossAi, a.World, a.State), (b.BossAi, b.World, b.State));
        Assert.True(a.State.TotalEnemiesDefeated > 0);
        Assert.True(a.State.DamageTaken > 0);

        void Play(Party party)
        {
            Span<InputFrame> inputs = stackalloc InputFrame[players];
            for (var tick = 0; tick < scripts[0].Length; tick++)
            {
                for (var i = 0; i < players; i++)
                {
                    inputs[i] = scripts[i][tick];
                }

                party.Step(inputs);
            }
        }
    }

    [Fact]
    public void HitHistory_KeepsEveryEnemyOfFullParty()
    {
        var rules = new Party(DungeonRules.MaxPlayers).Rules;
        var enemies = Enumerable.Range(rules.FirstMinionIndex, rules.TotalFighterCount - rules.FirstMinionIndex).ToArray();
        var history = new HitHistory();
        foreach (var enemy in enemies)
        {
            history.Add(new HitRecord(enemy, 1, 0));
        }

        Assert.All(enemies, enemy => Assert.True(history.Contains(new HitRecord(enemy, 1, 0))));
    }

    [Fact]
    public void HitHistory_KeepsMeleeAndProjectileOfFourAttackers()
    {
        // 飛び道具は、近接とは別の攻撃者番号で記録される。
        int[] attackers = [1, 2, 3, 4, .. Enumerable.Range(1, 4).Select(i => CombatWorld.MaxFighters + i)];
        var history = new HitHistory();
        foreach (var attacker in attackers)
        {
            history.Add(new HitRecord(attacker, 1, 0));
        }

        history.Add(new HitRecord(3, 2, 0));
        Assert.All(attackers.Where(a => a != 3), a => Assert.True(history.Contains(new HitRecord(a, 1, 0))));
        Assert.True(history.Contains(new HitRecord(3, 2, 0)));
        Assert.False(history.Contains(new HitRecord(3, 1, 0)));
    }
}
