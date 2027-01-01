using Els.Sim;

namespace Els.Sim.Tests;

public sealed class PlatformGeneratorTests
{
    [Fact]
    public void Generate_IsDeterministic_ForSameSeedAndFloor()
    {
        var a = PlatformGenerator.Generate(12345u, floor: 3, minS: 1f, maxS: 22f, groundY: 0f);
        var b = PlatformGenerator.Generate(12345u, floor: 3, minS: 1f, maxS: 22f, groundY: 0f);

        Assert.Equal(a, b);
    }

    [Fact]
    public void Generate_VariesAcrossFloorsAndSeeds()
    {
        var layouts = new HashSet<string>();
        for (var floor = 1; floor <= 16; floor++)
        {
            var platforms = PlatformGenerator.Generate(777u, floor, minS: 1f, maxS: 22f, groundY: 0f);
            layouts.Add(string.Join("|", platforms));
        }

        Assert.True(layouts.Count >= 8, $"フロアごとのバリエーションが不足しています: {layouts.Count}");

        var seedA = PlatformGenerator.Generate(100u, floor: 1, minS: 1f, maxS: 22f, groundY: 0f);
        var seedB = PlatformGenerator.Generate(200u, floor: 1, minS: 1f, maxS: 22f, groundY: 0f);
        Assert.NotEqual(seedA, seedB);
    }

    [Fact]
    public void Generate_RespectsBounds_NonOverlap_AndReachability_AcrossAllFloors()
    {
        var rules = new RunRules(new LineMap(1f, 59f, 0f), FighterSpec.Default);
        for (uint seed = 1; seed <= 30; seed++)
        {
            for (var floor = 1; floor <= RunRules.FloorCount; floor++)
            {
                var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
                var map = rules.GetActiveMap(new RunState
                {
                    Seed = seed,
                    Chapter = chapter,
                    Stage = stage,
                    IsAreaBoss = isAreaBoss,
                });
                var platforms = map.Platforms;

                Assert.NotEmpty(platforms);

                // すべての足場が境界内・最小幅を満たし、地面から浮いている（地面に接する坂道がない）
                foreach (var p in platforms)
                {
                    Assert.True(p.SStart >= map.MinS && p.SEnd <= map.MaxS, $"範囲外: {p}");
                    Assert.True(p.SEnd - p.SStart >= 2.5f, $"幅不足: {p}");
                    Assert.True(p.IsOneWay);
                    for (var s = p.SStart; s <= p.SEnd; s += 0.125f)
                    {
                        Assert.True(p.GetYAt(s) >= map.GetGroundY(s) + 0.5f, $"地面に近すぎます (seed={seed}, floor={floor}, s={s}): {p}");
                    }

                    if (map.GroundProfile.Count == 0 && !p.IsSlope)
                    {
                        Assert.True(p.Y is PlatformGenerator.Tier1Height or PlatformGenerator.Tier2Height, $"想定外の高さ: {p}");
                    }
                }

                // 同じ高さの水平足場同士が重ならない
                var flats = platforms.Where(p => !p.IsSlope).ToArray();
                for (var i = 0; i < flats.Length; i++)
                {
                    for (var j = i + 1; j < flats.Length; j++)
                    {
                        if (MathF.Abs(flats[i].Y - flats[j].Y) < 0.01f)
                        {
                            Assert.True(
                                flats[j].SStart >= flats[i].SEnd + 1.5f || flats[i].SStart >= flats[j].SEnd + 1.5f,
                                $"同高度の足場が近すぎます: {flats[i]} / {flats[j]}");
                        }
                    }
                }

                // どの足場も、地面か、すでに登れる足場から1回のジャンプで届く
                var reached = platforms.Where(p => Samples(p).Any(s => p.GetYAt(s) - map.GetGroundY(s) <= MaxReach)).ToList();
                for (var pass = 0; pass < platforms.Count; pass++)
                {
                    reached.AddRange(platforms.Where(high => !reached.Contains(high) && reached.Any(low => CanReach(low, high))).ToArray());
                }

                Assert.True(reached.Count == platforms.Count, $"登れない足場があります (seed={seed}, floor={floor}): {string.Join(" / ", platforms.Except(reached))}");
            }
        }
    }

    /// <summary>ジャンプの最高到達点(3.76m)に余裕を持たせた、登れる高さの差。</summary>
    private const float MaxReach = 2.7f;

    private static IEnumerable<float> Samples(PlatformDef p)
    {
        for (var s = p.SStart; s <= p.SEnd; s += 0.25f)
        {
            yield return s;
        }
    }

    private static bool CanReach(PlatformDef low, PlatformDef high) =>
        HorizontalGap(low, high) is var gap && gap > 0f
            ? gap <= 3.5f && high.GetYAt(low.SStart) - low.GetYAt(high.SStart) <= MaxReach
            : Samples(high).Any(s => low.ContainsS(s) && high.GetYAt(s) - low.GetYAt(s) <= MaxReach);

    [Fact]
    public void Fighter_WalksSmoothlyUpAndDownSlope_BetweenGroundAndPlatform()
    {
        var map = new LineMap(0f, 30f, 0f,
        [
            PlatformDef.Slope(5f, 10f, 0f, 2.3f),
            new PlatformDef(10f, 15f, 2.3f),
            PlatformDef.Slope(15f, 20f, 2.3f, 0f),
        ]);
        var spec = FighterSpec.Default;
        var fighter = FighterState.CreateGrounded(map, 4f, spec);

        // 地面(4m) → 上り坂(5〜10m) → 水平足場(10〜15m) → 下り坂(15〜20m) → 地面(20m〜) を一度も浮かずに歩き通せる
        var reachedTop = false;
        var returnedToGround = false;
        for (var tick = 0; tick < 240 && !returnedToGround; tick++)
        {
            fighter = FighterSim.Step(in fighter, new InputFrame(InputButtons.Right), spec, map, out _);
            Assert.True(fighter.Grounded, $"tick={tick}, s={fighter.S:F2}, y={fighter.Y:F2} で地面から浮きました");
            if (fighter.S >= 10.5f && fighter.S <= 14.5f)
            {
                Assert.InRange(fighter.Y, 2.27f, 2.33f);
                reachedTop = true;
            }

            if (reachedTop && fighter.S >= 20.5f)
            {
                Assert.InRange(fighter.Y, -0.02f, 0.02f);
                returnedToGround = true;
            }
        }

        Assert.True(reachedTop, "上り坂から1段目足場へ登れませんでした。");
        Assert.True(returnedToGround, "下り坂から地面へシームレスに降りられませんでした。");
    }

    [Fact]
    public void GenerateWithSplit_ProducesValidMidSplit_ThatMergesAtBothEnds()
    {
        var splitCount = 0;
        for (uint seed = 1; seed <= 40; seed++)
        {
            var platforms = PlatformGenerator.GenerateWithSplit(
                seed, floor: 3, minS: 4f, maxS: 36f, groundY: 0f, isBossStage: false, isAreaBoss: false, out var midSplit);
            if (midSplit is not { } split)
            {
                continue;
            }

            splitCount++;
            Assert.True(split.SplitStartS >= 4f && split.SplitEndS <= 36f);
            Assert.True(split.SplitEndS - split.SplitStartS >= 10f);
            Assert.True(split.UpperLateralOffset < -2.5f);

            // 分岐点と合流点で 0 に戻り、中央で 1.0 になる
            Assert.Equal(0f, split.GetCurveWeight(split.SplitStartS), 4);
            Assert.Equal(0f, split.GetCurveWeight(split.SplitEndS), 4);
            Assert.Equal(1f, split.GetCurveWeight((split.SplitStartS + split.SplitEndS) * 0.5f), 4);

            // 1段目のデッキが分岐の全長を覆い、坂道はない
            Assert.DoesNotContain(platforms, p => p.IsSlope);
            Assert.Contains(new PlatformDef(split.SplitStartS, split.SplitEndS, PlatformGenerator.Tier1Height), platforms);
            Assert.Contains(platforms, p => p.Y == PlatformGenerator.Tier2Height);
        }

        Assert.True(splitCount >= 10, $"長い戦闘マップでの道中分岐の出現数が少なすぎます: {splitCount}/40");
    }

    /// <summary>起伏も含む実際の分岐マップで、歩けば地上ルートを、入口で跳び乗れば上ルートを進み、出口で合流する。</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GeneratedSplit_WalkKeepsFrontLane_AndEntranceJumpEntersUpperLane(bool jumps)
    {
        var spec = FighterSpec.Default;
        var rules = new RunRules(new LineMap(1f, 59f, 0f), spec);
        var (flat, sloped) = (0, 0);
        for (uint seed = 1; seed <= 20; seed++)
        {
            for (var floor = 1; floor <= RunRules.FloorCount; floor++)
            {
                var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
                var map = rules.GetActiveMap(new RunState { Seed = seed, Chapter = chapter, Stage = stage, IsAreaBoss = isAreaBoss });
                if (map.MidSplit is not { } split)
                {
                    continue;
                }

                _ = map.GroundProfile.Count == 0 ? flat++ : sloped++;
                var label = $"seed={seed}, floor={floor}";
                var state = FighterState.CreateGrounded(map, split.SplitStartS + 0.1f, spec);
                if (jumps)
                {
                    state = FighterSim.Step(state, new InputFrame(InputButtons.Jump), spec, map, out _);
                    for (var tick = 0; tick < 120 && !state.Grounded; tick++)
                    {
                        state = FighterSim.Step(state, InputFrame.Empty, spec, map, out _);
                    }

                    Assert.True(state.Grounded && state.DepthLane == 1, $"デッキに乗れません: {label}");
                }

                for (var tick = 0; tick < 1200 && state.S < split.SplitEndS + 0.2f; tick++)
                {
                    state = FighterSim.Step(state, new InputFrame(InputButtons.Right), spec, map, out _);
                    if (state.S <= split.SplitEndS)
                    {
                        Assert.True(state.Grounded && state.DepthLane == (jumps ? 1 : 0), $"{label}, s={state.S}, y={state.Y}");
                        Assert.Equal(!jumps, state.Y == map.GetGroundY(state.S));
                    }
                }

                for (var tick = 0; tick < 120 && !state.Grounded; tick++)
                {
                    state = FighterSim.Step(state, InputFrame.Empty, spec, map, out _);
                }

                Assert.True(state.S >= split.SplitEndS, label);
                Assert.Equal((true, map.GetGroundY(state.S), 0), (state.Grounded, state.Y, state.DepthLane));
            }
        }

        Assert.True(flat > 0 && sloped > 0, $"flat={flat}, sloped={sloped}");
    }

    private static float HorizontalGap(PlatformDef a, PlatformDef b)
    {
        if (a.SEnd < b.SStart)
        {
            return b.SStart - a.SEnd;
        }

        if (b.SEnd < a.SStart)
        {
            return a.SStart - b.SEnd;
        }

        return 0f;
    }
}