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
    public void Generate_VariesAcrossFloorsAndSeeds_AndIncludesSlopes()
    {
        var layouts = new HashSet<string>();
        var sawSlope = false;
        for (var floor = 1; floor <= 16; floor++)
        {
            var platforms = PlatformGenerator.Generate(777u, floor, minS: 1f, maxS: 22f, groundY: 0f);
            layouts.Add(string.Join("|", platforms));
            if (platforms.Any(p => p.IsSlope))
            {
                sawSlope = true;
            }
        }

        Assert.True(layouts.Count >= 8, $"フロアごとのバリエーションが不足しています: {layouts.Count}");
        Assert.True(sawSlope, "プロシージャル生成に坂道テンプレートが含まれていません。");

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

                // すべての足場・坂道が境界内・有効な高さ・最小幅を満たす
                foreach (var p in platforms)
                {
                    Assert.True(p.SStart >= map.MinS && p.SEnd <= map.MaxS, $"範囲外: {p}");
                    Assert.True(p.SEnd - p.SStart >= 2.5f, $"幅不足: {p}");
                    if (p.IsSlope)
                    {
                        Assert.True(p.MinY >= map.GroundY && p.MaxY <= PlatformGenerator.Tier2Height, $"坂道の高さ不正: {p}");
                    }
                    else
                    {
                        Assert.True(p.Y is PlatformGenerator.Tier1Height or PlatformGenerator.Tier2Height, $"想定外の高さ: {p}");
                    }

                    Assert.True(p.IsOneWay);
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

                // 2段目がある場合は、水平距離 3.5m 以内に1段目が存在する（確実に登れる）
                var tier1 = flats.Where(p => MathF.Abs(p.Y - PlatformGenerator.Tier1Height) < 0.01f).ToArray();
                var tier2 = flats.Where(p => MathF.Abs(p.Y - PlatformGenerator.Tier2Height) < 0.01f).ToArray();
                Assert.NotEmpty(tier1);
                foreach (var high in tier2)
                {
                    var reachable = tier1.Any(low => HorizontalGap(low, high) <= 3.5f);
                    Assert.True(reachable, $"2段目に登れません (seed={seed}, floor={floor}): {high}");
                }
            }
        }
    }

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

            // 入口の上り坂と出口の下り坂、および中央の1段目空中ブリッジが存在する
            Assert.Contains(platforms, p => p.IsSlope && p.YStart == 0f && p.YEnd == PlatformGenerator.Tier1Height);
            Assert.Contains(platforms, p => p.IsSlope && p.YStart == PlatformGenerator.Tier1Height && p.YEnd == 0f);
            Assert.Contains(platforms, p => !p.IsSlope && p.Y == PlatformGenerator.Tier1Height);
        }

        Assert.True(splitCount >= 10, $"長い戦闘マップでの道中分岐の出現数が少なすぎます: {splitCount}/40");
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