using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

/// <summary>道中分岐の手前ルートと奥ルートの間を、奥行きの離れた区間で行き来できないことの検証。</summary>
public sealed class DepthLaneTests
{
    private const float Deck = PlatformGenerator.Tier1Height;
    private const float Top = PlatformGenerator.Tier2Height;

    private static readonly MidSplitDef Split = new(8f, 32f, -3.8f);

    private static readonly LineMap Map = new(
        0f, 40f, 0f,
        [new(8f, 32f, Deck), new(17f, 23f, Top)],
        Split);

    /// <summary>奥ルートの端が地面まで下がる坂道になっている地形。</summary>
    private static readonly LineMap RampMap = new(
        0f, 40f, 0f,
        [new(12f, 28f, Deck), PlatformDef.Slope(8f, 12f, 0f, Deck), PlatformDef.Slope(28f, 32f, Deck, 0f)],
        Split);

    private static readonly FighterSpec Spec = FighterSpec.Default;

    private static FighterState Stand(float s, float y, byte lane, byte team = FighterState.PlayerTeam) =>
        FighterState.CreateGrounded(Map, s, Spec, team: team) with { Y = y, DepthLane = lane };

    private static FighterState Step(FighterState state, InputButtons buttons = None) =>
        FighterSim.Step(state, new InputFrame(buttons), Spec, Map, out _);

    [Fact]
    public void AlignmentAndLanes_FollowSplitCurve()
    {
        Assert.False(Map.IsDepthSeparated(7.9f));
        Assert.False(Map.IsDepthSeparated(8.5f));
        Assert.True(Map.IsDepthSeparated(20f));
        Assert.False(Map.IsDepthSeparated(31.5f));
        Assert.Equal((0f, -3.8f, 0f), (Split.GetLateralOffset(20f, 0), Split.GetLateralOffset(20f, 1), Split.GetLateralOffset(40f, 1)));
        Assert.False(Map.AreDepthsAligned(20f, 0, 20f, 1));
        Assert.True(Map.AreDepthsAligned(8.5f, 0, 8.5f, 1));
        Assert.True(Map.AreDepthsAligned(10f, 1, 12f, 1)); // 同じ道の上なら、曲がりによる横ずれは問わない。

        Assert.Equal((0, 1), (Map.ResolveDepthLane(20f, 5f, 0), Map.ResolveDepthLane(20f, 0f, 1)));
        Assert.Equal((1, 0), (Map.ResolveDepthLane(8.5f, Deck, 0), Map.ResolveDepthLane(8.5f, 0f, 1)));
        Assert.Equal((0, 0), (Map.ResolveDepthLane(8.5f, 0.3f, 0), Map.ResolveDepthLane(8.5f, Deck - 0.1f, 1)));
        Assert.Equal((1, 0), (RampMap.ResolveDepthLane(8.5f, 0.3f, 0), RampMap.ResolveDepthLane(8.5f, 0f, 1)));
        Assert.Equal(0, Map.ResolveDepthLane(5f, 3f, 1));
        Assert.Equal(0, new LineMap(0f, 40f, 0f).ResolveDepthLane(20f, 3f, 1));
    }

    [Fact]
    public void WithBounds_KeepsMidSplit() => Assert.Equal(Split, Map.WithBounds(5f, 35f).MidSplit);

    [Theory]
    [InlineData(10f)]
    [InlineData(14f)]
    [InlineData(20f)]
    [InlineData(30f)]
    public void FrontLane_JumpNeverLandsOnUpperRoute(float s)
    {
        var state = Step(Stand(s, 0f, 0), Jump);
        var peak = 0f;
        for (var i = 0; i < 120 && !state.Grounded; i++)
        {
            // 2段ジャンプと空中攻撃（上昇中でも台に乗れる）も混ぜる。
            state = Step(state, i == 20 ? Jump : i == 24 ? AttackZ : None);
            peak = MathF.Max(peak, state.Y);
            Assert.Equal(0, state.DepthLane);
        }

        Assert.True(peak > Deck + 0.5f, $"足場より高く跳べていません: {peak}");
        Assert.Equal((true, 0f), (state.Grounded, state.Y));
    }

    [Theory]
    [InlineData(10.5f)]
    [InlineData(14f)]
    [InlineData(20f)]
    [InlineData(29.5f)]
    public void UpperLane_CannotDropFromLowestFloor(float s)
    {
        var y = Map.GetFloorBelow(s, Deck, 1);
        Assert.False(Map.CanDropThrough(s, y, 1));
        var state = Stand(s, y, 1);
        for (var i = 0; i < 60; i++)
        {
            state = Step(state, i % 4 < 2 ? Down : None);
            Assert.Equal((true, y, 1), (state.Grounded, state.Y, state.DepthLane));
        }
    }

    [Fact]
    public void UpperLane_DropsFromTier2ToTier1Only()
    {
        Assert.True(Map.CanDropThrough(20f, Top, 1));
        var state = Step(Stand(20f, Top, 1), Down);
        Assert.False(state.Grounded);
        for (var i = 0; i < 60; i++)
        {
            state = Step(state, i % 4 < 2 ? None : Down);
        }

        Assert.Equal((true, Deck, 1), (state.Grounded, state.Y, state.DepthLane));
    }

    [Fact]
    public void UpperLane_FallingBelowDeck_IsCaughtByDeck()
    {
        Assert.True(Map.TryFindLanding(20f, 1f, 0.5f, null, out var y, 1));
        Assert.Equal(Deck, y);
        Assert.Equal(Deck, Map.GetFloorBelow(20f, 0f, 1));
        Assert.False(Map.IsSupported(20f, 0f, 1));
        Assert.Equal(0f, Map.GetFloorBelow(20f, 10f, 0));
    }

    [Theory]
    [InlineData(6f, 36f, Right)]
    [InlineData(34f, 4f, Left)]
    public void WalkingOnGround_StaysOnFrontLane(float from, float to, InputButtons direction)
    {
        foreach (var buttons in (InputButtons[])[direction, direction | Dash])
        {
            var state = Stand(from, 0f, 0);
            for (var i = 0; i < 900 && MathF.Abs(state.S - to) > 0.5f; i++)
            {
                state = Step(state, buttons);
                Assert.Equal((true, 0f, 0), (state.Grounded, state.Y, state.DepthLane));
            }

            Assert.InRange(state.S, to - 0.6f, to + 0.6f);
        }
    }

    [Theory]
    [InlineData(6f, 8.2f, 36f, Right)]
    [InlineData(34f, 31.8f, 4f, Left)]
    public void JumpingOntoDeck_EntersUpperLane_AndMergesAtOtherEnd(float from, float jumpAt, float to, InputButtons direction)
    {
        var state = Stand(from, 0f, 0);
        var sign = direction == Right ? 1f : -1f;
        var jumped = false;
        for (var i = 0; i < 900 && MathF.Abs(state.S - to) > 0.5f; i++)
        {
            var jump = !jumped && (state.S - jumpAt) * sign >= 0f;
            jumped |= jump;
            state = Step(state, jump ? direction | Jump : direction);
            if (Map.IsDepthSeparated(state.S))
            {
                Assert.Equal(1, state.DepthLane);
                Assert.True(state.Y >= Deck, $"s={state.S}, y={state.Y}");
            }
        }

        Assert.InRange(state.S, to - 0.6f, to + 0.6f);
        Assert.Equal((true, 0f, 0), (state.Grounded, state.Y, state.DepthLane));
    }

    /// <summary>デッキに届かない高さのまま分岐区間へ入ったら、デッキへ引き上げられずに手前の地面へ降りる。</summary>
    [Fact]
    public void JumpingTooLate_StaysOnFrontLane()
    {
        var state = Step(Stand(9.5f, 0f, 0), Jump | Right);
        for (var i = 0; i < 120 && !state.Grounded; i++)
        {
            state = Step(state, Right);
            Assert.Equal(0, state.DepthLane);
        }

        Assert.True(Map.IsDepthSeparated(state.S));
        Assert.Equal((true, 0f), (state.Grounded, state.Y));
    }

    [Theory]
    [InlineData(8.3f, 34f, Right)]
    [InlineData(9f, 34f, Right)]
    [InlineData(31f, 6f, Left)]
    public void DroppingFromMergingDeck_LeadsThroughFrontLane(float from, float to, InputButtons direction)
    {
        Assert.False(Map.IsDepthSeparated(from));
        var state = Step(Stand(from, Map.GetFloorBelow(from, Deck), 1), Down | direction);
        Assert.False(state.Grounded);
        for (var i = 0; i < 900 && MathF.Abs(state.S - to) > 0.5f; i++)
        {
            state = Step(state, direction);
            Assert.Equal(0, state.DepthLane);
        }

        Assert.InRange(state.S, to - 0.6f, to + 0.6f);
        Assert.Equal(0f, state.Y);
    }

    /// <summary>奥は坂道の低い位置。高さは手前の相手と重なるが、奥行きは離れている。</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void SeparatedDepths_DoNotPushOrHit(byte targetLane, bool touches)
    {
        const float s = 10f;
        var y = RampMap.GetFloorBelow(s, Deck, 1);
        Assert.True(RampMap.IsDepthSeparated(s));

        FighterState[] fighters = [Stand(s, 0f, 0), Stand(s + 0.3f, targetLane == 0 ? 0f : y, targetLane, FighterState.EnemyTeam)];
        FighterSpec[] specs = [Spec, Spec];
        var events = new FighterEvents[2];
        var world = new WorldState();
        var hp = fighters[1].Hp;
        CombatWorld.Step(fighters, [new(None), new(None)], specs, RampMap, events, ref world);
        Assert.Equal(touches, fighters[1].S - fighters[0].S > 0.31f);

        for (var i = 0; i < 40; i++)
        {
            CombatWorld.Step(fighters, [new(i == 0 ? AttackZ : None), new(None)], specs, RampMap, events, ref world);
        }

        Assert.Equal(touches, fighters[1].Hp < hp);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void Projectiles_InheritLane_AndMissOtherRoute(byte targetLane, bool hits)
    {
        var bow = FighterSpec.ForWeapon(WeaponKind.Bow);
        FighterState[] fighters =
        [
            FighterState.CreateGrounded(Map, 14f, bow),
            Stand(17f, 0f, targetLane, FighterState.EnemyTeam),
        ];
        FighterSpec[] specs = [bow, Spec];
        var events = new FighterEvents[2];
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        var world = new WorldState();
        var hp = fighters[1].Hp;
        var fired = false;
        for (var i = 0; i < 60; i++)
        {
            // 高さの差で外れたのではないことを示すため、相手を弾と同じ高さに置き続ける。
            fighters[1] = fighters[1] with { S = 17f, Y = 0f };
            CombatWorld.Step(fighters, [new(i == 0 ? AttackX : None), new(None)], specs, Map, events, ref world, projectiles);
            fired |= projectiles[0].Active;
            Assert.Equal(0, projectiles[0].DepthLane);
        }

        Assert.True(fired);
        Assert.Equal(hits, fighters[1].Hp < hp);
    }

    /// <summary>生成された実際の分岐マップで、でたらめな操作（瞬間移動も含む）を続けても、離れた区間でレーンが入れ替わらない。</summary>
    [Fact]
    public void RandomPlay_NeverSwitchesLane_WhereDepthsAreSeparated()
    {
        InputButtons[] choices = [Left, Right, Right | Dash, Left | Dash, Jump, Down, Up | Skill3, Down | Skill3, AttackZ, AttackX, Skill1, Skill2, Skill4];
        var visited = new int[2];
        for (uint seed = 1; seed <= 30; seed++)
        {
            var platforms = PlatformGenerator.GenerateWithSplit(seed, 3, 4f, 36f, 0f, false, false, out var split);
            if (split is null)
            {
                continue;
            }

            var map = new LineMap(4f, 36f, 0f, platforms, split);
            var spec = FighterSpec.ForWeapon(seed % 2 == 0 ? WeaponKind.Staff : WeaponKind.Greatsword);
            var random = new Random((int)seed);
            var state = FighterState.CreateGrounded(map, 5f, spec);
            var buttons = None;
            for (var i = 0; i < 6000; i++)
            {
                if (i % 8 == 0)
                {
                    buttons = choices[random.Next(choices.Length)] | (random.Next(2) == 0 ? Right : None);
                }

                var before = state;
                state.RefillResources(spec);
                state.ResetSkillCooldowns();
                state = FighterSim.Step(state, new InputFrame(buttons), spec, map, out _);
                if (!map.IsDepthSeparated(state.S))
                {
                    continue;
                }

                visited[state.DepthLane]++;
                if (map.IsDepthSeparated(before.S))
                {
                    Assert.Equal(before.DepthLane, state.DepthLane);
                }

                if (state.Grounded)
                {
                    Assert.True(map.IsSupported(state.S, state.Y, state.DepthLane), $"seed={seed}, s={state.S}, y={state.Y}, lane={state.DepthLane}");
                }
            }
        }

        Assert.True(visited[0] > 500 && visited[1] > 500, $"front={visited[0]}, upper={visited[1]}");
    }

    [Fact]
    public void SpawnedEnemies_StandOnTheirOwnRoute()
    {
        var (front, upper) = (0, 0);
        for (uint seed = 1; seed <= 12; seed++)
        {
            var rules = new RunRules(new LineMap(1f, 59f, 0f), Spec);
            var state = new RunSnapshot();
            RunSim.Start(rules, seed, state);
            for (var stage = 1; stage < RunRules.StagesPerChapter; stage++)
            {
                Assert.True(RunSim.DebugJumpToStage(rules, state, 3, stage));
                var map = rules.GetActiveMap(state.Run);
                foreach (var enemy in state.Fighters[RunRules.FirstMinion..])
                {
                    if (enemy.IsDefeated || !map.IsDepthSeparated(enemy.S))
                    {
                        continue;
                    }

                    Assert.Equal(enemy.Y > map.GetGroundY(enemy.S) + 0.08f ? 1 : 0, enemy.DepthLane);
                    Assert.True(map.IsSupported(enemy.S, enemy.Y, enemy.DepthLane));
                    _ = enemy.DepthLane == 0 ? front++ : upper++;
                }
            }
        }

        Assert.True(front > 0 && upper > 0, $"front={front}, upper={upper}");
    }
}
