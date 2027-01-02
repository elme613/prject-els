using System.Reflection;
using static Els.Sim.InputButtons;
using Loco = Els.Sim.FighterLocomotionState;

namespace Els.Sim.Tests;

/// <summary>1-1〜3-8 とエリアボスの進行、ルート分岐、ステージギミックの検証。</summary>
public class Phase5WorldStructureTests
{
    /// <summary>本編と同じ足場の並び。</summary>
    private static readonly LineMap StageMap = new(1f, 59f, 0f,
    [
        new(8f, 14f, 2.3f), new(12f, 18f, 4.6f), new(24f, 27f, 2.3f), new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f), new(44f, 54f, 2.3f), new(46f, 52f, 4.6f),
    ]);

    private sealed class Run
    {
        public readonly RunRules Rules;
        public readonly RunSnapshot State = new();
        public readonly FighterEvents[] Events = new FighterEvents[RunRules.FighterCount];

        public Run(uint seed = 1, FighterSpec? spec = null)
        {
            Rules = new RunRules(StageMap, spec ?? FighterSpec.Default);
            RunSim.Start(Rules, seed, State);
        }

        public ref RunState Now => ref State.Run;

        public ref FighterState Player => ref State.Fighters[RunRules.Player];

        public ref FighterState Boss => ref State.Fighters[RunRules.Boss];

        public FighterSpec BossSpec => Rules.GetSpecs(State.Run)[RunRules.Boss];

        public Run Step(InputButtons buttons = None, int ticks = 1, bool ai = false)
        {
            for (var i = 0; i < ticks; i++)
            {
                RunSim.Step(Rules, State, new InputFrame(buttons), Events, ai);
            }

            return this;
        }

        /// <summary>登場演出があれば終わらせ、残りの敵をその場に倒す。</summary>
        public Run Clear()
        {
            if (Now.Phase == RunPhase.BossIntro)
            {
                Step(None, DungeonRules.BossIntroTicks);
            }

            foreach (ref var enemy in State.Fighters.AsSpan(RunRules.FirstMinion))
            {
                if (!enemy.IsDefeated)
                {
                    (enemy.Hp, enemy.Locomotion, enemy.DownTimer) = (0, Loco.Down, 1);
                }
            }

            return Step();
        }

        /// <summary>突破の直後から WIPEOUT 演出を終わらせる。途中でカードが出ないことを確かめる。</summary>
        public Run Wipeout()
        {
            Assert.Equal((RunPhase.Intermission, RunSubPhase.WipeoutTransition), (Now.Phase, Now.SubPhase));
            var floor = Now.Floor;
            Step(Right | AttackZ, RunRules.WipeoutTicks - 1);
            Assert.Equal((RunSubPhase.WipeoutTransition, floor), (Now.SubPhase, Now.Floor));
            return Step();
        }

        /// <summary>並んでいる先頭のカードを取る。スキルの並ぶ枠は飛ばす。</summary>
        /// <param name="card">指定すれば、先頭をそのカードに差し替える。</param>
        public Run Draft(UpgradeId card = UpgradeId.None)
        {
            Assert.True(Now.IsAwaitingDraft);
            if (card != UpgradeId.None)
            {
                (Now.Draft0, Now.DraftSkill0) = (card, 0);
            }

            Assert.True(RunSim.ChooseDraft(Rules, State, Now.Draft0 == UpgradeId.None ? 1 : 0));
            return this;
        }

        public Run Jump(int chapter, int stage, bool isAreaBoss = false)
        {
            Assert.True(RunSim.DebugJumpToStage(Rules, State, chapter, stage, isAreaBoss));
            return this;
        }

        /// <summary>エリアボス戦を始め、指定した種類のギミックの予告が出るまで進める。</summary>
        public Run StartGimmick(StageHazardKind kind)
        {
            Jump(3, 8, isAreaBoss: true).Step(None, DungeonRules.BossIntroTicks);
            Now.Seed = 1;
            State.Gimmick.Count = kind == StageHazardKind.GroundWave ? 0 : 1;
            State.Gimmick.Timer = 1;
            Step(ai: true);
            Assert.Equal(kind, State.Hazards[0].Kind);
            return this;
        }

        public void PlacePlayer(float s, float y) =>
            Player = FighterState.CreateGrounded(Rules.GetActiveMap(Now), s, Rules.GetSpecs(Now)[0]) with { Y = y, Tick = Player.Tick };
    }

    // ---- 1. 進行 ----

    [Fact]
    public void FirstStage_LeadsToWipeout_ThenDraft_ThenRouteChoice()
    {
        var r = new Run();
        Assert.Equal(("1-1", NodeKind.Battle, RunPhase.Combat, 2), (r.Now.StageLabel, r.Now.Node, r.Now.Phase, r.Now.EnemiesAlive));
        Assert.False(RunSim.ChooseRoute(r.Rules, r.State, 0));
        r.Clear().Wipeout();
        Assert.Equal((true, false, 0), (r.Now.IsAwaitingDraft, r.Now.IsAwaitingRoute, r.Now.RouteCount));
        Assert.False(RunSim.ChooseRoute(r.Rules, r.State, 0));
        r.Draft();
        Assert.Equal((true, false, 1), (r.Now.IsAwaitingRoute, r.Now.IsAwaitingDraft, r.Now.Cards.Total));
        Assert.False(RunSim.ChooseDraft(r.Rules, r.State, 0));
        Assert.Equal(3, r.Now.RouteCount);

        var paused = r.State.ComputeChecksum();
        Assert.Equal(paused, r.Step(Right, 20, ai: true).State.ComputeChecksum());
        Assert.False(RunSim.ChooseRoute(r.Rules, r.State, -1));
        Assert.False(RunSim.ChooseRoute(r.Rules, r.State, r.Now.RouteCount));
        Assert.Equal(paused, r.State.ComputeChecksum());

        var node = r.Now.GetRouteNode(1);
        Assert.True(RunSim.ChooseRoute(r.Rules, r.State, 1));
        Assert.Equal(("1-2", node), (r.Now.StageLabel, r.Now.Node));
        Assert.Equal(0, r.Now.RouteCount);
    }

    [Fact]
    public void Routes_AreDistinct_Deterministic_AndOfferEveryKind()
    {
        var seen = new HashSet<NodeKind>();
        for (var seed = 0u; seed < 60; seed++)
        {
            var kinds = Roll(seed);
            Assert.Equal(kinds, Roll(seed));
            Assert.Equal(3, kinds.Distinct().Count());
            Assert.All(kinds, k => Assert.True(k is NodeKind.Battle or NodeKind.EliteBoss || k.IsSpecial()));
            seen.UnionWith(kinds);
        }

        Assert.Equal(5, seen.Count);

        static NodeKind[] Roll(uint seed)
        {
            var r = new Run(seed).Clear().Wipeout().Draft();
            return [.. Enumerable.Range(0, r.Now.RouteCount).Select(i => r.Now.GetRouteNode(i)!.Value)];
        }
    }

    [Theory]
    [InlineData(NodeKind.Battle, 400)]
    [InlineData(NodeKind.EliteBoss, 650)]
    [InlineData(NodeKind.Rest, 400)]
    [InlineData(NodeKind.Event, 400)]
    [InlineData(NodeKind.Shop, 400)]
    public void Node_GivesDraftOnlyAfterCombat_ThenRouteChoice(NodeKind node, int expectedHp)
    {
        var r = new Run();
        r.Player.Hp = 400;
        r.Clear().Wipeout().Draft(UpgradeId.PowerCrest);
        r.Now.Route0 = node;
        Assert.True(RunSim.ChooseRoute(r.Rules, r.State, 0));
        if (node.IsSpecial())
        {
            Assert.Equal((true, 0), (r.Now.IsInSpecialNode, r.Now.EnemiesAlive));
            var paused = r.State.ComputeChecksum();
            Assert.Equal(paused, r.Step(Right, 20, ai: true).State.ComputeChecksum());
            Assert.True(RunSim.CompleteSpecialNode(r.Rules, r.State));
        }
        else
        {
            // 精鋭戦は通常戦と同じ数の雑魚に、最奥の精鋭ボスが加わる。
            var isElite = node == NodeKind.EliteBoss;
            Assert.Equal((isElite ? RunPhase.BossIntro : RunPhase.Combat, isElite ? 3 : 2), (r.Now.Phase, r.Now.EnemiesAlive));
            Assert.True(!isElite || (r.Boss.Hp == 2808 && r.Boss.S > r.Now.ActiveMaxS - 4f), $"精鋭ボスが最奥にいません: {r.Boss.S}");
            Assert.False(RunSim.CompleteSpecialNode(r.Rules, r.State));
            r.Clear().Wipeout();
            Assert.True(r.Now.IsAwaitingDraft);
            r.Draft(UpgradeId.PowerCrest);
        }

        Assert.True(r.Now.IsAwaitingRoute);
        Assert.Equal(("1-2", node.IsSpecial() ? 1 : 2), (r.Now.StageLabel, r.Now.Cards.Total));
        Assert.Equal((expectedHp, node == NodeKind.Event ? 15 : 0), (r.Player.Hp, r.Now.BonusShards));
    }

    [Theory]
    [InlineData(NodeKind.Battle)]
    [InlineData(NodeKind.EliteBoss)]
    [InlineData(NodeKind.Rest)]
    public void Stage7_LeadsToLargeBoss_ThenNextChapter(NodeKind node)
    {
        var r = new Run();
        Assert.True(RunSim.DebugJumpToRoute(r.Rules, r.State, 1, 6));
        r.Now.Route0 = node;
        Assert.True(RunSim.ChooseRoute(r.Rules, r.State, 0));
        Assert.Equal("1-7", r.Now.StageLabel);
        LeaveStage(r);
        Assert.Equal(("1-8", NodeKind.LargeBoss, RunPhase.BossIntro, 8640), (r.Now.StageLabel, r.Now.Node, r.Now.Phase, r.Boss.Hp));
        Assert.Equal((1, node.IsSpecial() ? 0 : 1), (r.Now.EnemiesAlive, r.Now.Cards.Total));
        Assert.Equal((1.55f, 2.65f, 1.35f, 180f), (r.BossSpec.HurtboxWidth, r.BossSpec.HurtboxHeight, r.BossSpec.PushboxWidth, r.BossSpec.KdMax));

        r.Clear().Wipeout().Draft();
        Assert.Equal(("2-1", NodeKind.Battle, RunPhase.Combat), (r.Now.StageLabel, r.Now.Node, r.Now.Phase));
    }

    [Fact]
    public void Stages_GetLonger_AndMoreCrowded_TowardTheEnd()
    {
        var r = new Run();
        Assert.Equal([20f, 20f, 20f, 20f, 28f, 28f, 28f, 20f], Stages(1, GetLength));
        Assert.Equal([30f, 30f, 30f, 30f, 40f, 40f, 40f, 20f], Stages(2, GetLength));
        Assert.Equal([42f, 42f, 42f, 42f, 52f, 52f, 52f, 20f], Stages(3, GetLength));
        Assert.Equal([2, 2, 2, 3, 3, 3, 4, 0], Stages(1, CountMinions));
        Assert.Equal([3, 3, 3, 4, 4, 4, 5, 0], Stages(2, CountMinions));
        Assert.Equal([4, 4, 5, 5, 6, 6, 7, 0], Stages(3, CountMinions));
        Assert.Equal(14.5f, GetLength(r.Jump(3, 8, isAreaBoss: true)));

        static float GetLength(Run r) => r.Now.ActiveMaxS - r.Now.ActiveMinS;
        static int CountMinions(Run r) => GetMinions(r).Length;
        IEnumerable<T> Stages<T>(int chapter, Func<Run, T> get) =>
            [.. Enumerable.Range(1, RunRules.StagesPerChapter).Select(stage => get(r.Jump(chapter, stage)))];
    }

    private static FighterState[] GetMinions(Run r) =>
        [.. r.State.Fighters.Skip(RunRules.FirstMinion).Take(RunRules.MinionCount).Where(f => !f.IsVanished)];

    [Theory]
    [InlineData(NodeKind.Battle)]
    [InlineData(NodeKind.EliteBoss)]
    public void BattleStages_StayOnLine_AndSpreadMinionsEvenly(NodeKind node)
    {
        var r = new Run();
        for (var chapter = 1; chapter <= RunRules.ChapterCount; chapter++)
        {
            for (var stage = 2; stage < RunRules.StagesPerChapter; stage++)
            {
                Assert.True(RunSim.DebugJumpToRoute(r.Rules, r.State, chapter, stage - 1));
                r.Now.Route0 = node;
                Assert.True(RunSim.ChooseRoute(r.Rules, r.State, 0));
                var (min, max) = (r.Now.ActiveMinS, r.Now.ActiveMaxS);
                Assert.True(min >= 1f && max <= 58f, $"{r.Now.StageLabel}: {min}..{max}");

                // 入口では気づかれず、どの雑魚も同じ間隔で、奥の端かボスの手前まで並ぶ。
                var s = GetMinions(r).Select(f => f.S).ToArray();
                var gaps = s.Zip(s.Skip(1), (a, b) => b - a).ToArray();
                Assert.True(s[0] - r.Player.S > EnemyAi.DetectionRange);
                Assert.True(gaps.Min() > 1f && gaps.Max() - gaps.Min() < 0.01f);
                var end = node == NodeKind.EliteBoss ? r.Boss.S : max;
                Assert.InRange(end - s[^1], 1f, gaps[0] + 1f);
            }
        }
    }

    [Fact]
    public void EnemyHp_GrowsOnEveryFloor()
    {
        var r = new Run();
        var (minion, elite, large) = (0, 0, 0);
        for (var floor = 1; floor < RunRules.FloorCount; floor++)
        {
            var (chapter, stage, _) = RunRules.FromFloor(floor);
            r.Jump(chapter, stage);
            Grow(ref minion, r.Rules.GetSpecs(r.Now)[RunRules.FirstMinion].MaxHp);
            Grow(ref stage == RunRules.StagesPerChapter ? ref large : ref elite, r.BossSpec.MaxHp);
        }

        static void Grow(ref int previous, int hp)
        {
            Assert.True(hp > previous, $"{previous} -> {hp}");
            previous = hp;
        }
    }

    [Theory]
    [InlineData(1, 1, "1-1", RunSubPhase.RouteSelect)]
    [InlineData(1, 7, "1-8", RunSubPhase.None)]
    [InlineData(1, 8, "2-1", RunSubPhase.None)]
    [InlineData(3, 8, "AREA BOSS", RunSubPhase.None)]
    public void Draft_IsSkipped_WhenEveryCardIsMaxed_AndEverySkillIsLearned(int chapter, int stage, string next, RunSubPhase subPhase)
    {
        // 最後の1枚を取るまでは、残った1枚だけが並ぶ。
        var r = new Run().Jump(chapter, stage);
        r.Now.UnlockedSkillsMask = byte.MaxValue;
        foreach (var card in UpgradeCatalog.All.Where(c => c.Weapon is null or WeaponKind.Greatsword))
        {
            for (var i = card.Id == UpgradeId.PowerCrest ? 1 : 0; i < card.MaxStacks; i++)
            {
                r.Now.Cards = r.Now.Cards.Add(card.Id);
            }
        }

        r.Clear().Wipeout();
        Assert.Equal((true, UpgradeId.PowerCrest, UpgradeId.None), (r.Now.IsAwaitingDraft, r.Now.Draft0, r.Now.Draft1));
        r.Draft();
        Assert.Equal((next, subPhase, false), (r.Now.StageLabel, r.Now.SubPhase, r.Rules.CanDraft(r.Now)));

        r.Jump(chapter, stage).Clear().Wipeout();
        Assert.Equal((next, subPhase), (r.Now.StageLabel, r.Now.SubPhase));
        Assert.Equal(subPhase == RunSubPhase.RouteSelect ? 3 : 0, r.Now.RouteCount);
    }

    [Fact]
    public void Chapters_ScaleEnemies_AndLabelsCoverAllFloors()
    {
        var r = new Run();
        Assert.Equal((2, 220), (r.Now.EnemiesAlive, r.State.Fighters[1].Hp));
        r.Jump(3, 1);
        Assert.Equal((4, 361), (r.Now.EnemiesAlive, r.State.Fighters[1].Hp));
        r.Jump(3, 8);
        Assert.Equal(12960, r.Boss.Hp);

        Assert.Equal(25, RunRules.FloorCount);
        Assert.Equal(["1-1", "1-8", "2-1", "3-8", "AREA BOSS"], new[] { 1, 8, 9, 24, 25 }.Select(RunRules.GetFloorLabel));
        for (var floor = 1; floor <= RunRules.FloorCount; floor++)
        {
            var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
            Assert.Equal(floor, RunRules.ToFloor(chapter, stage, isAreaBoss));
        }
    }

    [Fact]
    public void DebugJump_WorksFromPausedAndDefeated_AndRejectsUnknownStages()
    {
        var r = new Run().Clear().Wipeout();
        var before = r.State.ComputeChecksum();
        Assert.False(RunSim.DebugJumpToStage(r.Rules, r.State, 0, 1));
        Assert.False(RunSim.DebugJumpToStage(r.Rules, r.State, 4, 1));
        Assert.False(RunSim.DebugJumpToStage(r.Rules, r.State, 1, 9));
        Assert.False(RunSim.DebugJumpToRoute(r.Rules, r.State, 1, 7));
        Assert.False(RunSim.DebugJumpToRoute(r.Rules, r.State, 4, 1));
        Assert.Equal(before, r.State.ComputeChecksum());

        r.Jump(1, 7);
        Assert.Equal(("1-7", RunSubPhase.None, 0), (r.Now.StageLabel, r.Now.SubPhase, r.Now.RouteCount));
        r.Step(None, DungeonRules.BossIntroTicks);
        (r.Player.Hp, r.Player.Locomotion, r.Player.DownTimer) = (0, Loco.Down, 100);
        Assert.Equal(RunPhase.GameOver, r.Step().Now.Phase);
        r.Jump(1, 8);
        Assert.Equal((RunPhase.BossIntro, 1000, Loco.Idle), (r.Now.Phase, r.Player.Hp, r.Player.Locomotion));

        // 突破もカード選択も飛ばして、1-2 の行き先を選べる。
        Assert.True(RunSim.DebugJumpToRoute(r.Rules, r.State, 1, 1));
        Assert.Equal(("1-1", true, 3, 0, 0), (r.Now.StageLabel, r.Now.IsAwaitingRoute, r.Now.RouteCount, r.Now.EnemiesAlive, r.Now.Cards.Total));
        Assert.All(r.State.Fighters.Skip(RunRules.FirstMinion), f => Assert.True(f.IsVanished));
    }

    // ---- 枝分かれの地図 ----

    [Fact]
    public void WorldMapGraph_IsPlanar_Narrowing_Connected_AndDeterministic()
    {
        var nodes = new NodeKind[WorldMapGraph.MaxLanes];
        var again = new NodeKind[WorldMapGraph.MaxLanes];
        var patterns = new HashSet<int>();
        for (var seed = 0u; seed < 500; seed++)
        {
            for (var chapter = 1; chapter <= RunRules.ChapterCount; chapter++)
            {
                Assert.Equal((1, NodeKind.Battle), (WorldMapGraph.GetStageNodes(seed, chapter, 1, false, nodes), nodes[0]));
                Assert.Equal((1, NodeKind.LargeBoss), (WorldMapGraph.GetStageNodes(seed, chapter, 8, false, nodes), nodes[0]));
                for (var stage = 2; stage <= 7; stage++)
                {
                    Assert.Equal(3, WorldMapGraph.GetStageNodes(seed, chapter, stage, false, nodes));
                    Assert.Equal(3, WorldMapGraph.GetStageNodes(seed, chapter, stage, false, again));
                    Assert.Equal(nodes, again);
                    Assert.Equal(3, nodes.Distinct().Count());
                    Assert.All(nodes, k => Assert.True(k is NodeKind.Battle or NodeKind.EliteBoss || k.IsSpecial()));
                }

                Assert.Equal(0b111, WorldMapGraph.GetOutgoingMask(seed, chapter, 1, 0));
                Assert.Equal(0b001, WorldMapGraph.GetOutgoingMask(seed, chapter, 8, 0));
                for (var lane = 0; lane < WorldMapGraph.MaxLanes; lane++)
                {
                    Assert.Equal(0b001, WorldMapGraph.GetOutgoingMask(seed, chapter, 7, lane));
                }

                for (var stage = 2; stage <= 6; stage++)
                {
                    var (reached, previousMax, pattern) = (0, 0, 0);
                    for (var lane = 0; lane < WorldMapGraph.MaxLanes; lane++)
                    {
                        int mask = WorldMapGraph.GetOutgoingMask(seed, chapter, stage, lane);
                        Assert.Equal(mask, WorldMapGraph.GetOutgoingMask(seed, chapter, stage, lane));
                        var targets = Enumerable.Range(0, 8).Where(i => (mask & (1 << i)) != 0).ToArray();
                        Assert.InRange(targets.Length, 1, 2);
                        Assert.True(targets[^1] < WorldMapGraph.MaxLanes);
                        Assert.True(previousMax <= targets[0], $"枝が交差しています: seed={seed} {chapter}-{stage} lane={lane}");
                        previousMax = targets[^1];
                        reached |= mask;
                        pattern = (pattern << 3) | mask;
                    }

                    Assert.Equal(0b111, reached);
                    patterns.Add(pattern);
                }
            }

            Assert.Equal((1, NodeKind.AreaBoss), (WorldMapGraph.GetStageNodes(seed, 3, 8, true, nodes), nodes[0]));
        }

        // 3条件を満たす10通りが、すべて実際に現れる。
        Assert.Equal(10, patterns.Count);
        Assert.Equal(0, WorldMapGraph.GetOutgoingMask(1, 1, 1, 1));
        Assert.Equal(0, WorldMapGraph.GetOutgoingMask(1, 1, 2, -1));
        Assert.Equal(0, WorldMapGraph.GetOutgoingMask(1, 1, 2, 3));
    }

    [Fact]
    public void Routes_AreLimitedToEdgesOfChosenLane_UntilLargeBoss()
    {
        var nodes = new NodeKind[WorldMapGraph.MaxLanes];
        for (var seed = 0u; seed < 20; seed++)
        {
            for (var chapter = 1; chapter <= RunRules.ChapterCount; chapter++)
            {
                for (var lane = 0; lane < WorldMapGraph.MaxLanes; lane++)
                {
                    var r = new Run(seed).Jump(chapter, 1);
                    LeaveStage(r);
                    for (var stage = 2; stage < RunRules.StagesPerChapter; stage++)
                    {
                        Assert.True(r.Now.IsAwaitingRoute);
                        WorldMapGraph.GetStageNodes(seed, chapter, stage, false, nodes);
                        var mask = WorldMapGraph.GetOutgoingMask(seed, chapter, stage - 1, r.Now.NodeLane);
                        Assert.Equal(nodes.Select((k, i) => (k, i)).Where(n => (mask & (1 << n.i)) != 0), Routes(r));
                        Assert.False(RunSim.ChooseRoute(r.Rules, r.State, r.Now.RouteCount));

                        var slot = stage == 2 ? lane : r.Now.RouteCount - 1;
                        var target = r.Now.GetRouteLane(slot);
                        Assert.True(RunSim.ChooseRoute(r.Rules, r.State, slot));
                        Assert.Equal((stage, nodes[target], target), (r.Now.Stage, r.Now.Node, r.Now.NodeLane));
                        LeaveStage(r);
                    }

                    Assert.Equal((8, 0, NodeKind.LargeBoss), (r.Now.Stage, r.Now.NodeLane, r.Now.Node));
                }
            }
        }

        static IEnumerable<(NodeKind, int)> Routes(Run r) =>
            Enumerable.Range(0, r.Now.RouteCount).Select(i => (r.Now.GetRouteNode(i)!.Value, r.Now.GetRouteLane(i)));
    }

    /// <summary>今のステージを突破してカードを取るか、特殊ノードを終える。</summary>
    private static void LeaveStage(Run r)
    {
        if (!RunSim.CompleteSpecialNode(r.Rules, r.State))
        {
            r.Clear().Wipeout();
            if (r.Now.IsAwaitingDraft)
            {
                r.Draft();
            }
        }
    }

    [Fact]
    public void VisitedLanes_RecordEveryFloor_AndRollBack()
    {
        var r = new Run(11);
        var saved = new RunSnapshot();
        var expected = Enumerable.Repeat(RunState.UnvisitedLane, RunRules.FloorCount).ToArray();
        expected[0] = 0;
        AssertVisited(r.Now, expected);
        while (!r.Now.IsAreaBoss)
        {
            if (r.Now is { Chapter: 2, Stage: 2 })
            {
                saved.CopyFrom(r.State);
            }

            LeaveStage(r);
            var lane = 0;
            if (r.Now.IsAwaitingRoute)
            {
                var slot = r.Now.Floor % r.Now.RouteCount;
                lane = r.Now.GetRouteLane(slot);
                Assert.True(RunSim.ChooseRoute(r.Rules, r.State, slot));
            }

            expected[r.Now.Floor - 1] = lane;
            AssertVisited(r.Now, expected);
        }

        Assert.DoesNotContain(RunState.UnvisitedLane, expected);
        Assert.Equal([0, 1, 2], expected.Distinct().Order());

        // 2-2 へ巻き戻すと、その先だけが未到達へ戻る。
        var floor = RunRules.ToFloor(2, 2, false);
        r.State.CopyFrom(saved);
        Assert.Equal(saved.ComputeChecksum(), r.State.ComputeChecksum());
        AssertVisited(r.Now, [.. expected.Select((lane, i) => i < floor ? lane : RunState.UnvisitedLane)]);

        // デバッグジャンプで戻ったときも、移った先より後ろは残らない。
        r.Jump(2, 1);
        AssertVisited(r.Now, [.. expected.Select((lane, i) => i < 9 ? lane : RunState.UnvisitedLane)]);
        Assert.Equal(RunState.UnvisitedLane, r.Now.GetVisitedLane(0));
        Assert.Equal(RunState.UnvisitedLane, r.Now.GetVisitedLane(RunRules.FloorCount + 1));

        static void AssertVisited(in RunState run, int[] expected)
        {
            for (var floor = 1; floor <= RunRules.FloorCount; floor++)
            {
                Assert.Equal(expected[floor - 1], run.GetVisitedLane(floor));
            }
        }
    }

    // ---- 2. 大型ボス ----

    [Fact]
    public void LargeBoss_UsesSlam_WhichHitsNearThenFarAfterLongWindup()
    {
        var r = new Run().Jump(1, 8).Step(None, DungeonRules.BossIntroTicks);
        r.PlacePlayer(r.Boss.S - 6f, 0f);
        r.State.BossAi = new BossAiState { AttackCount = 3 };
        r.Step(ai: true);
        Assert.Equal(MoveId.LargeBossSlam, r.Boss.ActiveMove);
        var hitTick = 0;
        for (var i = 0; i < 90 && hitTick == 0; i++)
        {
            r.Step(ai: true);
            hitTick = r.Player.Hp < 1000 ? r.Boss.MoveTick : 0;
        }

        Assert.Equal(62, hitTick);
        Assert.Equal(1000 - 60, r.Player.Hp);

        var slam = r.BossSpec.Moves[MoveId.LargeBossSlam];
        Assert.True(slam.Hitbox.StartTick > 48 && slam.HasSuperArmorAt(48));
        Assert.True(r.BossSpec.Moves[MoveId.BossQuake].Hitbox.Damage > MoveTable.Default[MoveId.BossQuake].Hitbox.Damage);
    }

    // ---- 3. エリアボス ----

    [Fact]
    public void LastDraft_LeadsToAreaBoss()
    {
        var r = new Run().Jump(3, 8).Clear().Wipeout().Draft();
        Assert.Equal(("AREA BOSS", true, NodeKind.AreaBoss, RunPhase.BossIntro), (r.Now.StageLabel, r.Now.IsAreaBoss, r.Now.Node, r.Now.Phase));
        Assert.Equal((53.5f, 22000, 25), (r.Boss.S, r.Boss.Hp, r.Now.Floor));
        Assert.Equal((2.6f, 4f, 2f, 240f), (r.BossSpec.HurtboxWidth, r.BossSpec.HurtboxHeight, r.BossSpec.PushboxWidth, r.BossSpec.KdMax));

        // 何もしなくても、最初のギミックが自分から始まる。
        r.Step(None, DungeonRules.BossIntroTicks);
        r.Step(None, 90, ai: true);
        Assert.Equal(StageHazardKind.GroundWave, r.State.Hazards[0].Kind);
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(2.3f, false)]
    [InlineData(4.6f, false)]
    public void GroundWave_HitsOnlyOnGround_AfterWindup(float y, bool hits)
    {
        var r = new Run().StartGimmick(StageHazardKind.GroundWave);
        r.PlacePlayer(47f, y);
        r.Step(None, StageHazardSim.GroundWaveWindupTicks, ai: true);
        Assert.Equal((1000, true), (r.Player.Hp, r.State.Hazards[0].IsTelegraphing));
        r.Step(ai: true);
        Assert.Equal(hits, r.Player.Hp < 1000);
        Assert.Equal(hits, (r.Events[0] & FighterEvents.Launched) != 0);
        var hp = r.Player.Hp;
        r.Step(None, 10, ai: true);
        Assert.Equal(hp, r.Player.Hp);
        Assert.Equal(1000 - hp, r.Now.DamageTaken);

        // 避けたときだけコアが露出する。
        Assert.Equal(!hits, r.Boss.IsCoreExposed);
        Assert.All(r.State.Hazards, h => Assert.False(h.IsPresent));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CrystalFall_LandsAfterTelegraph_AndIsAvoidedSideways(bool dodges)
    {
        var r = new Run();
        r.StartGimmick(StageHazardKind.CrystalFall);
        var pillars = r.State.Hazards.Where(h => h.IsPresent).ToArray();
        Assert.InRange(pillars.Length, 3, 4);
        Assert.Equal(r.Player.S, pillars[0].S);
        Assert.Equal(pillars.Length, pillars.Select(h => h.WindupTicks).Distinct().Count());
        Assert.All(pillars, h => Assert.InRange(h.S, 39f, 53.5f));

        // 避けるときは、柱と柱の間に立つ。
        r.PlacePlayer(r.Player.S + (dodges ? 1.2f : 0f), 0f);
        r.Step(None, StageHazardSim.CrystalWindupTicks, ai: true);
        Assert.Equal(1000, r.Player.Hp);
        r.Step(ai: true);
        Assert.Equal(dodges ? 1000 : 910, r.Player.Hp);
        r.Step(None, 40, ai: true);
        Assert.Equal(dodges, r.Boss.IsCoreExposed);
    }

    [Fact]
    public void CoreExposure_LiftsSuperArmor_AndRaisesDamageByHalf_For120Ticks()
    {
        var (armored, armoredBoss) = Hit(exposed: false);
        var (exposed, exposedBoss) = Hit(exposed: true);
        Assert.True(armored > 0);
        Assert.Equal((int)MathF.Round(armored * 1.5f), exposed);
        Assert.Equal((true, false), (armoredBoss.IsSuperArmor, armoredBoss.IsReacting));
        Assert.Equal((false, Loco.Hitstun, 53.5f, 0f), (exposedBoss.IsSuperArmor, exposedBoss.Locomotion, exposedBoss.S, exposedBoss.Y));

        var r = new Run().StartGimmick(StageHazardKind.GroundWave);
        r.PlacePlayer(47f, 2.3f);
        r.Step(None, 61, ai: true);
        Assert.Equal(StageHazardSim.CoreExposedTicks, r.Boss.CoreExposedTimer);
        r.Step(None, 119, ai: true);
        Assert.True(r.Boss is { IsCoreExposed: true, IsSuperArmor: false });
        r.Step(None, 2, ai: true);
        Assert.True(r.Boss is { IsCoreExposed: false, IsSuperArmor: true });

        static (int Damage, FighterState Boss) Hit(bool exposed)
        {
            var r = new Run().Jump(3, 8, isAreaBoss: true).Step(None, DungeonRules.BossIntroTicks);
            r.PlacePlayer(51.8f, 0f);
            r.Boss.CoreExposedTimer = exposed ? 60 : 0;
            for (var i = 0; i < 30 && r.Boss.Hp == 22000; i++)
            {
                r.Step(i == 0 ? AttackZ : None);
            }

            return (22000 - r.Boss.Hp, r.Boss);
        }
    }

    // ---- 4. ワールドクリア ----

    [Fact]
    public void AreaBossDefeat_ClearsWorld_AndGrantsReward()
    {
        var r = new Run().Jump(3, 8, isAreaBoss: true);
        r.Now.BonusShards = 30;
        r.Now.TotalEnemiesDefeated = 50;
        r.Clear();
        Assert.Equal((RunPhase.StageClear, true), (r.Now.Phase, r.Now.IsFinished));
        Assert.Equal(RunRules.CalculateRank(r.Now.ElapsedTicks, 0, 0), r.Now.Rank);
        var elapsed = r.Now.ElapsedTicks;
        Assert.Equal(elapsed, r.Step(None, 60, ai: true).Now.ElapsedTicks);
        Assert.All(r.State.Hazards, h => Assert.False(h.IsPresent));

        var result = RunSim.GetResult(r.Rules, r.Now);
        Assert.True(result is { Cleared: true, FloorReached: 25, EnemiesDefeated: 50, BonusShards: 30 });
        var reward = MetaRules.ResolveRunReward(new MetaProgress(), result);
        var withoutBonus = MetaRules.ResolveRunReward(new MetaProgress(), result with { BonusShards = 0 });
        Assert.Equal(withoutBonus.ShardsGained + 30, reward.ShardsGained);
        Assert.Equal((1, 25), (reward.After.ClearCount, reward.After.BestFloor));
        Assert.True(reward.NewUnlocks.Contains(UnlockId.HatCrown));
    }

    // ---- 5. 決定論 ----

    /// <summary>敵を実際に殴りつつ、時間のかかるステージは打ち切って、全ステージとギミックを通す。</summary>
    private static void PlayAll(Run r)
    {
        var limit = 0;
        while (!r.Now.IsFinished && limit++ < 60000)
        {
            if (r.Now.IsAwaitingDraft)
            {
                RunSim.ChooseDraft(r.Rules, r.State, 0);
            }

            RunSim.ChooseRoute(r.Rules, r.State, r.Now.RouteCount - 1);
            RunSim.CompleteSpecialNode(r.Rules, r.State);
            if (r.Now.Phase == RunPhase.Combat && r.Now.PhaseTicks > (r.Now.IsAreaBoss ? 1500 : 200))
            {
                r.Clear();
                continue;
            }

            var tick = r.Player.Tick;
            r.Step((tick % 90 < 60 ? Right : Left) | (tick % 12 == 0 ? AttackZ : tick % 70 == 1 ? Jump : None), ai: true);
        }
    }

    /// <summary>通った道の戦闘の数。全カードの上限と、未習得スキルの数を超えた分は手に入らない。</summary>
    private static int CountExpectedRewards(Run r)
    {
        var nodes = new NodeKind[WorldMapGraph.MaxLanes];
        var battles = 0;
        for (var floor = 1; floor < RunRules.FloorCount; floor++)
        {
            var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
            WorldMapGraph.GetStageNodes(r.Now.Seed, chapter, stage, isAreaBoss, nodes);
            battles += nodes[r.Now.GetVisitedLane(floor)].IsSpecial() ? 0 : 1;
        }

        Assert.InRange(battles, 9, RunRules.FloorCount - 2);
        return Math.Min(battles, UpgradeCatalog.All.Where(c => c.Weapon is null || c.Weapon == r.Rules.Weapon).Sum(c => c.MaxStacks)
            + r.Rules.GetSkillPool(r.Now).Count - CountSkills(r.Rules.StartingSkills.SkillsMask));
    }

    private static int CountSkills(ushort mask) => System.Numerics.BitOperations.PopCount(mask);

    private static Run CreateTough() => new(5, FighterSpec.Default with { MaxHp = 100000 });

    [Fact]
    public void WholeWorld_IsDeterministic_RollsBack_AndDoesNotAllocate()
    {
        var (a, b) = (CreateTough(), CreateTough());
        PlayAll(a);
        PlayAll(b);
        var learned = CountSkills(a.Now.UnlockedSkillsMask) - CountSkills(a.Rules.StartingSkills.SkillsMask);
        Assert.True(learned > 0);
        Assert.Equal((RunPhase.StageClear, CountExpectedRewards(a)), (a.Now.Phase, a.Now.Cards.Total + learned));
        Assert.Equal(a.Now, b.Now);
        Assert.Equal(a.State.ComputeChecksum(), b.State.ComputeChecksum());

        // ギミックの予告中へ巻き戻しても、同じ結果になる。
        var r = CreateTough().StartGimmick(StageHazardKind.CrystalFall).Step(None, 30, ai: true);
        var saved = new RunSnapshot();
        saved.CopyFrom(r.State);
        r.Step(Right, 400, ai: true);
        var end = r.State.ComputeChecksum();
        r.State.CopyFrom(saved);
        Assert.Equal(saved.Hazards, r.State.Hazards);
        Assert.Equal(saved.ComputeChecksum(), r.State.ComputeChecksum());
        Assert.Equal(end, r.Step(Right, 400, ai: true).State.ComputeChecksum());

        // 性能の表が作られた後は、ラン全体を通しても確保しない。
        RunSim.Start(a.Rules, 5, a.State);
        var before = GC.GetAllocatedBytesForCurrentThread();
        PlayAll(a);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(b.State.ComputeChecksum(), a.State.ComputeChecksum());
    }

    [Fact]
    public void Checksum_CoversEveryHazardAndGimmickField()
    {
        var baseline = new RunSnapshot().ComputeChecksum();
        foreach (var hazard in Variants<StageHazard>())
        {
            var state = new RunSnapshot();
            state.Hazards[StageHazardSim.MaxHazards - 1] = hazard;
            Assert.NotEqual(baseline, state.ComputeChecksum());
        }

        foreach (var gimmick in Variants<StageGimmickState>())
        {
            Assert.NotEqual(baseline, new RunSnapshot { Gimmick = gimmick }.ComputeChecksum());
        }

        static IEnumerable<T> Variants<T>()
            where T : struct
        {
            foreach (var field in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object boxed = default(T);
                field.SetValue(boxed, field.FieldType.IsEnum
                    ? Enum.ToObject(field.FieldType, 1)
                    : Convert.ChangeType(1, field.FieldType));
                yield return (T)boxed;
            }
        }
    }
}
