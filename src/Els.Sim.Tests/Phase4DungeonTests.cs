using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

public class Phase4DungeonTests
{
    private const int Boss = DungeonRules.Boss;
    private static readonly FighterSpec Spec = FighterSpec.Default;
    private static readonly FighterSpec BossSpec = FighterSpec.BossDefault;
    private static readonly MoveTable Moves = Spec.Moves;

    /// <summary>本編と同じ足場の並び。</summary>
    private static readonly LineMap StageMap = new(1f, 59f, 0f,
    [
        new(8f, 14f, 2.3f), new(12f, 18f, 4.6f), new(24f, 27f, 2.3f), new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f), new(44f, 54f, 2.3f), new(46f, 52f, 4.6f),
    ]);

    private static readonly DungeonRules Rules = new(StageMap, Spec);

    private sealed record Snapshot(
        FighterState[] Fighters, EnemyAiState[] Ai, BossAiState BossAi, WorldState World, DungeonState State);

    /// <summary>ダンジョンを通しで進める実行器。</summary>
    private sealed class Run
    {
        public readonly FighterState[] Fighters = new FighterState[DungeonRules.FighterCount];
        public readonly FighterEvents[] Events = new FighterEvents[DungeonRules.FighterCount];
        private readonly EnemyAiState[] _ai = new EnemyAiState[DungeonRules.SoloMinionCount];
        private BossAiState _bossAi;
        public WorldState World;
        public DungeonState State;

        public Run(float playerS = 5f) => DungeonSim.Start(Rules, playerS, Fighters, _ai, out _bossAi, out World, out State);

        public bool AiEnabled { get; init; }

        public ref FighterState Player => ref Fighters[DungeonRules.Player];

        public ref FighterState BossFighter => ref Fighters[Boss];

        public IEnumerable<FighterState> LivingMinions =>
            Fighters.Skip(DungeonRules.FirstMinion).Take(DungeonRules.SoloMinionCount).Where(f => !f.IsDefeated);

        public void Step(InputFrame input) =>
            DungeonSim.Step(Rules, input, AiEnabled, Fighters, _ai, ref _bossAi, Events, ref World, ref State);

        public Run Hold(InputButtons buttons, int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
            {
                Step(new InputFrame(buttons));
            }

            return this;
        }

        public Run Until(Func<Run, bool> condition, InputButtons buttons = None, int limit = 1200)
        {
            for (var i = 0; i < limit; i++)
            {
                if (condition(this))
                {
                    return this;
                }

                Hold(buttons);
            }

            throw new Xunit.Sdk.XunitException($"{limit}ティック以内に条件が成立しませんでした: {State} / {Player}");
        }

        public Run UntilPhase(DungeonPhase phase, InputButtons buttons = None) => Until(r => r.State.Phase == phase, buttons);

        /// <summary>生きている敵をその場に倒す。消えるまでの待ちは通常どおり始まる。</summary>
        public Run DefeatWave()
        {
            for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
            {
                if (!Fighters[i].IsDefeated)
                {
                    Fighters[i].Hp = 0;
                    Fighters[i].Locomotion = Loco.Down;
                    Fighters[i].DownTimer = Rules.Specs[i].RespawnFrames;
                }
            }

            return this;
        }

        /// <summary>プレイヤーだけを飛ばして、ボス戦の開始まで進める。</summary>
        public Run SkipToBossFight()
        {
            DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
            Player.S = DungeonRules.Wave2TriggerS;
            UntilPhase(DungeonPhase.Wave2).DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
            Player.S = DungeonRules.BossTriggerS;
            return UntilPhase(DungeonPhase.BossFight);
        }

        public Snapshot Save() => new([.. Fighters], [.. _ai], _bossAi, World, State);

        public void Load(Snapshot saved)
        {
            saved.Fighters.CopyTo(Fighters, 0);
            saved.Ai.CopyTo(_ai, 0);
            _bossAi = saved.BossAi;
            World = saved.World;
            State = saved.State;
        }

        public void AssertSame(Snapshot expected)
        {
            Assert.Equal(expected.Fighters, Fighters);
            Assert.Equal(expected.Ai, _ai);
            Assert.Equal(expected.BossAi, _bossAi);
            Assert.Equal(expected.World, World);
            Assert.Equal(expected.State, State);
        }
    }

    /// <summary>ボス(1番)とプレイヤー(0番)だけを、入力を直接与えて戦わせる実行器。</summary>
    private sealed class Duel(float playerS, float bossS)
    {
        private static readonly LineMap Map = new(0f, 60f, 0f);
        private static readonly FighterSpec[] Specs = [Spec, BossSpec];
        public readonly FighterEvents[] Events = new FighterEvents[2];
        public readonly FighterState[] Fighters =
        [
            FighterState.CreateGrounded(Map, playerS, Spec),
            FighterState.CreateGrounded(Map, bossS, BossSpec, playerS < bossS ? -1 : 1, FighterState.EnemyTeam),
        ];
        private WorldState _world = new();

        public ref FighterState Player => ref Fighters[0];

        public ref FighterState BossFighter => ref Fighters[1];

        public Duel Hold(InputButtons player = None, InputButtons boss = None, int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
            {
                CombatWorld.Step(Fighters, [new InputFrame(player), new InputFrame(boss)], Specs, Map, Events, ref _world);
            }

            return this;
        }

        public Duel Until(Func<Duel, bool> condition, int limit = 200)
        {
            for (var i = 0; i < limit && !condition(this); i++)
            {
                Hold();
            }

            Assert.True(condition(this));
            return this;
        }
    }

    // ---- 1. ウェーブ1 → ウェーブ2 ----

    [Fact]
    public void Start_SpawnsWave1_InsideLockedArea()
    {
        var r = new Run();
        Assert.Equal(DungeonPhase.Wave1, r.State.Phase);
        Assert.Equal((1f, 22f), (r.State.ActiveMinS, r.State.ActiveMaxS));
        Assert.Equal(2, r.State.WaveEnemiesAlive);
        Assert.Equal([13.5f, 17.5f], r.LivingMinions.Select(f => f.S));
        Assert.True(r.BossFighter.IsVanished);
    }

    [Fact]
    public void AreaLock_StopsPlayerAndEnemiesAtBarrier()
    {
        var r = new Run(20f);
        r.Hold(Right).Hold(None).Hold(Right, 120);
        Assert.Equal(22f, r.Player.S);
        Assert.Equal(DungeonPhase.Wave1, r.State.Phase);

        // 吹き飛ばされた敵も越えられない。
        r.Fighters[2].S = 21.5f;
        r.Fighters[2].VelS = 30f;
        r.Fighters[2].Locomotion = Loco.Launch;
        r.Fighters[2].Grounded = false;
        r.Fighters[2].VelY = 8f;
        r.Hold(None, 60);
        Assert.True(r.Fighters[2].S <= 22f);

        r.Player.S = 2f;
        r.Hold(Left, 120);
        Assert.Equal(1f, r.Player.S);
    }

    [Fact]
    public void Wave1_ClearsOnlyAfterEveryEnemyVanishes_ThenOpensRightWall()
    {
        var r = new Run();
        r.Fighters[1].Hp = 1;
        r.Fighters[1].S = r.Player.S + 1f;
        r.Hold(AttackZ).Until(x => x.Fighters[1].IsDefeated).Until(x => x.Fighters[1].Locomotion == Loco.Down);
        Assert.Equal((2, 1), (r.State.WaveEnemiesAlive, r.State.TotalEnemiesDefeated));

        // 倒れてからちょうど45Fで消え、復帰はしない。
        r.Hold(None, DungeonRules.VanishTicks - 1);
        Assert.False(r.Fighters[1].IsVanished);
        r.Hold(None);
        Assert.True(r.Fighters[1].IsVanished);
        Assert.Equal((DungeonPhase.Wave1, 1), (r.State.Phase, r.State.WaveEnemiesAlive));

        r.DefeatWave().Hold(None, DungeonRules.VanishTicks);
        Assert.Equal((DungeonPhase.GoToWave2, 0, 0), (r.State.Phase, r.State.PhaseTicks, r.State.WaveEnemiesAlive));
        Assert.Equal((1f, 41f), (r.State.ActiveMinS, r.State.ActiveMaxS));
        r.Hold(None, 300);
        Assert.All(r.Fighters.Skip(1), f => Assert.True(f.IsVanished));
    }

    [Fact]
    public void Wave2_StartsAtTrigger_LocksAreaAndSpawnsThree()
    {
        var r = new Run().DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        r.Player.S = 22.5f;
        r.Hold(None, 10);
        Assert.Equal(DungeonPhase.GoToWave2, r.State.Phase);

        r.UntilPhase(DungeonPhase.Wave2, Right);
        Assert.True(r.Player.S >= DungeonRules.Wave2TriggerS);
        Assert.Equal((20f, 41f), (r.State.ActiveMinS, r.State.ActiveMaxS));
        Assert.Equal(3, r.State.WaveEnemiesAlive);
        Assert.Equal([(30f, 0f), (35.5f, 0f), (25.5f, 2.3f)], r.LivingMinions.Select(f => (f.S, f.Y)));

        // 足場の上の敵は、そのまま立っていられる。戻ることもできない。
        r.Hold(Left, 180);
        Assert.Equal(20f, r.Player.S);
        Assert.Equal((2.3f, true), (r.Fighters[3].Y, r.Fighters[3].Grounded));
    }

    // ---- 2. ウェーブ2 → ボス ----

    [Fact]
    public void Wave2_Clear_OpensWay_ThenBossIntroAndFightLockBothSides()
    {
        var r = new Run().DefeatWave().UntilPhase(DungeonPhase.GoToWave2);
        r.Player.S = 23f;
        r.UntilPhase(DungeonPhase.Wave2).DefeatWave().UntilPhase(DungeonPhase.GoToBoss);
        Assert.Equal((20f, StageMap.MaxS), (r.State.ActiveMinS, r.State.ActiveMaxS));

        r.Player.S = 41f;
        r.UntilPhase(DungeonPhase.BossIntro, Right);
        Assert.True(r.Player.S >= DungeonRules.BossTriggerS);
        Assert.Equal((39f, StageMap.MaxS), (r.State.ActiveMinS, r.State.ActiveMaxS));
        Assert.Equal((53f, -1, 2700, 1), (r.BossFighter.S, r.BossFighter.Facing, r.BossFighter.Hp, r.State.WaveEnemiesAlive));

        // 登場演出の60F間は、入力しても動けない。
        var start = r.Player.S;
        r.Hold(Right | AttackZ, DungeonRules.BossIntroTicks - 1);
        Assert.Equal((DungeonPhase.BossIntro, start, MoveId.None), (r.State.Phase, r.Player.S, r.Player.ActiveMove));
        Assert.Equal((53f, MoveId.None), (r.BossFighter.S, r.BossFighter.ActiveMove));
        r.Hold(None);
        Assert.Equal(DungeonPhase.BossFight, r.State.Phase);

        r.Hold(Left, 240);
        Assert.Equal(39f, r.Player.S);
        r.Hold(Right, 1200);
        Assert.True(r.Player.S <= StageMap.MaxS);
        Assert.Equal(DungeonPhase.BossFight, r.State.Phase);
    }

    [Fact]
    public void WithBounds_KeepsPlatforms_AndStaysInsideSource()
    {
        var map = StageMap.WithBounds(-10f, 22f);
        Assert.Equal((1f, 22f), (map.MinS, map.MaxS));
        Assert.Same(StageMap.Platforms, map.Platforms);
        Assert.Equal(22f, map.ClampS(30f));
        Assert.True(map.IsSupported(10f, 2.3f));
        Assert.Throws<ArgumentException>(() => StageMap.WithBounds(30f, 20f));
    }

    // ---- 3. ボスの技 ----

    [Fact]
    public void BossSpec_AndMoves_MatchDesign()
    {
        Assert.True(BossSpec is { IsEnemy: true, IsBoss: true, MaxHp: 2700, WalkSpeed: 3f, DashSpeed: 6.5f });
        Assert.True(BossSpec is { HurtboxWidth: 1.15f, HurtboxHeight: 1.95f, PushboxWidth: 1f, KdMax: 140f });

        AssertMove(MoveId.BossCleaver, 62, (1, 40), (34, 40), (2.8f, 2f), 24, 6, (6.5f, 0f), false);
        AssertMove(MoveId.BossCharge, 72, (1, 54), (40, 54), (2.2f, 1.9f), 32, 7, (9.5f, 6.5f), true);
        AssertMove(MoveId.BossQuake, 78, (1, 56), (46, 54), (5.4f, 2f), 42, 9, (10.5f, 8f), true);
        Assert.Equal((11.5f, 40, 54), (Moves[MoveId.BossCharge].StepSpeed, Moves[MoveId.BossCharge].StepStartTick, Moves[MoveId.BossCharge].StepEndTick));
        Assert.Equal(0f, Moves[MoveId.BossQuake].Hitbox.OffsetS);

        static void AssertMove(
            MoveId id, int total, (int, int) armor, (int, int) active, (float, float) size, int damage, int hitstop, (float, float) knockback, bool down)
        {
            var move = Moves[id];
            var box = move.Hitbox;
            Assert.Equal(
                (total, armor, active, size), (move.TotalTicks, (move.SuperArmorStartTick, move.SuperArmorEndTick), (box.StartTick, box.EndTick), (box.Width, box.Height)));
            Assert.Equal((damage, hitstop, knockback, down), (box.Damage, box.HitstopTicks, (box.KnockbackS, box.LaunchY), box.ForceKnockdown));
        }
    }

    [Theory]
    [InlineData(AttackZ, MoveId.BossCleaver, 2.5f)]
    [InlineData(AttackX, MoveId.BossCharge, 4.5f)]
    [InlineData(Skill1, MoveId.BossQuake, 2.5f)]
    [InlineData(Skill1, MoveId.BossQuake, -2.5f)]
    public void BossMove_HitsOnce_AtItsStartup_AndBlowsPlayerAway(InputButtons button, MoveId id, float distance)
    {
        // 衝撃波だけは、背後（向きと逆）の相手にも同じように当たる。
        var d = new Duel(30f - distance, 30f);
        d.BossFighter.Facing = -1;
        var box = Moves[id].Hitbox;
        d.Hold(boss: button);
        Assert.Equal((id, 1), (d.BossFighter.ActiveMove, d.BossFighter.MoveTick));
        d.Hold(ticks: box.StartTick - 2);
        Assert.Equal((Spec.MaxHp, box.StartTick - 1), (d.Player.Hp, d.BossFighter.MoveTick));

        d.Until(x => (x.Events[0] & FighterEvents.HitReceived) != 0, limit: box.EndTick - box.StartTick + 1);
        Assert.Equal((Spec.MaxHp - box.Damage, box.HitstopTicks), (d.Player.Hp, d.Player.HitstopTimer));
        Assert.Equal(-MathF.Sign(distance) * box.KnockbackS, d.Player.VelS);
        Assert.Equal(box.ForceKnockdown ? Loco.Launch : Loco.Hitstun, d.Player.Locomotion);
        Assert.Equal(box.ForceKnockdown, d.Player.WillKnockdown);

        d.Until(x => x.BossFighter.ActiveMove == MoveId.None);
        Assert.Equal(Spec.MaxHp - box.Damage, d.Player.Hp);
    }

    [Fact]
    public void BossQuake_LeapsAfterCharge_AndLandsExactlyAtImpact()
    {
        var d = new Duel(10f, 30f).Hold(boss: Skill1);
        var peak = 0f;
        for (var tick = 2; tick <= Moves[MoveId.BossQuake].TotalTicks; tick++)
        {
            d.Hold();
            peak = MathF.Max(peak, d.BossFighter.Y);
            Assert.Equal(tick, d.BossFighter.MoveTick);
            Assert.Equal(tick is < 29 or >= 46, d.BossFighter.Grounded);
            Assert.Equal((d.Events[1] & FighterEvents.Landed) != 0, tick == 46);
        }

        // 高く跳ぶが、真上の足場(2.3m)には届かない。
        Assert.InRange(peak, 1.8f, 2.25f);
        Assert.Equal((30f, 0f), (d.BossFighter.S, d.BossFighter.Y));
    }

    [Theory]
    [InlineData(AttackZ, MoveId.BossCleaver)]
    [InlineData(AttackX, MoveId.BossCharge)]
    [InlineData(Skill1, MoveId.BossQuake)]
    public void BossMove_KeepsGoingOnlyWhileArmored(InputButtons button, MoveId id)
    {
        var move = Moves[id];
        for (var tick = 1; tick <= move.TotalTicks; tick++)
        {
            var d = new Duel(10f, 30f).Hold(boss: button).Hold(ticks: tick - 1);
            Assert.Equal(tick, d.BossFighter.MoveTick);
            d.Player = FighterState.CreateGrounded(new LineMap(0f, 60f, 0f), 29f, Spec) with
            {
                S = d.BossFighter.S - 1f, Locomotion = Loco.Attack, ActiveMove = MoveId.Z1, AttackInstanceId = 9,
                MoveTick = Moves[MoveId.Z1].Hitbox.StartTick, InvincibleTimer = 30, Y = d.BossFighter.Y, Grounded = d.BossFighter.Y == 0f,
            };
            var hp = d.BossFighter.Hp;
            var armored = d.BossFighter.IsSuperArmor;
            Assert.Equal(tick >= move.SuperArmorStartTick && tick <= move.SuperArmorEndTick, armored);

            d.Hold();
            var next = tick + 1;
            var survives = next >= move.SuperArmorStartTick && next <= move.SuperArmorEndTick;
            Assert.Equal(hp - Moves[MoveId.Z1].Hitbox.Damage, d.BossFighter.Hp);
            Assert.Equal(survives ? id : MoveId.None, d.BossFighter.ActiveMove);
        }
    }

    [Fact]
    public void BossAi_PicksChargeFromAfar_AndCloseMovesNearby()
    {
        Assert.Contains(MoveId.BossCharge, SimulateAi(5f, BossSpec.MaxHp, 600).Select(m => m.Id));

        var close = SimulateAi(2f, BossSpec.MaxHp, 900);
        Assert.Contains(MoveId.BossCleaver, close.Select(m => m.Id));
        Assert.Contains(MoveId.BossQuake, close.Select(m => m.Id));
        Assert.All(close, m => Assert.True(m.Id == MoveId.BossCharge ? m.Distance > BossAi.CloseRange : m.Distance <= BossAi.CloseRange, $"{m}"));
    }

    [Fact]
    public void BossAi_WhenEnraged_AttacksMoreOften_WithMoreBigMoves()
    {
        var calm = SimulateAi(2f, BossSpec.MaxHp, 1800);
        var enraged = SimulateAi(2f, BossSpec.MaxHp / 2, 1800);
        Assert.True(enraged.Count > calm.Count, $"{calm.Count} -> {enraged.Count}");
        Assert.True(CountBig(enraged) > CountBig(calm), $"{CountBig(calm)} -> {CountBig(enraged)}");

        static int CountBig(List<(MoveId Id, float Distance)> moves) => moves.Count(m => m.Id != MoveId.BossCleaver);
    }

    [Fact]
    public void BossAi_FollowsPlayerOntoPlatform()
    {
        var r = new Run { AiEnabled = true }.SkipToBossFight();
        r.Player.S = 48f;
        r.Player.Y = 4.6f;
        r.Until(x => x.BossFighter is { Grounded: true, Y: 4.6f }, limit: 900);
    }

    /// <summary>動かず倒れないプレイヤーを相手に、ボスAIが出した技と、そのときの距離を集める。</summary>
    private static List<(MoveId Id, float Distance)> SimulateAi(float distance, int bossHp, int ticks)
    {
        var d = new Duel(30f, 30f + distance);
        d.BossFighter.Hp = bossHp;
        var ai = BossAiState.Create();
        var world = new WorldState();
        var moves = new List<(MoveId, float)>();
        for (var i = 0; i < ticks; i++)
        {
            d.Player.Hp = Spec.MaxHp;
            var gap = MathF.Abs(d.Player.S - d.BossFighter.S);
            d.Hold(boss: BossAi.DecideInput(d.BossFighter, d.Player, BossSpec, world, ref ai).Buttons);
            if ((d.Events[1] & FighterEvents.AttackStarted) != 0)
            {
                moves.Add((d.BossFighter.ActiveMove, gap));
            }
        }

        return moves;
    }

    [Theory]
    [InlineData(1351, false)]
    [InlineData(1350, true)]
    [InlineData(1, true)]
    public void BossEnrages_AtHalfHp(int hp, bool enraged)
    {
        var r = new Run().SkipToBossFight();
        Assert.False(r.State.IsBossEnraged);
        r.BossFighter.Hp = hp;
        Assert.Equal(enraged, r.Hold(None).State.IsBossEnraged);
    }

    // ---- 4. 決着 ----

    [Fact]
    public void DefeatingBoss_ClearsStage_StopsClock_AndFixesRank()
    {
        var r = new Run().SkipToBossFight();
        r.BossFighter.Hp = 1;
        r.Player.S = r.BossFighter.S - 1.5f;
        r.Player.Facing = 1;
        r.Hold(AttackZ).UntilPhase(DungeonPhase.StageClear);
        var clear = r.State;
        Assert.True(r.BossFighter.IsDefeated);
        Assert.Equal(DungeonRules.CalculateRank(clear.ElapsedTicks, clear.MaxCombo, clear.DamageTaken), clear.Rank);
        Assert.Equal(1, clear.MaxCombo);
        Assert.False(clear.IsBossEnraged);

        // 決着後は操作を受け付けず、記録もボスも元に戻らない。
        r.Until(x => x.Player.Locomotion == Loco.Idle);
        var s = r.Player.S;
        r.Hold(Right, 600);
        Assert.Equal(s, r.Player.S);
        Assert.Equal(clear with { PhaseTicks = r.State.PhaseTicks }, r.State);
        Assert.True(r.BossFighter.IsVanished);
    }

    [Theory]
    [InlineData(60, 30, 0, DungeonRank.S)]
    [InlineData(75, 25, 150, DungeonRank.S)]
    [InlineData(100, 15, 100, DungeonRank.A)]
    [InlineData(150, 10, 200, DungeonRank.B)]
    [InlineData(400, 3, 290, DungeonRank.C)]
    public void Rank_DependsOnTimeComboAndDamage(int seconds, int combo, int damage, DungeonRank expected) =>
        Assert.Equal(expected, DungeonRules.CalculateRank(seconds * 60, combo, damage));

    [Fact]
    public void PlayerDefeat_IsGameOver_AndPlayerStaysDown()
    {
        var r = new Run(10f) { AiEnabled = true };
        r.Player.Hp = 1;
        r.UntilPhase(DungeonPhase.GameOver);
        Assert.Equal(1, r.State.DamageTaken);
        Assert.Equal((1f, 22f), (r.State.ActiveMinS, r.State.ActiveMaxS));
        var elapsed = r.State.ElapsedTicks;
        r.Hold(Right, 600);
        Assert.Equal((DungeonPhase.GameOver, elapsed, 0), (r.State.Phase, r.State.ElapsedTicks, r.Player.Hp));
        Assert.Equal(Loco.Down, r.Player.Locomotion);
    }

    [Fact]
    public void PlayerDefeat_WinsOverSimultaneousBossDefeat()
    {
        var r = new Run().SkipToBossFight();
        r.BossFighter.Hp = 0;
        r.Player.Hp = 0;
        Assert.Equal(DungeonPhase.GameOver, r.Hold(None).State.Phase);
    }

    // ---- 5. 決定論 ----

    [Fact]
    public void FullDungeon_IsClearable_AndDeterministic()
    {
        var (a, b) = (new Run { AiEnabled = true }, new Run { AiEnabled = true });
        var (inputs, phases) = Play(a);
        Assert.Equal(DungeonPhase.StageClear, a.State.Phase);
        Assert.Equal(6, a.State.TotalEnemiesDefeated);
        Assert.Equal(
            [
                DungeonPhase.Wave1, DungeonPhase.GoToWave2, DungeonPhase.Wave2, DungeonPhase.GoToBoss,
                DungeonPhase.BossIntro, DungeonPhase.BossFight, DungeonPhase.StageClear,
            ],
            phases);

        foreach (var input in inputs)
        {
            b.Step(input);
        }

        b.AssertSame(a.Save());
    }

    [Fact]
    public void FullDungeon_RollbackMatches()
    {
        var run = new Run { AiEnabled = true };
        var history = new List<Snapshot> { run.Save() };
        var (inputs, _) = Play(run, history);
        for (var start = 0; start + 8 < history.Count; start++)
        {
            run.Load(history[start]);
            for (var i = 0; i < 8; i++)
            {
                run.Step(inputs[start + i]);
            }

            run.AssertSame(history[start + 8]);
        }
    }

    [Fact]
    public void FullDungeon_StepDoesNotAllocate()
    {
        var run = new Run { AiEnabled = true };
        var start = run.Save();
        var inputs = Play(run).Inputs.ToArray();
        run.Load(start);
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var input in inputs)
        {
            run.Step(input);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(DungeonPhase.StageClear, run.State.Phase);
    }

    /// <summary>最寄りの敵へ向かって連携を出し続ける、簡単な自動操作で最後まで進める。</summary>
    private static (List<InputFrame> Inputs, List<DungeonPhase> Phases) Play(Run run, List<Snapshot>? history = null)
    {
        var inputs = new List<InputFrame>();
        var phases = new List<DungeonPhase> { run.State.Phase };
        for (var tick = 0; tick < 60 * 240 && !run.State.IsFinished; tick++)
        {
            var input = new InputFrame(Decide(run, tick));
            run.Step(input);
            inputs.Add(input);
            history?.Add(run.Save());
            if (phases[^1] != run.State.Phase)
            {
                phases.Add(run.State.Phase);
            }
        }

        return (inputs, phases);
    }

    private static InputButtons Decide(Run run, int tick)
    {
        var player = run.Player;
        var target = run.Fighters.Skip(1).Where(f => !f.IsDefeated).OrderBy(f => MathF.Abs(f.S - player.S)).Cast<FighterState?>().FirstOrDefault();
        if (target is not { } enemy)
        {
            return Right;
        }

        var dx = enemy.S - player.S;
        var toward = dx >= 0f ? Right : Left;
        if (MathF.Abs(enemy.Y - player.Y) > 1.2f && enemy.Grounded && player.Grounded)
        {
            return MathF.Abs(dx) > 0.8f ? toward : tick % 2 == 0 ? None : enemy.Y > player.Y ? Jump : Down;
        }

        // 大技の溜めを見たら、跳んで逃げる。
        if (enemy is { ActiveMove: MoveId.BossQuake or MoveId.BossCharge or MoveId.EnemyHeavySa, MoveTick: < 22 } && player.Locomotion != Loco.Attack)
        {
            return (dx >= 0f ? Left : Right) | (tick % 2 == 0 ? Jump : None);
        }

        if (MathF.Abs(dx) > 1.6f)
        {
            return toward;
        }

        return tick % 4 != 0 ? None
            : player.Mp >= 100f && player.SkillCd1 == 0 ? Skill2 | toward
            : AttackZ | (player.Facing * dx < 0f ? toward : None);
    }
}
