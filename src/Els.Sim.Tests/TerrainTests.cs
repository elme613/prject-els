using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

/// <summary>地面の起伏（<see cref="LineMap.GetGroundY"/>）の上での移動と、起伏・足場のプロシージャル生成の検証。</summary>
public sealed class TerrainTests
{
    private static readonly FighterSpec Spec = FighterSpec.Default;

    private static readonly Dictionary<string, GroundPoint[]> Profiles = new()
    {
        ["Uphill"] = [new(2f, 0f), new(28f, 3.8f)],
        ["Downhill"] = [new(2f, 3.8f), new(28f, 0f)],
        ["Terrace"] = [new(4f, 0f), new(10f, 2f), new(15f, 2f), new(21f, 3.8f)],
        ["Hill"] = [new(4f, 0f), new(11.5f, 2.6f), new(16f, 2.6f), new(23.5f, 0f)],
        ["Valley"] = [new(2f, 2.4f), new(9f, 0f), new(20f, 0f), new(27f, 2.4f)],
    };

    private static LineMap CreateMap(string profile, params PlatformDef[] platforms) =>
        new(0f, 30f, 0f, platforms, groundProfile: Profiles[profile]);

    public static TheoryData<string, InputButtons> Moves
    {
        get
        {
            var data = new TheoryData<string, InputButtons>();
            foreach (var name in Profiles.Keys)
            {
                foreach (var buttons in (InputButtons[])[Right, Left, Right | Dash, Left | Dash])
                {
                    data.Add(name, buttons);
                }
            }

            return data;
        }
    }

    [Fact]
    public void GetGroundY_InterpolatesAndClamps_AndSurvivesDerivedMaps()
    {
        var map = CreateMap("Terrace");
        foreach (var m in (LineMap[])[map, map.WithBounds(5f, 20f), map.WithPlatforms([new(8f, 12f, 4.5f)])])
        {
            Assert.Equal(Profiles["Terrace"], m.GroundProfile);
            Assert.Equal((0f, 0f, 1f, 2f, 2f, 3.8f, 3.8f), (m.GetGroundY(-5f), m.GetGroundY(4f), m.GetGroundY(7f), m.GetGroundY(10f),
                m.GetGroundY(12f), m.GetGroundY(21f), m.GetGroundY(99f)));
        }

        var flat = new LineMap(0f, 30f, 1.5f);
        Assert.Empty(flat.GroundProfile);
        Assert.Equal(1.5f, flat.GetGroundY(12f));
        Assert.Equal(2f, FighterState.CreateGrounded(map, 12f, Spec).Y);
    }

    [Fact]
    public void Constructor_ValidatesProfileAndPlatformHeights()
    {
        Assert.Throws<ArgumentException>(() => new LineMap(0f, 30f, 0f, groundProfile: [new(5f, 0f), new(4f, 1f)]));
        Assert.Throws<ArgumentException>(() => new LineMap(0f, 30f, 0f, groundProfile: [new(5f, 0f), new(5f, 1f)]));

        // 平地なら有効な高さでも、坂の途中で埋まる足場は拒む。
        Assert.Throws<ArgumentException>(() => CreateMap("Uphill", new PlatformDef(22f, 27f, 2.3f)));
        Assert.Throws<ArgumentException>(() => CreateMap("Uphill", PlatformDef.Slope(20f, 27f, 5f, 0f)));
        var map = CreateMap("Uphill");
        _ = CreateMap("Uphill", PlatformDef.Slope(10f, 15f, map.GetGroundY(10f), map.GetGroundY(15f) + 2.3f));
    }

    [Theory]
    [MemberData(nameof(Moves))]
    public void WalkAndDash_StickToGround(string profile, InputButtons buttons)
    {
        var map = CreateMap(profile);
        var toRight = (buttons & Right) != 0;
        var state = FighterState.CreateGrounded(map, toRight ? 0.5f : 29.5f, Spec);
        for (var tick = 0; tick < 600 && (toRight ? state.S < 29.5f : state.S > 0.5f); tick++)
        {
            var before = state.S;
            state = FighterSim.Step(state, new InputFrame(buttons), Spec, map, out var events);
            Assert.True(state.Grounded, $"浮きました: tick={tick}, s={state.S}, y={state.Y}");
            Assert.Equal(map.GetGroundY(state.S), state.Y);
            Assert.Equal(FighterEvents.None, events & (FighterEvents.LeftGround | FighterEvents.Landed));
            Assert.True(tick < 10 || MathF.Abs(state.S - before) > 0.05f, $"引っかかりました: tick={tick}, s={state.S}");
        }

        Assert.True(toRight ? state.S >= 29.5f : state.S <= 0.5f, $"渡りきれません: s={state.S}");
    }

    [Theory]
    [MemberData(nameof(Moves))]
    public void Jump_LandsOnGround_WithoutSinking(string profile, InputButtons buttons)
    {
        var map = CreateMap(profile);
        for (var s = 3f; s <= 27f; s += 1f)
        {
            var state = FighterState.CreateGrounded(map, s, Spec);
            state = FighterSim.Step(state, new InputFrame(Jump | buttons), Spec, map, out _);
            Assert.False(state.Grounded);
            for (var tick = 0; tick < 120 && !state.Grounded; tick++)
            {
                state = FighterSim.Step(state, new InputFrame(buttons), Spec, map, out _);
                Assert.True(state.Y >= map.GetGroundY(state.S), $"埋まりました: s={state.S}, y={state.Y}");
            }

            Assert.True(state.Grounded);
            Assert.Equal(map.GetGroundY(state.S), state.Y);
        }
    }

    [Fact]
    public void Falling_LandsOnInclinedPlatform_WhenMovingUphill()
    {
        var map = CreateMap("Uphill", PlatformDef.Slope(8f, 20f, 4f, 7.6f));
        for (var i = 0; i < 40; i++)
        {
            var state = FighterState.CreateGrounded(map, 9f, Spec) with
            {
                Y = 6f + (i * 0.02f), VelS = 10f, Grounded = false, DashMomentum = true, Locomotion = FighterLocomotionState.Fall,
            };
            for (var tick = 0; tick < 120 && !state.Grounded; tick++)
            {
                state = FighterSim.Step(state, new InputFrame(Right | Dash), Spec, map, out _);
            }

            Assert.True(state.S > 20f || state.Y > map.GetGroundY(state.S) + 1f, $"斜めの足場をすり抜けました: i={i}, s={state.S}, y={state.Y}");
        }
    }

    [Fact]
    public void Push_KeepsFightersOnSlope()
    {
        var map = CreateMap("Hill");
        FighterState[] fighters =
        [
            FighterState.CreateGrounded(map, 8f, Spec),
            FighterState.CreateGrounded(map, 8.2f, Spec, team: FighterState.EnemyTeam),
        ];
        var world = new WorldState();
        CombatWorld.Step(fighters, new InputFrame[2], [Spec, Spec], map, new FighterEvents[2], ref world);
        Assert.True(fighters[1].S - fighters[0].S > 0.5f);
        Assert.All(fighters, f => Assert.Equal((true, map.GetGroundY(f.S)), (f.Grounded, f.Y)));
    }

    [Theory]
    [InlineData("Hill", 1)]
    [InlineData("Valley", 1)]
    [InlineData("Hill", -1)]
    public void HorizontalArrow_HitsTargetAcrossSlope(string profile, int facing)
    {
        var map = CreateMap(profile);
        var bow = FighterSpec.ForWeapon(WeaponKind.Bow);
        var from = facing > 0 ? 5f : 10f;
        FighterState[] fighters =
        [
            FighterState.CreateGrounded(map, from, bow, facing),
            FighterState.CreateGrounded(map, from + (facing * 4f), Spec, -facing, FighterState.EnemyTeam),
        ];
        var hp = fighters[1].Hp;
        var world = new WorldState();
        var projectiles = new ProjectileState[CombatWorld.MaxProjectiles];
        for (var i = 0; i < 60; i++)
        {
            CombatWorld.Step(
                fighters, [new(i == 0 ? AttackX : None), new(None)], [bow, Spec], map, new FighterEvents[2], ref world, projectiles);
        }

        Assert.True(fighters[1].Hp < hp);
    }

    private static LineMap GetMap(RunRules rules, uint seed, int floor)
    {
        var (chapter, stage, isAreaBoss) = RunRules.FromFloor(floor);
        return rules.GetActiveMap(new RunState { Seed = seed, Chapter = chapter, Stage = stage, IsAreaBoss = isAreaBoss });
    }

    [Fact]
    public void GenerateLayout_NeverRepeatsShapeOrTemplate_AndShowsEveryKind()
    {
        var shapes = new HashSet<GroundShape>();
        var templates = new HashSet<PlatformTemplate>();
        var rules = new RunRules(new LineMap(1f, 59f, 0f), Spec);
        for (uint seed = 0; seed < 200; seed++)
        {
            TerrainLayout? previous = null;
            for (var floor = 1; floor <= RunRules.FloorCount; floor++)
            {
                var map = GetMap(rules, seed, floor);
                var isAreaBoss = floor == RunRules.FloorCount;
                var isBoss = isAreaBoss || floor % RunRules.StagesPerChapter == 0;
                var layout = PlatformGenerator.GenerateLayout(seed, floor, map.MinS, map.MaxS, 0f, isBoss, isAreaBoss);
                Assert.Equal(layout.GroundProfile, map.GroundProfile);
                Assert.Equal(layout.Platforms, map.Platforms);
                if (isBoss)
                {
                    Assert.Equal((GroundShape.Flat, 0), (layout.Shape, layout.GroundProfile.Length));
                    Assert.Null(layout.MidSplit);
                }

                if (layout.MidSplit is not null)
                {
                    Assert.True(layout.Shape is GroundShape.Flat or GroundShape.Uphill or GroundShape.Downhill);
                }

                // ボス戦同士（3-8 とエリアボス）だけは平地が続く。
                Assert.True(previous is null || previous.Shape != layout.Shape || floor == RunRules.FloorCount, $"seed={seed}, floor={floor}");
                Assert.NotEqual(previous?.Template, layout.Template);

                for (var i = 1; i < layout.GroundProfile.Length; i++)
                {
                    var (a, b) = (layout.GroundProfile[i - 1], layout.GroundProfile[i]);
                    Assert.True(MathF.Abs(b.Y - a.Y) / (b.S - a.S) <= PlatformGenerator.MaxGroundSlope, $"急すぎます: {a} → {b}");
                }

                shapes.Add(layout.Shape);
                templates.Add(layout.Template);
                previous = layout;
            }
        }

        Assert.Equal(Enum.GetValues<GroundShape>().Length, shapes.Count);
        Assert.Equal(Enum.GetValues<PlatformTemplate>().Length, templates.Count);
    }

    /// <summary>生成された実際の地形で、でたらめな操作を続けても、地面に埋まらず、接地中は必ず床の上にいる。</summary>
    [Fact]
    public void RandomPlay_StaysOnGeneratedTerrain()
    {
        InputButtons[] choices = [Left, Right, Right | Dash, Left | Dash, Jump, Down, Up | Skill3, Down | Skill3, AttackZ, AttackX, Skill1, Skill2, Skill4];
        for (uint seed = 1; seed <= 4; seed++)
        {
            var spec = FighterSpec.ForWeapon((WeaponKind)(seed % 3));
            var rules = new RunRules(new LineMap(1f, 59f, 0f), spec);
            var random = new Random((int)seed);
            for (var floor = 1; floor <= RunRules.FloorCount; floor++)
            {
                var map = GetMap(rules, seed, floor);
                var state = FighterState.CreateGrounded(map, map.MinS + 3f, spec);
                var buttons = None;
                for (var i = 0; i < 1500; i++)
                {
                    if (i % 8 == 0)
                    {
                        buttons = choices[random.Next(choices.Length)] | (random.Next(2) == 0 ? (i / 400 % 2 == 0 ? Right : Left) : None);
                    }

                    state.RefillResources(spec);
                    state.ResetSkillCooldowns();
                    state = FighterSim.Step(state, new InputFrame(buttons), spec, map, out _);
                    Assert.True(state.Y >= map.GetGroundY(state.S) - 0.001f, $"seed={seed}, floor={floor}, s={state.S}, y={state.Y}");
                    Assert.True(
                        !state.Grounded || map.IsSupported(state.S, state.Y, state.DepthLane), $"seed={seed}, floor={floor}, s={state.S}, y={state.Y}");
                }
            }
        }
    }
}
