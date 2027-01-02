using System.Reflection;
using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

/// <summary>大量のスナップショットでGCを起こし、並行する「メモリを確保しない」テストの計測を乱さないよう、単独で動かす。</summary>
[CollectionDefinition(nameof(RollbackSessionTests), DisableParallelization = true)]
public class RollbackSessionCollection;

[Collection(nameof(RollbackSessionTests))]
public class RollbackSessionTests
{
    private static readonly LineMap Stage = new(1f, 59f, 0f,
    [
        new(8f, 14f, 2.3f), new(12f, 18f, 4.6f), new(24f, 27f, 2.3f), new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f), new(44f, 54f, 2.3f), new(46f, 52f, 4.6f),
    ]);

    /// <summary>武器を混ぜた構成。途中で決着して動きが止まらないよう、体力を増やしておく。</summary>
    private static MatchConfig CreateConfig(MatchMode mode, int players, int local = 0, int delay = 2) => new()
    {
        Mode = mode,
        Map = mode == MatchMode.Pvp ? Stage.WithBounds(DungeonRules.Area1MinS, DungeonRules.Area1MaxS) : Stage,
        PlayerSpecs = [.. Enumerable.Range(0, players).Select(i => FighterSpec.ForWeapon((WeaponKind)(i % 3)) with { MaxHp = 4000, StartingMp = 300f })],
        LocalPlayerIndex = local,
        InputDelay = delay,
    };

    /// <summary>全員の操作の列。開始直後の InputDelay フレームは、誰も押していない。</summary>
    private static InputFrame[][] CreateScripts(MatchConfig config, int seed, int frames) =>
        [.. Enumerable.Range(0, config.PlayerCount).Select(i =>
        {
            var script = InputScript.Create((seed * 10) + i, frames);
            script.AsSpan(0, config.InputDelay).Clear();
            return script;
        })];

    /// <summary>最初から全入力が揃っていた場合の、各フレームの開始時点の状態。</summary>
    private static List<SimSnapshot> Simulate(MatchConfig config, InputFrame[][] scripts, int frames)
    {
        var simulation = new MatchSimulation(config);
        var events = new FighterEvents[simulation.FighterCount];
        var states = new List<SimSnapshot> { simulation.CreateInitialState() };
        for (var frame = 0; frame < frames; frame++)
        {
            var next = states[frame].Clone();
            simulation.Step(next, [.. scripts.Select(s => s[frame])], events);
            states.Add(next);
        }

        return states;
    }

    private static void AssertSame(SimSnapshot expected, SimSnapshot actual)
    {
        Assert.Equal(expected.Frame, actual.Frame);
        Assert.Equal(expected.Fighters, actual.Fighters);
        Assert.Equal(expected.Projectiles, actual.Projectiles);
        Assert.Equal(expected.MinionAi, actual.MinionAi);
        Assert.Equal(expected.BossAi, actual.BossAi);
        Assert.Equal(expected.World, actual.World);
        Assert.Equal(expected.Dungeon, actual.Dungeon);
        Assert.Equal(expected.Pvp, actual.Pvp);
        Assert.Equal(expected.ComputeChecksum(), actual.ComputeChecksum());
    }

    /// <summary>1台だけを動かし、相手の入力は台本から直接渡すための実行器。</summary>
    private sealed class Solo(MatchConfig config, InputFrame[][] scripts)
    {
        public readonly RollbackSession Session = new(config);
        public readonly FighterEvents[] Events = new FighterEvents[new MatchSimulation(config).FighterCount];

        public bool Advance()
        {
            var frame = Session.CurrentFrame + config.InputDelay;
            Assert.Equal(new LocalInput(frame, scripts[config.LocalPlayerIndex][frame]), Session.SetLocalInput(scripts[config.LocalPlayerIndex][frame]));
            return Session.AdvanceFrame(Events);
        }

        public bool Receive(int player, int frame) => Session.ReceiveRemoteInput(player, frame, scripts[player][frame]);

        /// <summary>全員の、指定したフレームまでの入力を届ける。</summary>
        public void ReceiveAll(int endFrame)
        {
            for (var player = 0; player < config.PlayerCount; player++)
            {
                for (var frame = Math.Max(Session.ConfirmedFrame, 0); player != config.LocalPlayerIndex && frame < endFrame; frame++)
                {
                    Receive(player, frame);
                }
            }
        }
    }

    // ---- 1. 巻き戻しの正しさ ----

    public static TheoryData<MatchMode, int, int, int> LateInputCases => new()
    {
        { MatchMode.Pvp, 2, 2, 8 },
        { MatchMode.Pvp, 2, 0, 5 },
        { MatchMode.Pvp, 4, 2, 20 },
        { MatchMode.CoopDungeon, 2, 2, 8 },
        { MatchMode.CoopDungeon, 3, 2, 12 },
        { MatchMode.CoopDungeon, 4, 2, 20 },
        { MatchMode.CoopDungeon, 4, 0, 30 },
    };

    [Theory]
    [MemberData(nameof(LateInputCases))]
    public void LateInputs_EndUpIdenticalToHavingThemFromTheStart(MatchMode mode, int players, int delay, int lateness)
    {
        const int frames = 1500;
        var config = CreateConfig(mode, players, delay: delay);
        var scripts = CreateScripts(config, 1, frames + 10);
        var expected = Simulate(config, scripts, frames);
        var solo = new Solo(config, scripts);
        for (var frame = 0; frame < frames; frame++)
        {
            // 相手ごとに届く遅れを変え、最後の1フレームの前には全部届ける。
            for (var player = 1; player < players; player++)
            {
                var arrived = frame == frames - 1 ? frames : frame - lateness + player;
                for (var f = Math.Max(arrived - lateness - 1, delay); f < arrived; f++)
                {
                    solo.Receive(player, f);
                }
            }

            Assert.True(solo.Advance());
            Assert.True(solo.Session.TryGetConfirmedChecksum(solo.Session.ConfirmedFrame, out var checksum));
            Assert.Equal(expected[solo.Session.ConfirmedFrame].ComputeChecksum(), checksum);
        }

        var session = solo.Session;
        Assert.Equal((frames, frames), (session.CurrentFrame, session.ConfirmedFrame));
        AssertSame(expected[frames], session.CaptureCurrent());
        Assert.Equal(expected[frames - 1].Fighters, session.PreviousFighters.ToArray());
        Assert.Equal(expected[frames - 1].Projectiles, session.PreviousProjectiles.ToArray());
        Assert.True(session.RollbackCount > 50, $"{session.RollbackCount}");
        Assert.InRange(session.MaxRollbackFrames, 2, config.MaxPredictionFrames);

        // 比べた内容が、実際に戦闘や弾を含んでいたこと。
        Assert.Contains(expected, s => s.Projectiles.Any(p => p.Active));
        Assert.Contains(expected, s => s.World.IsSkillFreezing);
        Assert.Contains(expected[frames].Fighters, f => f.Hp is > 0 and < 4000);
    }

    [Theory]
    [InlineData(MatchMode.Pvp, 2)]
    [InlineData(MatchMode.Pvp, 4)]
    [InlineData(MatchMode.CoopDungeon, 2)]
    [InlineData(MatchMode.CoopDungeon, 3)]
    [InlineData(MatchMode.CoopDungeon, 4)]
    public void AllPeers_StayInSync_OverLossyReorderedNetwork(MatchMode mode, int players)
    {
        const int frames = 2000;
        var configs = Enumerable.Range(0, players).Select(i => CreateConfig(mode, players, i)).ToArray();
        var scripts = CreateScripts(configs[0], 2, frames + 200);
        var expected = Simulate(configs[0], scripts, frames).ConvertAll(s => s.ComputeChecksum());
        var sessions = configs.Select(c => new RollbackSession(c)).ToArray();
        var events = new FighterEvents[sessions[0].Simulation.FighterCount];
        var network = new List<(int Arrival, int To, int From, int FirstFrame, InputFrame[] Inputs)>();
        var random = new Random(9);
        var checkedFrames = 0;
        for (var tick = 0; sessions.Any(s => s.ConfirmedFrame < frames); tick++)
        {
            Assert.True(tick < frames * 3, "進行が止まりました。");
            for (var i = 0; i < players; i++)
            {
                var session = sessions[i];
                foreach (var packet in network.Where(p => p.To == i && p.Arrival <= tick))
                {
                    session.ReceiveRemoteInputs(packet.From, packet.FirstFrame, packet.Inputs);
                }

                network.RemoveAll(p => p.To == i && p.Arrival <= tick);

                // ときどき、1台だけ処理が止まる。
                if (session.ConfirmedFrame < frames && random.Next(100) != 0)
                {
                    session.SetLocalInput(scripts[i][session.CurrentFrame + configs[i].InputDelay]);
                    session.AdvanceFrame(events);
                    if (session.ConfirmedFrame <= frames)
                    {
                        Assert.True(session.TryGetConfirmedChecksum(session.ConfirmedFrame, out var checksum));
                        Assert.Equal(expected[session.ConfirmedFrame], checksum);
                        checkedFrames++;
                    }
                }

                // 2割が失われ、遅れがばらついて順番も入れ替わる。
                for (var to = 0; to < players; to++)
                {
                    if (to != i && random.Next(5) != 0)
                    {
                        var buffer = new InputFrame[40];
                        var count = session.CopyRecentLocalInputs(buffer, out var firstFrame);
                        network.Add((tick + random.Next(1, 12), to, i, firstFrame, buffer[..count]));
                    }
                }
            }
        }

        Assert.True(checkedFrames > frames);
        Assert.All(sessions, s => Assert.True(s.RollbackCount > 50));
    }

    [Fact]
    public void Rollback_StartsFromOldestMisprediction_AndCountsOnce()
    {
        var config = CreateConfig(MatchMode.Pvp, 3, delay: 0);
        var session = new RollbackSession(config);
        var events = new FighterEvents[3];
        Advance(10);

        // 予測（何も押していない）どおりなら、巻き戻さない。
        for (var f = 0; f < 4; f++)
        {
            Assert.True(session.ReceiveRemoteInput(1, f, InputFrame.Empty));
        }

        Advance(1);
        Assert.Equal((0, 0, 0), (session.RollbackCount, session.MaxRollbackFrames, session.ConfirmedFrame));

        // 複数の外れは、最も古い所からの1回にまとめる。
        session.ReceiveRemoteInput(2, 8, new InputFrame(Left));
        session.ReceiveRemoteInput(1, 4, new InputFrame(Right));
        session.ReceiveRemoteInput(1, 5, new InputFrame(Left));
        Advance(1);
        Assert.Equal((1, 7), (session.RollbackCount, session.MaxRollbackFrames));

        // やり直した後は、新しい予測（最後の入力が続く）と比べる。
        for (var f = 6; f < 12; f++)
        {
            session.ReceiveRemoteInput(1, f, new InputFrame(Left));
        }

        Advance(1);
        Assert.Equal(1, session.RollbackCount);

        void Advance(int count)
        {
            for (var i = 0; i < count; i++)
            {
                session.SetLocalInput(InputFrame.Empty);
                Assert.True(session.AdvanceFrame(events));
            }
        }
    }

    [Fact]
    public void ResimulatedEvents_AreDiscarded()
    {
        var config = CreateConfig(MatchMode.Pvp, 2, delay: 0);
        var session = new RollbackSession(config);
        var events = new FighterEvents[2];
        var start = PvpRules.CountdownTicks;
        for (var f = 0; f < start + 5; f++)
        {
            session.SetLocalInput(InputFrame.Empty);
            session.AdvanceFrame(events);
            if (f < start)
            {
                session.ReceiveRemoteInput(1, f, InputFrame.Empty);
            }
        }

        // 5フレーム前にジャンプしていたことが、後から分かる。
        session.ReceiveRemoteInput(1, start, new InputFrame(Jump));
        session.SetLocalInput(new InputFrame(Jump));
        Assert.True(session.AdvanceFrame(events));
        Assert.Equal(FighterEvents.Jumped, events[0] & FighterEvents.Jumped);
        Assert.Equal(FighterEvents.None, events[1] & FighterEvents.Jumped);
        Assert.False(session.CurrentFighters[1].Grounded);
        Assert.Equal((1, 5), (session.RollbackCount, session.MaxRollbackFrames));
        Assert.Equal(PvpPhase.Fighting, session.Pvp.Phase);
    }

    // ---- 2. 入力の受け渡し ----

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void LocalInput_TakesEffectAfterInputDelay(int delay)
    {
        var session = new RollbackSession(CreateConfig(MatchMode.CoopDungeon, 1, delay: delay));
        var events = new FighterEvents[session.Simulation.FighterCount];
        for (var frame = 0; frame <= delay; frame++)
        {
            Assert.Equal(InputFrame.Empty.Buttons, session.CurrentFighters[0].PrevButtons);
            Assert.Equal(new LocalInput(frame + delay, new InputFrame(Right)), session.SetLocalInput(new InputFrame(Right)));

            // 送信済みの入力は、後から変えられない。
            Assert.Equal(new InputFrame(Right), session.SetLocalInput(new InputFrame(Left)).Input);
            Assert.True(session.AdvanceFrame(events));
        }

        Assert.Equal(Right, session.CurrentFighters[0].PrevButtons);
        Assert.Equal(session.CurrentFrame, session.ConfirmedFrame);
    }

    [Fact]
    public void AdvanceFrame_RequiresLocalInput()
    {
        var session = new RollbackSession(CreateConfig(MatchMode.Pvp, 2));
        Assert.Throws<InvalidOperationException>(() => session.AdvanceFrame(new FighterEvents[2]));
        Assert.Throws<ArgumentException>(() => session.AdvanceFrame(new FighterEvents[3]));
    }

    [Fact]
    public void ReceiveRemoteInput_IgnoresDuplicates_AndRejectsOutOfRange()
    {
        var session = new RollbackSession(CreateConfig(MatchMode.Pvp, 2));
        Assert.False(session.ReceiveRemoteInput(1, -1, InputFrame.Empty));

        // 開始直後の InputDelay フレームは、最初から確定している。
        Assert.False(session.ReceiveRemoteInput(1, 1, new InputFrame(Right)));
        Assert.True(session.ReceiveRemoteInput(1, 2, new InputFrame(Right)));
        Assert.False(session.ReceiveRemoteInput(1, 2, new InputFrame(Left)));
        Assert.True(session.ReceiveRemoteInput(1, 4, new InputFrame(Right)));
        Assert.False(session.ReceiveRemoteInput(1, 4, new InputFrame(Left)));
        Assert.False(session.ReceiveRemoteInput(1, RollbackSession.BufferFrames, InputFrame.Empty));
        Assert.False(session.ReceiveRemoteInput(1, int.MaxValue, InputFrame.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.ReceiveRemoteInput(0, 3, InputFrame.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.ReceiveRemoteInput(2, 3, InputFrame.Empty));
    }

    [Fact]
    public void CopyRecentLocalInputs_ReturnsLatestInOrder()
    {
        var config = CreateConfig(MatchMode.CoopDungeon, 1);
        var scripts = CreateScripts(config, 3, 400);
        var solo = new Solo(config, scripts);
        var buffer = new InputFrame[8];
        Assert.Equal((2, 0), (solo.Session.CopyRecentLocalInputs(buffer, out var first), first));
        for (var i = 0; i < 300; i++)
        {
            solo.Advance();
        }

        // 最後に進めたのはフレーム299で、その入力は301まで決まっている。
        Assert.Equal((8, 294), (solo.Session.CopyRecentLocalInputs(buffer, out first), first));
        Assert.Equal(scripts[0][294..302], buffer);
        Assert.Equal(RollbackSession.BufferFrames, solo.Session.CopyRecentLocalInputs(new InputFrame[500], out _));
    }

    [Fact]
    public void PredictionLimit_StopsAdvancing_UntilInputArrives()
    {
        var config = CreateConfig(MatchMode.Pvp, 2) with { MaxPredictionFrames = 10 };
        var scripts = CreateScripts(config, 4, 100);
        var solo = new Solo(config, scripts);
        for (var i = 0; i < 12; i++)
        {
            Assert.True(solo.Advance());
        }

        Assert.True(solo.Session.IsWaitingForRemote);
        solo.Events[0] = FighterEvents.Jumped;
        Assert.False(solo.Advance());
        Assert.Equal((12, 2, FighterEvents.None), (solo.Session.CurrentFrame, solo.Session.ConfirmedFrame, solo.Events[0]));

        solo.Receive(1, 2);
        Assert.False(solo.Session.IsWaitingForRemote);
        Assert.True(solo.Advance());
        Assert.False(solo.Advance());

        solo.ReceiveAll(14);
        Assert.True(solo.Advance());
        AssertSame(Simulate(config, scripts, 14)[14], solo.Session.CaptureCurrent());
    }

    [Fact]
    public void ZeroPrediction_IsLockstep()
    {
        var config = CreateConfig(MatchMode.Pvp, 2, delay: 0) with { MaxPredictionFrames = 0 };
        var solo = new Solo(config, CreateScripts(config, 6, 200));
        for (var i = 0; i < 150; i++)
        {
            Assert.False(solo.Advance());
            solo.Receive(1, i);
            Assert.True(solo.Advance());
        }

        Assert.Equal((150, 0), (solo.Session.ConfirmedFrame, solo.Session.RollbackCount));
    }

    [Fact]
    public void Constructor_RejectsInvalidConfig()
    {
        var config = CreateConfig(MatchMode.Pvp, 2);
        Assert.Throws<ArgumentException>(() => new RollbackSession(config with { InputDelay = -1 }));
        Assert.Throws<ArgumentException>(() => new RollbackSession(config with { MaxPredictionFrames = RollbackSession.MaxLatencyFrames }));
        Assert.Throws<ArgumentException>(() => new RollbackSession(config with { MaxPredictionFrames = int.MaxValue }));
        Assert.Throws<ArgumentException>(() => new RollbackSession(config with { LocalPlayerIndex = 2 }));
        Assert.Throws<ArgumentException>(() => new RollbackSession(CreateConfig(MatchMode.Pvp, 1)));
        Assert.Throws<ArgumentException>(() => new RollbackSession(CreateConfig(MatchMode.CoopDungeon, 5)));
    }

    [Fact]
    public void AdvanceFrame_WithRollback_DoesNotAllocate()
    {
        var config = CreateConfig(MatchMode.CoopDungeon, 4);
        var scripts = CreateScripts(config, 7, 1100);
        var session = new RollbackSession(config);
        var events = new FighterEvents[session.Simulation.FighterCount];
        Run(100);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Run(1000);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(session.RollbackCount > 50);

        void Run(int endFrame)
        {
            while (session.CurrentFrame < endFrame)
            {
                var frame = session.CurrentFrame;
                for (var player = 1; player < 4 && frame >= 10; player++)
                {
                    session.ReceiveRemoteInput(player, frame - 8, scripts[player][frame - 8]);
                }

                session.SetLocalInput(scripts[0][frame + 2]);
                session.AdvanceFrame(events);
            }
        }
    }

    // ---- 3. スナップショット・チェックサム ----

    [Theory]
    [InlineData(MatchMode.Pvp)]
    [InlineData(MatchMode.CoopDungeon)]
    public void Snapshot_CopyFrom_RestoresEverything(MatchMode mode)
    {
        var config = CreateConfig(mode, 2);
        var scripts = CreateScripts(config, 8, 400);
        var states = Simulate(config, scripts, 400);
        var simulation = new MatchSimulation(config);
        var events = new FighterEvents[simulation.FighterCount];
        var state = states[400].Clone();
        state.CopyFrom(states[200]);
        AssertSame(states[200], state);
        for (var frame = 200; frame < 400; frame++)
        {
            simulation.Step(state, [scripts[0][frame], scripts[1][frame]], events);
        }

        AssertSame(states[400], state);
        Assert.Throws<ArgumentException>(() => state.CopyFrom(new SimSnapshot(1, 1, 1)));
    }

    [Fact]
    public void Checksum_DetectsDesync()
    {
        var config = CreateConfig(MatchMode.Pvp, 2);
        var scripts = CreateScripts(config, 9, 200);
        var expected = Simulate(config, scripts, 200)[200].ComputeChecksum();
        Assert.Equal(expected, Simulate(config, scripts, 200)[200].ComputeChecksum());
        scripts[1][150] = new InputFrame(scripts[1][150].Buttons ^ Up);
        scripts[1][199] = new InputFrame(scripts[1][199].Buttons ^ Up);
        Assert.NotEqual(expected, Simulate(config, scripts, 200)[200].ComputeChecksum());
    }

    [Fact]
    public void ConfirmedChecksum_IsUnavailable_WhilePredictedOrTooOld()
    {
        var config = CreateConfig(MatchMode.Pvp, 2);
        var solo = new Solo(config, CreateScripts(config, 10, 300));
        for (var i = 0; i < 10; i++)
        {
            solo.Advance();
        }

        Assert.True(solo.Session.TryGetConfirmedChecksum(2, out _));
        Assert.False(solo.Session.TryGetConfirmedChecksum(3, out _));
        Assert.False(solo.Session.TryGetConfirmedChecksum(-1, out _));

        // 入力が揃っても、外れた予測をやり直すまでは確定した結果ではない。
        solo.Session.ReceiveRemoteInput(1, 2, new InputFrame(Jump));
        Assert.Equal(3, solo.Session.ConfirmedFrame);
        Assert.False(solo.Session.TryGetConfirmedChecksum(3, out _));
        solo.Advance();
        Assert.True(solo.Session.TryGetConfirmedChecksum(3, out _));

        while (solo.Session.CurrentFrame < 200)
        {
            solo.ReceiveAll(solo.Session.CurrentFrame + 1);
            solo.Advance();
        }

        Assert.False(solo.Session.TryGetConfirmedChecksum(3, out _));
        Assert.True(solo.Session.TryGetConfirmedChecksum(200 - RollbackSession.BufferFrames + 1, out _));
    }

    /// <summary>状態の型にフィールドを足したのに、チェックサムへ加え忘れるのを防ぐ。失敗したら StateHasher に足すこと。</summary>
    [Fact]
    public void Checksum_CoversEveryField()
    {
        var snapshot = new SimSnapshot(1, 1, 1);
        var original = snapshot.ComputeChecksum();
        var missing = new List<string>();
        Check(() => snapshot.Frame, v => snapshot.Frame = v);
        Check(() => snapshot.Fighters[0], v => snapshot.Fighters[0] = v);
        Check(() => snapshot.Projectiles[0], v => snapshot.Projectiles[0] = v);
        Check(() => snapshot.MinionAi[0], v => snapshot.MinionAi[0] = v);
        Check(() => snapshot.BossAi, v => snapshot.BossAi = v);
        Check(() => snapshot.World, v => snapshot.World = v);
        Check(() => snapshot.Dungeon, v => snapshot.Dungeon = v);
        Check(() => snapshot.Pvp, v => snapshot.Pvp = v);
        Assert.Equal(original, snapshot.ComputeChecksum());
        Assert.Empty(missing);

        void Check<T>(Func<T> get, Action<T> set)
            where T : struct
        {
            var saved = get();
            foreach (var (path, value) in Variants(typeof(T).Name, saved))
            {
                set((T)value);
                if (snapshot.ComputeChecksum() == original)
                {
                    missing.Add(path);
                }
            }

            set(saved);
        }
    }

    /// <summary>1か所だけ値を変えたものを、入れ子のフィールドまで含めてすべて作る。</summary>
    private static IEnumerable<(string Path, object Value)> Variants(string path, object value)
    {
        var type = value.GetType();
        if (type.IsEnum)
        {
            yield return (path, Enum.ToObject(type, Convert.ToInt64(value) + 1));
        }
        else if (value is bool flag)
        {
            yield return (path, !flag);
        }
        else if (type.IsPrimitive)
        {
            yield return (path, Convert.ChangeType(Convert.ToDouble(value) + 1, type));
        }
        else
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                foreach (var (childPath, child) in Variants($"{path}.{field.Name}", field.GetValue(value)!))
                {
                    // 箱に入ったままの複製へ書き込む。
                    var copy = System.Runtime.CompilerServices.RuntimeHelpers.GetObjectValue(value);
                    field.SetValue(copy, child);
                    yield return (childPath, copy);
                }
            }
        }
    }
}
