using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 「明るい森の古代遺跡」の見た目を、ラインのカーブに沿って組み立てる。通路と足場の上面は <see cref="LineMap"/> と厳密に一致させ、
/// 飾りはすべて、当たりのない奥側か手前の縁に置く。配置は固定のシードだけで決まる。
/// </summary>
internal sealed class StageScenery
{
    /// <summary>通路の奥の端（ラインからの横方向の距離。手前が正）。</summary>
    private const float PathFar = -3.2f;

    /// <summary>ラインの両端より外側へ、地面を延ばす長さ。</summary>
    private const float Overhang = 26f;

    /// <summary>石畳の目地の深さ。</summary>
    private const float GroutDepth = 0.05f;

    /// <summary>すり抜け足場の、ラインから手前・奥への幅と厚み。</summary>
    private const float PlatformHalfWidth = 1.12f;
    private const float PlatformThickness = 0.16f;

    /// <summary>ここから先が、石柱と結晶に囲まれたボスの祭壇広場。</summary>
    private const float SanctuaryS = 42f;
    private const float AltarS = 51f;
    private const float AltarLateral = -7f;

    private static readonly Color Soil = new("a9754a");
    private static readonly Color DarkSoil = new("8a5d40");
    private static readonly Color Rock = new("8d8371");
    private static readonly Color Crystal = new("5fe3e0");
    private static readonly Color[] Flags = [new("bdb59b"), new("aeab93"), new("c8bfa2"), new("a3a48c")];
    private static readonly Color[] SanctuaryFlags = [new("c9c6b8"), new("b9bab0"), new("d5cfbd"), new("a9b0a8")];
    private static readonly Color[] Planks = [new("c68d52"), new("b67c45"), new("d3a064"), new("a8703f")];

    public const int DefaultSeed = 20261230;

    private readonly Stage3D _stage;
    private readonly Node3D _root;
    private readonly float _near;
    private readonly int _seed;
    private readonly Random _random;
    private bool _useActiveFrame;
    private bool _buildingPlatform;

    /// <summary>通路用の細かい塗りと、背景用の大きな塗り。</summary>
    private readonly ShaderMaterial _paint = LowPolyShader.CreateMaterial(0.35f);
    private readonly ShaderMaterial _backgroundPaint = LowPolyShader.CreateMaterial(0.16f);
    private readonly StandardMaterial3D _glow = new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        EmissionEnabled = true,
        Emission = Crystal,
        EmissionEnergyMultiplier = 0.45f,
        Roughness = 0.25f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    public StageScenery(Stage3D stage, Node3D root, int seed = DefaultSeed)
    {
        _stage = stage;
        _root = root;
        _near = stage.LaneHalfWidth;
        _seed = seed;
        _random = new Random(seed);
    }

    public void Build()
    {
        BuildTerrain();
        BuildFlagstones();
        BuildForest();
        BuildRuins();
        BuildSanctuary();
        BuildUndergrowth();
        BuildEnds();
    }

    /// <summary>すり抜け足場だけを構築する。フロア切り替え時に背景を作り直さず地形だけ差し替えるために使う。</summary>
    public void BuildPlatforms(IReadOnlyList<PlatformDef>? platforms = null, bool useActiveFrame = false)
    {
        _useActiveFrame = useActiveFrame;
        _buildingPlatform = true;
        foreach (var platform in platforms ?? _stage.Map.Platforms)
        {
            BuildPlatform(platform);
        }

        _buildingPlatform = false;
        _useActiveFrame = false;
    }

    private Vector3 At(float s, float lateral, float y)
    {
        var frame = _buildingPlatform
            ? _stage.SamplePlatformFrame(s, y, _useActiveFrame)
            : _useActiveFrame ? _stage.SampleExtendedFrame(s) : _stage.SampleSceneryGroundFrame(s);
        return frame.Position + (frame.Lateral * lateral) + (Vector3.Up * y);
    }

    /// <summary>通路の奥から先の、森へ向かってなだらかに上る地面の高さ。</summary>
    private static float GetBackHeight(float s, float lateral)
    {
        var distance = Mathf.Max(PathFar - lateral, 0f);
        var rolling = (Mathf.Sin((s * 0.47f) + (lateral * 0.6f)) + Mathf.Sin((s * 0.19f) - (lateral * 0.35f))) * 0.16f;
        return (distance * 0.085f) + (rolling * Mathf.Min(distance * 0.35f, 1f));
    }

    /// <summary>通路の目地・手前の崖・奥の草地を、1続きの断面をラインに沿って並べて作る。</summary>
    private void BuildTerrain()
    {
        var b = new LowPolyMeshBuilder(11 ^ _seed) { ValueJitter = 0.075f, HueJitter = 0.015f };
        ReadOnlySpan<float> backs = [-4.4f, -6f, -8f, -10.5f, -13.5f, -17f];
        var sections = new List<Vector3[]>();
        for (var s = -Overhang; s <= _stage.Length + Overhang; s += 0.9f)
        {
            var section = new List<Vector3>
            {
                // 手前の崖は、下へ行くほど奥まった岩肌にする。
                At(s, _near - 0.7f + Scatter(0.25f), -6f),
                At(s, _near - 0.2f + Scatter(0.2f), -3f + Scatter(0.25f)),
                At(s, _near + 0.12f + Scatter(0.12f), -1.35f + Scatter(0.2f)),
                At(s, _near + 0.06f + Scatter(0.06f), -0.34f + Scatter(0.1f)),
                At(s, _near + 0.05f, -0.03f - GroutDepth),
                At(s, _near - 0.03f, -GroutDepth),
                At(s, PathFar, -GroutDepth),
                At(s, PathFar - 0.25f, 0.05f + Scatter(0.03f)),
            };
            foreach (var lateral in backs)
            {
                section.Add(At(s + Scatter(0.2f), lateral, GetBackHeight(s, lateral) + Scatter(0.05f)));
            }

            sections.Add([.. section]);
        }

        for (var i = 0; i + 1 < sections.Count; i++)
        {
            for (var j = 0; j + 1 < sections[i].Length; j++)
            {
                b.Quad(sections[i][j], sections[i + 1][j], sections[i + 1][j + 1], sections[i][j + 1], GetTerrainColor(j), ((i + j) & 1) == 0);
            }
        }

        Add("Terrain", b.Build(), _backgroundPaint);

        // 森の奥の丘。霞ませて、空との境目を埋める。
        var hills = new LowPolyMeshBuilder(12 ^ _seed) { ValueJitter = 0.06f, Wobble = 0.5f };
        for (var s = -26f; s < _stage.Length + 26f; s += 6.5f)
        {
            hills.Icosphere(
                At(s + Scatter(1.5f), -27f + Scatter(3f), -0.5f), new Vector3(7.5f, 4.6f + Scatter(1.6f), 6f), new Color("83b886").Lerp(new Color("9cc98d"), _random.NextSingle()), 2);
        }

        Add("Hills", hills.Build(), _backgroundPaint, castsShadow: false);
    }

    private static Color GetTerrainColor(int band) => band switch
    {
        0 => Rock.Darkened(0.2f),
        1 => Rock,
        2 => DarkSoil,
        3 or 4 => SceneryMeshes.Moss,
        5 => SceneryMeshes.DarkMoss,
        _ => new Color("93bd62").Lerp(new Color("7fae66"), Mathf.Clamp((band - 6) / 6f, 0f, 1f)),
    };

    /// <summary>列ごとに目地をずらして石を敷く。石の上面は、必ず本床の高さに揃える。</summary>
    private void BuildFlagstones()
    {
        const int rows = 4;
        var b = new LowPolyMeshBuilder(21 ^ _seed) { ValueJitter = 0.06f };
        var depth = (_near - PathFar) / rows;
        for (var row = 0; row < rows; row++)
        {
            var near = _near - (row * depth);
            for (var s = -Overhang + (row * 0.43f); s < _stage.Length + Overhang;)
            {
                var length = Range(0.95f, 1.6f);
                var palette = s >= SanctuaryS - 1f ? SanctuaryFlags : Flags;
                var color = palette[_random.Next(palette.Length)];
                if (_random.NextSingle() < 0.24f)
                {
                    color = color.Lerp(SceneryMeshes.Moss, 0.55f);
                }

                AddFlagstone(b, s, s + length, near, near - depth, color);
                s += length;
            }
        }

        Add("Flagstones", b.Build(), _paint);
    }

    private void AddFlagstone(LowPolyMeshBuilder b, float from, float to, float near, float far, Color color)
    {
        const float gap = 0.035f;
        const float bevel = 0.03f;
        Vector3[] corners = new Vector3[4];
        Vector3[] Ring(float inset, float y)
        {
            corners =
            [
                At(from + gap + inset, near - gap - inset, y), At(to - gap - inset, near - gap - inset, y),
                At(to - gap - inset, far + gap + inset, y), At(from + gap + inset, far + gap + inset, y),
            ];
            return corners;
        }

        var ground = _stage.Map.GroundY;
        b.Loft([Ring(0f, ground - GroutDepth), Ring(0f, ground - (bevel * 0.7f)), Ring(bevel, ground)], _ => color, capEnd: true);
    }

    /// <summary>すり抜け足場・坂道。森では木の板、祭壇広場では浮き石にする。上面と両端は論理の足場と厳密に一致する。</summary>
    private void BuildPlatform(PlatformDef platform)
    {
        var stone = platform.SStart >= SanctuaryS;
        var b = new LowPolyMeshBuilder(((int)((platform.SStart * 100f) + platform.Y)) ^ _seed) { ValueJitter = 0.07f };
        var count = Mathf.Max(1, Mathf.RoundToInt((platform.SEnd - platform.SStart) / (stone ? 1f : 0.5f)));
        for (var i = 0; i < count; i++)
        {
            var from = Mathf.Lerp(platform.SStart, platform.SEnd, (float)i / count) + (i > 0 ? 0.012f : 0f);
            var to = Mathf.Lerp(platform.SStart, platform.SEnd, (i + 1f) / count) - (i + 1 < count ? 0.012f : 0f);
            var yFrom = platform.GetYAt(from);
            var yTo = platform.GetYAt(to);
            var near = PlatformHalfWidth + Scatter(stone ? 0.03f : 0.06f);
            var far = -PlatformHalfWidth + Scatter(stone ? 0.03f : 0.06f);
            var thickness = PlatformThickness + (stone ? Range(0.04f, 0.12f) : 0f);
            var color = stone ? SanctuaryFlags[_random.Next(SanctuaryFlags.Length)] : Planks[_random.Next(Planks.Length)];
            var taper = stone ? 0.16f : 0f;
            Vector3[] bottom =
            [
                At(from + (taper * 0.5f), near - taper, yFrom - thickness), At(to - (taper * 0.5f), near - taper, yTo - thickness),
                At(to - (taper * 0.5f), far + taper, yTo - thickness), At(from + (taper * 0.5f), far + taper, yFrom - thickness),
            ];
            Vector3[] top = [At(from, near, yFrom), At(to, near, yTo), At(to, far, yTo), At(from, far, yFrom)];
            b.Loft([bottom, top], _ => color, capStart: true, capEnd: true);
            var midY = (yFrom + yTo) * 0.5f;
            if ((stone || i % 3 == 1) && midY > _stage.Map.GroundY + 0.4f)
            {
                // 縁から垂れる苔。上面には出さない。
                AddHangingMoss(b, Mathf.Lerp(from, to, 0.5f), near, midY);
            }
        }

        AddSupports(b, platform, stone);
        Add("Platform", b.Build(), _paint);
    }

    private void AddHangingMoss(LowPolyMeshBuilder b, float s, float near, float y)
    {
        var width = Range(0.12f, 0.24f);
        var a = At(s - width, near + 0.012f, y - 0.012f);
        var c = At(s + width, near + 0.012f, y - 0.012f);
        b.Triangle(a, c, At(s + Scatter(0.06f), near + 0.02f, y - Range(0.16f, 0.34f)), SceneryMeshes.Moss);
    }

    /// <summary>足場・坂道を奥から支える柱と梁。キャラクターの通る面より奥に立てる。</summary>
    private void AddSupports(LowPolyMeshBuilder b, PlatformDef platform, bool stone)
    {
        const float lateral = -PlatformHalfWidth - 0.16f;
        var posts = Mathf.Max(2, Mathf.CeilToInt((platform.SEnd - platform.SStart) / 4f) + 1);
        for (var i = 0; i < posts; i++)
        {
            var s = Mathf.Lerp(platform.SStart + 0.35f, platform.SEnd - 0.35f, i / (posts - 1f));
            var y = platform.GetYAt(s);
            if (y - _stage.Map.GroundY < 0.45f)
            {
                continue;
            }

            var underside = y - PlatformThickness;
            var frame = _stage.SamplePlatformFrame(s, y, _useActiveFrame);
            var radius = stone ? 0.24f : 0.12f;
            b.Transform = new Transform3D(new Basis(frame.Tangent, Vector3.Up, frame.Lateral), At(s, lateral, 0f));
            b.Loft(
                stone ? 8 : 6, stone ? SanctuaryFlags[1] : Planks[3],
                [new(-0.1f, radius * 1.25f, radius * 1.25f), new(0.25f, radius, radius), new(y - 0.02f, radius * 0.9f, radius * 0.9f)]);
            b.Box(new Vector3(0f, underside - 0.09f, 1.2f), new Vector3(0.16f, 0.16f, 2.3f), stone ? SanctuaryFlags[3] : Planks[1], 0.02f);
            b.AtOrigin();
        }
    }

    private void BuildForest()
    {
        Mesh[] trees = [.. Build(5, i => SceneryMeshes.BuildTree(100 + i)), .. Build(3, i => SceneryMeshes.BuildConifer(120 + i))];
        for (var s = -14f; s < _stage.Length + 24f; s += 0.85f)
        {
            // 奥ほど大きく密に植え、祭壇の周りは空けて広場にする。
            var lateral = -Range(4.2f, 13f);
            if (s > SanctuaryS && s < _stage.Length + 1f && lateral > -10f)
            {
                lateral = -Range(10f, 13f);
            }

            var scale = Range(1.0f, 1.5f) * Mathf.Lerp(1.05f, 1.7f, Mathf.InverseLerp(-4f, -13f, lateral));
            Place("Tree", trees[_random.Next(trees.Length)], s + Scatter(0.6f), lateral, Range(0f, 360f), new Vector3(scale, scale * Range(0.9f, 1.2f), scale), _backgroundPaint);
        }

        Mesh[] bushes = [.. Build(4, i => SceneryMeshes.BuildBush(140 + i))];
        for (var s = -12f; s < _stage.Length + 24f; s += 1.3f)
        {
            Place("Bush", bushes[_random.Next(bushes.Length)], s + Scatter(0.8f), -Range(3.6f, 7f), Range(0f, 360f), Vector3.One * Range(0.9f, 1.7f), _paint);
        }
    }

    /// <summary>森の通路の奥に点々と残る遺跡。</summary>
    private void BuildRuins()
    {
        if (_seed == DefaultSeed)
        {
            ReadOnlySpan<(float S, float Lateral, float Height, bool Broken)> pillars =
            [
                (2.5f, -4.6f, 2.6f, true), (6.2f, -4.3f, 3.6f, false), (15.5f, -4.8f, 1.7f, true), (19.4f, -4.3f, 3.4f, false),
                (22.6f, -4.1f, 3.4f, false), (28.2f, -4.7f, 2.2f, true), (33.6f, -4.5f, 3.2f, true), (38.4f, -4.3f, 3.6f, false), (41.4f, -4.1f, 3.6f, false),
            ];
            for (var i = 0; i < pillars.Length; i++)
            {
                var (s, lateral, height, broken) = pillars[i];
                Place("Pillar", SceneryMeshes.BuildPillar(200 + i, height, broken), s, lateral, Range(-12f, 12f), Vector3.One, _paint);
            }

            Place("Arch", SceneryMeshes.BuildArch(220, 2.6f), 11f, -5.6f, 6f, Vector3.One, _paint);
            Place("Arch", SceneryMeshes.BuildArch(221, 2.2f), 31f, -6.2f, -14f, Vector3.One * 1.1f, _paint);

            Mesh[] rubble = [.. Build(3, i => SceneryMeshes.BuildRubble(230 + i))];
            foreach (var s in (ReadOnlySpan<float>)[4.2f, 9f, 17f, 25f, 29.6f, 36.5f, 44f, 57f])
            {
                Place("Rubble", rubble[_random.Next(rubble.Length)], s, -Range(3.7f, 4.6f), Range(0f, 360f), Vector3.One * Range(0.7f, 1.1f), _paint);
            }

            Mesh[] crystals = [.. Build(3, i => SceneryMeshes.BuildCrystals(240 + i, Crystal))];
            foreach (var s in (ReadOnlySpan<float>)[3.6f, 8f, 14f, 20.6f, 26.5f, 34.6f, 39.6f, 45f, 47.6f, 54.6f, 57.8f])
            {
                Place("Crystal", crystals[_random.Next(crystals.Length)], s, -Range(3.6f, 5.2f), Range(0f, 360f), Vector3.One * Range(0.6f, 1.2f), _glow);
            }

            return;
        }

        // プロシージャルシード時は、森の通路区間(2〜41m)の石柱・アーチ・瓦礫・結晶をシード配置する。
        var pillarCount = _random.Next(8, 12);
        for (var i = 0; i < pillarCount; i++)
        {
            var baseS = Mathf.Lerp(2.2f, 41.2f, (i + 0.5f) / pillarCount);
            var s = Mathf.Clamp(baseS + Scatter(1.1f), 1.8f, 41.5f);
            var lateral = -Range(4.0f, 5.2f);
            var height = Range(1.7f, 3.8f);
            var broken = _random.NextSingle() < 0.45f;
            Place("Pillar", SceneryMeshes.BuildPillar(200 + i + (_seed & 0xFF), height, broken), s, lateral, Range(-16f, 16f), Vector3.One, _paint);
        }

        for (var i = 0; i < 2; i++)
        {
            var archS = i == 0 ? Range(8f, 18f) : Range(24f, 36f);
            var archScale = Range(0.95f, 1.15f);
            Place("Arch", SceneryMeshes.BuildArch(220 + i + (_seed & 0xFF), Range(2.1f, 2.8f)), archS, -Range(5.3f, 6.5f), Range(-16f, 16f), Vector3.One * archScale, _paint);
        }

        Mesh[] procRubble = [.. Build(3, i => SceneryMeshes.BuildRubble(230 + i))];
        for (var s = Range(3f, 5.5f); s < _stage.Length - 2f; s += Range(4.8f, 7.2f))
        {
            if (s > SanctuaryS + 2f && s < _stage.Length - 4f)
            {
                continue;
            }

            Place("Rubble", procRubble[_random.Next(procRubble.Length)], s, -Range(3.7f, 4.7f), Range(0f, 360f), Vector3.One * Range(0.7f, 1.15f), _paint);
        }

        Mesh[] procCrystals = [.. Build(3, i => SceneryMeshes.BuildCrystals(240 + i, Crystal))];
        for (var s = Range(2.5f, 4.8f); s < _stage.Length - 1.5f; s += Range(4.2f, 6.4f))
        {
            Place("Crystal", procCrystals[_random.Next(procCrystals.Length)], s, -Range(3.6f, 5.3f), Range(0f, 360f), Vector3.One * Range(0.6f, 1.25f), _glow);
        }
    }

    /// <summary>ボスエリア。巨大な結晶を祀る祭壇を、石柱とアーチが囲む。</summary>
    private void BuildSanctuary()
    {
        var ground = GetBackHeight(AltarS, AltarLateral);
        Place("Altar", SceneryMeshes.BuildAltar(), AltarS, AltarLateral, 0f, Vector3.One, _paint);
        var crystal = Place("GreatCrystal", SceneryMeshes.BuildCrystals(300, Crystal), AltarS, AltarLateral, 20f, Vector3.One * 3.1f, _glow);
        crystal.Position += Vector3.Up * 0.95f;
        AddLight(AltarS, AltarLateral + 1.6f, ground + 2.6f, 7f, 2.2f);
        AddLight(45f, -4f, 1.2f, 4f, 1f);
        AddLight(57f, -4f, 1.2f, 4f, 1f);

        ReadOnlySpan<(float S, float Lateral, float Height, bool Broken)> pillars =
        [
            (43.4f, -4.5f, 4.2f, false), (46.2f, -5.4f, 4.4f, false), (47.6f, -8.6f, 4.8f, false), (54.4f, -8.6f, 4.8f, false),
            (55.8f, -5.4f, 3f, true), (58.6f, -4.5f, 4.2f, false), (50f, -11.2f, 5f, false), (52f, -11.2f, 3.6f, true),
        ];
        for (var i = 0; i < pillars.Length; i++)
        {
            var (s, lateral, height, broken) = pillars[i];
            Place("SanctuaryPillar", SceneryMeshes.BuildPillar(310 + i, height, broken), s, lateral, Range(-12f, 12f), Vector3.One * 1.12f, _paint);
        }

        Place("SanctuaryArch", SceneryMeshes.BuildArch(330, 3.2f), AltarS, -10.4f, 0f, Vector3.One * 1.35f, _paint);

        // 床に刻まれた、淡く光る魔法陣。
        var runes = ViewParts.CreateGlowMaterial();
        runes.AlbedoColor = Crystal with { A = 0.22f };
        foreach (var radius in (ReadOnlySpan<float>)[1.35f, 2.1f])
        {
            var ring = Add("Rune", CreateRuneRing(radius), runes, castsShadow: false);
            ring.Position = At(AltarS, -0.8f, 0.012f);
        }
    }

    private void BuildUndergrowth()
    {
        Mesh[] grass = [.. Build(4, i => SceneryMeshes.BuildGrass(400 + i))];
        for (var s = -10f; s < _stage.Length + 22f; s += 0.4f)
        {
            Place("Grass", grass[_random.Next(grass.Length)], s + Scatter(0.25f), -Range(3.35f, 6.5f), Range(0f, 360f), Vector3.One * Range(0.8f, 1.5f), _paint);

            // 手前の縁は、足元を隠さない低い草だけにする。
            if (_random.NextSingle() < 0.55f)
            {
                PlaceOnGround("EdgeGrass", grass[_random.Next(grass.Length)], s + Scatter(0.25f), _near - 0.03f, Range(-20f, 20f), Vector3.One * Range(0.4f, 0.62f), _paint);
            }
        }

        Mesh[] mushrooms =
        [
            SceneryMeshes.BuildMushrooms(420, new Color("e8574a")), SceneryMeshes.BuildMushrooms(421, new Color("f09a4c")), SceneryMeshes.BuildMushrooms(422, new Color("b58be0")),
        ];
        for (var s = 1.5f; s < _stage.Length; s += 2.7f)
        {
            Place("Mushroom", mushrooms[_random.Next(mushrooms.Length)], s + Scatter(0.9f), -Range(3.5f, 5f), Range(-40f, 40f), Vector3.One * Range(0.8f, 1.7f), _paint);
        }
    }

    /// <summary>ラインの両端を塞ぐ岩。移動範囲の端より外側に置く。</summary>
    private void BuildEnds()
    {
        Mesh[] boulders = [.. Build(3, i => SceneryMeshes.BuildBoulder(500 + i))];
        foreach (var (end, outward) in (ReadOnlySpan<(float, int)>)[(0f, -1), (_stage.Length, 1)])
        {
            for (var i = 0; i < 7; i++)
            {
                var scale = 1.05f + (i % 3 * 0.35f);
                Place("Boulder", boulders[i % 3], end + (outward * (1.15f + (i * 0.95f))), 0.55f - (i * 1.7f % 3.8f), i * 77f, Vector3.One * scale, _paint);
            }
        }
    }

    private static Mesh CreateRuneRing(float radius)
    {
        const int segments = 48;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.TriangleStrip);
        tool.SetColor(Colors.White);
        for (var i = 0; i <= segments; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / segments);
            tool.AddVertex(new Vector3(cos, 0f, sin) * radius);
            tool.AddVertex(new Vector3(cos, 0f, sin) * (radius - (i % 6 < 3 ? 0.16f : 0.07f)));
        }

        return tool.Commit();
    }

    private void AddLight(float s, float lateral, float y, float range, float energy)
    {
        var frame = _stage.SampleSceneryPropFrame(s);
        var shift = lateral < 0f ? _stage.ScenerySplitOffset(s) : 0f;
        _root.AddChild(new OmniLight3D
        {
            Name = "CrystalLight",
            Position = frame.Position + (frame.Lateral * (lateral + shift)) + (Vector3.Up * y),
            LightColor = Crystal,
            LightEnergy = energy,
            OmniRange = range,
        });
    }

    private static Mesh[] Build(int count, Func<int, Mesh> create)
    {
        var meshes = new Mesh[count];
        for (var i = 0; i < count; i++)
        {
            meshes[i] = create(i);
        }

        return meshes;
    }

    /// <summary>
    /// ラインに沿った向きを基準に、地面の高さへ合わせて置く。奥側の飾りは道中分岐の上ルートや
    /// 分岐ルートを避けるため、奥へずらした基準に沿って置く。
    /// </summary>
    private MeshInstance3D Place(string name, Mesh mesh, float s, float lateral, float yawDegrees, Vector3 scale, Material material)
    {
        var frame = _stage.SampleSceneryPropFrame(s);
        if (lateral < 0f)
        {
            lateral += _stage.ScenerySplitOffset(s);
        }

        return PlaceOnFrame(name, mesh, frame, s, lateral, yawDegrees, scale, material);
    }

    /// <summary>足元の縁など、飾りずらしをしない地面基準で置く。</summary>
    private MeshInstance3D PlaceOnGround(string name, Mesh mesh, float s, float lateral, float yawDegrees, Vector3 scale, Material material) =>
        PlaceOnFrame(name, mesh, _stage.SampleSceneryGroundFrame(s), s, lateral, yawDegrees, scale, material);

    private MeshInstance3D PlaceOnFrame(string name, Mesh mesh, LineFrame frame, float s, float lateral, float yawDegrees, Vector3 scale, Material material)
    {
        var basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral) * new Basis(Vector3.Up, Mathf.DegToRad(yawDegrees));
        var instance = Add(name, mesh, material);
        instance.Transform = new Transform3D(basis.ScaledLocal(scale), frame.Position + (frame.Lateral * lateral) + (Vector3.Up * GetBackHeight(s, lateral)));
        return instance;
    }

    private MeshInstance3D Add(string name, Mesh mesh, Material material, bool castsShadow = true)
    {
        var instance = ViewParts.AddMesh(_root, name, mesh, material, Vector3.Zero);
        instance.CastShadow = castsShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        return instance;
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());

    private float Scatter(float amount) => Range(-amount, amount);
}
