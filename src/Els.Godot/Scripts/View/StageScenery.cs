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

    /// <summary>地面の断面のうち、キャラクターの通る帯の番号。</summary>
    private const int PathBand = 5;

    /// <summary>石畳の目地の深さ。</summary>
    private const float GroutDepth = 0.05f;

    /// <summary>すり抜け足場の、ラインから手前・奥への幅と厚み。</summary>
    private const float PlatformHalfWidth = 1.12f;
    private const float PlatformThickness = 0.16f;

    /// <summary>ここから先が、石柱と結晶に囲まれたボスの祭壇広場。</summary>
    private const float SanctuaryS = 42f;
    private const float AltarS = 51f;
    private const float AltarLateral = -7f;

    private static readonly Color Soil = new("94745a");
    private static readonly Color CampSoil = new("a58a68");
    private static readonly Color Rock = new("a4917a");
    private static readonly Color[] Flags = [new("b7a286"), new("a8967b"), new("c0ab8b"), new("a1957d")];
    private static readonly Color[] SanctuaryFlags = [new("bfb5a0"), new("b0a895"), new("c9bea6"), new("a7a292")];
    private static readonly Color[] Planks = [new("cf9458"), new("c2854c"), new("dba567"), new("b97b47")];
    private static readonly Color Timber = new("b47a4a");

    public const int DefaultSeed = 20261230;

    private readonly Stage3D _stage;
    private readonly Node3D _root;
    private readonly float _near;
    private readonly int _seed;
    private readonly Random _random;
    private readonly StageTheme _theme;
    private readonly SceneryDensity _density;
    private readonly SceneryArchetype? _archetype;

    /// <summary>小さな飾り用の乱数。足しても、木や遺跡の配置が変わらないように分ける。</summary>
    private readonly Random _detail;
    private bool _buildingPlatform;

    /// <summary>通路・足場・遺跡用の塗りと、少し濃い発色にする木々・地面用の塗り。質感は、面ごとの <see cref="SurfaceKind"/> で変わる。</summary>
    private readonly ShaderMaterial _paint;
    private readonly ShaderMaterial _backgroundPaint;
    private readonly ShaderMaterial _glow;

    /// <param name="archetype">風景の型。省略すると練習場・オンラインの配置。</param>
    public StageScenery(Stage3D stage, Node3D root, int seed = DefaultSeed, SceneryArchetype? archetype = null)
    {
        _stage = stage;
        _root = root;
        _near = stage.LaneHalfWidth;
        _seed = seed;
        _random = new Random(seed);
        _detail = new Random(seed ^ 0x3C6E);
        _theme = stage.Theme;
        _archetype = archetype;
        _density = stage.IsRestCamp ? SceneryDensity.RestCamp : archetype is { } kind ? SceneryDensity.Get(kind) : SceneryDensity.Default;
        _glow = CrystalShader.CreateMaterial(_theme);
        _paint = SceneryShader.CreateMaterial(_theme, colorDepth: 1.22f, moss: 1f);
        _backgroundPaint = SceneryShader.CreateMaterial(_theme, colorDepth: 1.31f);
    }

    public void Build()
    {
        BuildTerrain();
        BuildCliffDetails();
        BuildForest();
        if (!_stage.IsRestCamp)
        {
            // 休憩マップとショップには石畳も遺跡も置かず、土と草の広場にする。
            BuildFlagstones();
            BuildRuins();
            BuildSanctuary();
        }

        BuildUndergrowth();
        BuildEnds();
        new StageAtmosphere(_stage, _root, _seed).Build();
    }

    /// <summary>すり抜け足場だけを構築する。フロア切り替え時に背景を作り直さず地形だけ差し替えるために使う。</summary>
    public void BuildPlatforms(IReadOnlyList<PlatformDef>? platforms = null)
    {
        _buildingPlatform = true;
        foreach (var platform in platforms ?? _stage.Map.Platforms)
        {
            BuildPlatform(platform);
        }

        _buildingPlatform = false;
    }

    private Vector3 At(float s, float lateral, float y)
    {
        var frame = _buildingPlatform
            ? _stage.SamplePlatformFrame(s)
            : _stage.SampleMainExtendedFrame(s);
        return frame.Position + (frame.Lateral * lateral) + (Vector3.Up * y);
    }

    /// <summary>地面から <paramref name="height"/> の高さの位置。</summary>
    private Vector3 AtGround(float s, float lateral, float height) => At(s, lateral, _stage.Map.GetGroundY(s) + height);

    /// <summary>ラインと地面の勾配に沿った向き。上向きは垂直のまま、横への広がりだけを坂に合わせる。</summary>
    private Basis GetGroundBasis(LineFrame frame, float s) => new(frame.Tangent + (Vector3.Up * _stage.GetGroundSlope(s)), Vector3.Up, frame.Lateral);

    /// <summary>足場の上面から真下へ <paramref name="drop"/> だけ下がった位置。上ルートの横ずれは上面の高さのまま保つ。</summary>
    private Vector3 Under(PlatformDef platform, float s, float lateral, float drop) => At(s, lateral, platform.GetYAt(s)) + (Vector3.Down * drop);

    /// <summary>通路の奥から先の、森へ向かってなだらかに傾く草地の、本床からの高さ。</summary>
    private float GetBackHeight(float s, float lateral)
    {
        var distance = Mathf.Max(PathFar - lateral, 0f);
        var rolling = (Mathf.Sin((s * 0.47f) + (lateral * 0.6f)) + Mathf.Sin((s * 0.19f) - (lateral * 0.35f))) * 0.16f;
        return (distance * _density.BackSlope) + (rolling * Mathf.Min(distance * 0.35f, 1f));
    }

    /// <summary>通路の目地・手前の崖・奥の草地を、1続きの断面をラインに沿って並べて作る。</summary>
    private void BuildTerrain()
    {
        var b = new LowPolyMeshBuilder(11 ^ _seed) { ValueJitter = 0.075f, HueJitter = 0.015f };
        ReadOnlySpan<float> backs = [-4.4f, -6f, -8f, -10.5f, -13.5f, -17f];

        // 石畳のない休憩マップとショップでは、土の面そのものを本床の高さに揃える。
        var camp = _stage.IsRestCamp;
        var bedDepth = camp ? 0f : GroutDepth;
        var sections = new List<Vector3[]>();
        foreach (var s in GetTerrainStations())
        {
            var section = new List<Vector3>
            {
                // 手前の崖は、下へ行くほど奥まった岩肌にする。
                AtGround(s, _near - 0.7f + Scatter(0.25f), -6f),
                AtGround(s, _near - 0.2f + Scatter(0.2f), -3f + Scatter(0.25f)),
                AtGround(s, _near + 0.12f + Scatter(0.12f), -1.35f + Scatter(0.2f)),
                AtGround(s, _near + 0.06f + Scatter(0.06f), -0.34f + Scatter(0.1f)),
                AtGround(s, _near + 0.05f, -0.03f - bedDepth),
                AtGround(s, _near - 0.03f, -bedDepth),
                AtGround(s, PathFar, -bedDepth),
                AtGround(s, PathFar - 0.25f, 0.05f + Scatter(0.03f)),
            };
            foreach (var lateral in backs)
            {
                section.Add(AtGround(s + Scatter(0.2f), lateral, GetBackHeight(s, lateral) + Scatter(0.05f)));
            }

            sections.Add([.. section]);
        }

        for (var i = 0; i + 1 < sections.Count; i++)
        {
            for (var j = 0; j + 1 < sections[i].Length; j++)
            {
                var trodden = camp && j == PathBand;
                b.Surface = trodden ? SurfaceKind.Soil : GetTerrainSurface(j);
                b.Quad(
                    sections[i][j], sections[i + 1][j], sections[i + 1][j + 1], sections[i][j + 1], trodden ? CampSoil : GetTerrainColor(j), ((i + j) & 1) == 0);
            }
        }

        Add("Terrain", b.Build(), _backgroundPaint);

        // 森の奥の丘。霞ませて、空との境目を埋める。
        var hills = new LowPolyMeshBuilder(12 ^ _seed) { ValueJitter = 0.06f, Wobble = 0.5f, Surface = SurfaceKind.Leaf };
        for (var s = -26f; s < _stage.Length + 26f; s += 6.5f)
        {
            hills.Icosphere(
                AtGround(s + Scatter(1.5f), -27f + Scatter(3f), -0.5f), new Vector3(7.5f, (4.6f + Scatter(1.6f)) * _density.HillScale, 6f), new Color("8fb277").Lerp(new Color("b0c47c"), _random.NextSingle()), 2);
        }

        Add("Hills", hills.Build(), _backgroundPaint, castsShadow: false);
    }

    /// <summary>地面の断面を置く位置。起伏の折れ目には必ず断面を置き、見た目の地面を当たりの地面に揃える。</summary>
    private List<float> GetTerrainStations()
    {
        var stations = new List<float>();
        for (var s = -Overhang; s <= _stage.Length + Overhang; s += 0.9f)
        {
            stations.Add(s);
        }

        foreach (var point in _stage.Map.GroundProfile)
        {
            stations.RemoveAll(s => Mathf.Abs(s - point.S) < 0.25f);
            stations.Add(point.S);
        }

        stations.Sort();
        return stations;
    }

    private static SurfaceKind GetTerrainSurface(int band) => band switch
    {
        0 or 1 => SurfaceKind.Rock,
        2 => SurfaceKind.Soil,
        _ => SurfaceKind.Moss,
    };

    private static Color GetTerrainColor(int band) => band switch
    {
        0 => Rock.Lerp(new Color("93806a"), 0.5f),
        1 => Rock,
        2 => Soil,
        3 or 4 => SceneryMeshes.Moss,
        5 => SceneryMeshes.DarkMoss,
        _ => new Color("98a64e").Lerp(new Color("7f9c56"), Mathf.Clamp((band - 6) / 6f, 0f, 1f)),
    };

    /// <summary>手前の断面に、縁から垂れる芝と、土や岩肌に埋まった石を足す。</summary>
    private void BuildCliffDetails()
    {
        var b = new LowPolyMeshBuilder(13 ^ _seed) { ValueJitter = 0.08f, HueJitter = 0.014f, Surface = SurfaceKind.Moss };
        for (var s = -Overhang; s < _stage.Length + Overhang; s += DetailRange(0.16f, 0.62f))
        {
            // 芝の帯の下端に沿って、土へ垂れるこぶ。上端は縁の高さより必ず下げ、通路には被せない。
            var height = Mathf.Lerp(0.07f, 0.2f, Mathf.Pow(_detail.NextSingle(), 1.8f));
            b.Transform = GetDetailFrame(s, _near + 0.055f, -0.27f - (height * 0.75f));
            b.Wobble = 0.018f;
            b.Icosphere(
                Vector3.Zero, new Vector3(DetailRange(0.16f, 0.42f), height, DetailRange(0.05f, 0.09f)), SceneryMeshes.Moss.Lerp(SceneryMeshes.DarkMoss, _detail.NextSingle() * 0.4f), 1);
        }

        b.Surface = SurfaceKind.Rock;
        for (var s = -Overhang; s < _stage.Length + Overhang; s += DetailRange(0.5f, 1.5f))
        {
            var inSoil = _detail.NextSingle() < 0.7f;
            var size = inSoil ? DetailRange(0.06f, 0.17f) : DetailRange(0.16f, 0.34f);
            b.Transform = GetDetailFrame(s, _near + (inSoil ? 0.06f : -0.02f), inSoil ? -DetailRange(0.62f, 1.25f) : -DetailRange(1.7f, 2.7f));
            b.Wobble = size * 0.16f;
            b.Icosphere(Vector3.Zero, new Vector3(size * DetailRange(1f, 1.5f), size * 0.78f, size * 0.7f), Rock.Lerp(new Color("d2c3a2"), _detail.NextSingle() * 0.6f), 1);
        }

        b.AtOrigin();

        // 断面に貼り付く小物なので、影はSSAOの接地影だけで足りる。
        Add("CliffDetails", b.Build(), _backgroundPaint, castsShadow: false);
    }

    private Transform3D GetDetailFrame(float s, float lateral, float height) =>
        new(GetGroundBasis(_stage.SampleMainExtendedFrame(s), s), AtGround(s, lateral, height));

    /// <summary>列ごとに目地をずらして石を敷く。石の上面は、必ず本床の高さと傾きに揃える。</summary>
    private void BuildFlagstones()
    {
        const int rows = 4;
        var b = new LowPolyMeshBuilder(21 ^ _seed) { ValueJitter = 0.075f, HueJitter = 0.012f };
        var joints = new LowPolyMeshBuilder(22 ^ _seed) { ValueJitter = 0.12f, HueJitter = 0.02f, Surface = SurfaceKind.Leaf };
        var depth = (_near - PathFar) / rows;
        for (var row = 0; row < rows; row++)
        {
            var near = _near - (row * depth);
            for (var s = -Overhang + (row * 0.43f); s < _stage.Length + Overhang;)
            {
                var length = FitToGroundBreak(s, Range(0.95f, 1.6f));
                var palette = s >= SanctuaryS - 1f ? SanctuaryFlags : Flags;
                var color = palette[_random.Next(palette.Length)];
                if (_random.NextSingle() < 0.24f)
                {
                    color = color.Lerp(SceneryMeshes.Moss, 0.55f);
                }

                // キャラクターの通る手前2列の上面は平らに保ち、奥の列だけ、ふちをわずかに沈ませて手で敷いたように見せる。
                AddFlagstone(b, s, s + length, near, near - depth, color, sag: row >= 2 ? 0.014f : 0f);
                AddJointGrass(joints, s, near, near - depth, row);
                s += length;
            }
        }

        Add("Flagstones", b.Build(), _paint);
        Add("JointGrass", joints.Build(), _paint, castsShadow: false);
    }

    /// <summary>敷石が起伏の折れ目をまたがないよう、折れ目の手前の石の長さを、継ぎ目がちょうど折れ目に来るように整える。</summary>
    private float FitToGroundBreak(float s, float length)
    {
        const float shortest = 0.4f;
        foreach (var point in _stage.Map.GroundProfile)
        {
            var left = point.S - s;
            if (left > 0.01f && left < length + shortest)
            {
                // 長すぎる残りは、2枚に分ける。
                return left > 1.8f ? left * 0.5f : left;
            }
        }

        return length;
    }

    /// <summary>角を落とした敷石1枚。四隅を地面の高さに合わせるので、坂では石ごと傾く。上面の中央と、<paramref name="sag"/> が 0 の石の上面全体は、本床の高さに厳密に揃える。</summary>
    /// <param name="sag">上面のふちを沈ませる最大の深さ(m)。</param>
    private void AddFlagstone(LowPolyMeshBuilder b, float from, float to, float near, float far, Color color, float sag)
    {
        var gap = DetailRange(0.022f, 0.042f);
        var bevel = DetailRange(0.028f, 0.05f);
        Span<float> cuts = stackalloc float[4];
        Span<float> sags = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            cuts[i] = _detail.NextSingle() < 0.16f ? DetailRange(0.12f, 0.2f) : DetailRange(0.03f, 0.075f);
            sags[i] = sag * _detail.NextSingle();
        }

        b.Loft(
            [
                CreateSlab(from + gap, to - gap, near - gap, far + gap, cuts, sags, -GroutDepth),
                CreateSlab(from + gap, to - gap, near - gap, far + gap, cuts, sags, -bevel * 0.62f),
                CreateSlab(from + gap + bevel, to - gap - bevel, near - gap - bevel, far + gap + bevel, cuts, sags, 0f),
            ],
            band => band == 0 ? color.Lerp(SceneryMeshes.DarkMoss, 0.35f) : color, capEnd: true);
    }

    /// <summary>四隅を切った板の輪郭。<paramref name="y"/> は地面からの高さ。</summary>
    private Vector3[] CreateSlab(float from, float to, float near, float far, ReadOnlySpan<float> cuts, ReadOnlySpan<float> sags, float y) =>
    [
        AtGround(from + cuts[0], near, y - sags[0]), AtGround(to - cuts[1], near, y - sags[1]), AtGround(to, near - cuts[1], y - sags[1]), AtGround(to, far + cuts[2], y - sags[2]),
        AtGround(to - cuts[2], far, y - sags[2]), AtGround(from + cuts[3], far, y - sags[3]), AtGround(from, far + cuts[3], y - sags[3]), AtGround(from, near - cuts[0], y - sags[0]),
    ];

    /// <summary>目地から顔を出す小さな草。足元を隠さないよう、キャラクターの通る列ほど低くする。</summary>
    private void AddJointGrass(LowPolyMeshBuilder b, float s, float near, float far, int row)
    {
        var count = _detail.NextSingle() < 0.62f ? _detail.Next(1, 4) : 0;
        for (var i = 0; i < count; i++)
        {
            // 石の左の目地か、手前の目地に沿って生やす。
            var side = _detail.NextSingle() < 0.6f;
            var (rootS, lateral) = side ? (s, Mathf.Lerp(near, far, _detail.NextSingle())) : (s + DetailRange(0f, 0.9f), near);
            if (!side && row == 0)
            {
                continue;
            }

            var height = row <= 1 ? DetailRange(0.05f, 0.09f) : DetailRange(0.08f, 0.17f);
            b.Transform = GetDetailFrame(rootS, lateral, -GroutDepth);
            for (var blade = _detail.Next(5, 9); blade > 0; blade--)
            {
                var along = DetailRange(-0.1f, 0.1f);
                var root = side ? new Vector3(along * 0.2f, 0f, along) : new Vector3(along, 0f, along * 0.2f);
                var tip = root + new Vector3(DetailRange(-0.05f, 0.05f), GroutDepth + (height * DetailRange(0.55f, 1f)), DetailRange(-0.03f, 0.03f));
                var width = new Vector3(DetailRange(0.009f, 0.015f), 0f, DetailRange(-0.01f, 0.01f));
                b.Triangle(root - width, root + width, tip, blade % 3 == 0 ? new Color("c3cc62") : new Color("93ab4c"));
            }
        }

        b.AtOrigin();
    }

    /// <summary>すり抜け足場・坂道。森では木の板、祭壇広場では浮き石にする。上面と両端は論理の足場と厳密に一致する。</summary>
    private void BuildPlatform(PlatformDef platform)
    {
        var stone = platform.SStart >= SanctuaryS;
        var b = new LowPolyMeshBuilder(((int)((platform.SStart * 100f) + platform.Y)) ^ _seed) { ValueJitter = 0.06f };
        b.Surface = stone ? SurfaceKind.Stone : SurfaceKind.Wood;
        var count = Mathf.Max(1, Mathf.RoundToInt((platform.SEnd - platform.SStart) / (stone ? 1f : 0.5f)));
        for (var i = 0; i < count; i++)
        {
            // 板の間には、向こうの光がわずかに覗く隙間を空ける。足場の両端だけは論理の端に合わせる。
            var from = Mathf.Lerp(platform.SStart, platform.SEnd, (float)i / count) + (i > 0 ? Range(0.011f, 0.02f) : 0f);
            var to = Mathf.Lerp(platform.SStart, platform.SEnd, (i + 1f) / count) - (i + 1 < count ? Range(0.011f, 0.02f) : 0f);
            AddPlank(b, platform, from, to, stone);
            if ((stone ? i % 2 == 0 : i % 4 == 1) && GetClearance(platform, (from + to) * 0.5f) > 0.4f)
            {
                // 縁から垂れる苔。上面には出さない。
                AddHangingMoss(b, platform, Mathf.Lerp(from, to, Range(0.2f, 0.8f)), PlatformHalfWidth);
            }
        }

        AddSupports(b, platform, stone);
        Add("Platform", b.Build(), _paint);
    }

    /// <summary>位置 <paramref name="s"/> での、地面から足場の上面までの高さ。</summary>
    private float GetClearance(PlatformDef platform, float s) => platform.GetYAt(s) - _stage.Map.GetGroundY(s);

    /// <summary>厚みと長さが1枚ずつ違い、全周を面取りした踏み板。上面の高さは論理の足場と厳密に一致する。</summary>
    private void AddPlank(LowPolyMeshBuilder b, PlatformDef platform, float from, float to, bool stone)
    {
        var scatter = stone ? 0.03f : 0.06f;
        var near = PlatformHalfWidth + Scatter(scatter);
        var far = -PlatformHalfWidth + Scatter(scatter);
        var thickness = PlatformThickness + (stone ? Range(0.04f, 0.12f) : Range(-0.035f, 0.02f));
        var color = stone ? SanctuaryFlags[_random.Next(SanctuaryFlags.Length)] : Planks[_random.Next(Planks.Length)];
        var bevel = stone ? 0.035f : 0.02f;
        var taper = stone ? 0.09f : 0.018f;
        Span<float> cuts = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            cuts[i] = Range(0.018f, stone ? 0.08f : 0.04f);
        }

        Vector3[] Section(float inset, float drop, ReadOnlySpan<float> corner)
        {
            var points = new Vector3[8];
            ReadOnlySpan<float> at =
                [from + inset + corner[0], to - inset - corner[1], to - inset, to - inset, to - inset - corner[2], from + inset + corner[3], from + inset, from + inset];
            ReadOnlySpan<float> lateral =
                [near - inset, near - inset, near - inset - corner[1], far + inset + corner[2], far + inset, far + inset, far + inset + corner[3], near - inset - corner[0]];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = Under(platform, at[i], lateral[i], drop);
            }

            return points;
        }

        b.GrainAxis = _stage.SamplePlatformFrame((from + to) * 0.5f).Lateral;
        NextPiece(b);
        b.Loft(
            [Section(taper, thickness, cuts), Section(0f, thickness - bevel, cuts), Section(0f, bevel, cuts), Section(bevel, 0f, cuts)],
            band => band == 2 ? color.Lightened(0.08f) : color, capStart: true, capEnd: true);
        b.GrainAxis = Vector3.Zero;
    }

    /// <summary>足場の縁に付いて垂れる、丸い苔のかたまり。</summary>
    private void AddHangingMoss(LowPolyMeshBuilder b, PlatformDef platform, float s, float near)
    {
        var surface = b.Surface;
        b.Surface = SurfaceKind.Moss;
        b.Wobble = 0.012f;
        for (var i = _random.Next(3, 6); i > 0; i--)
        {
            var at = Mathf.Clamp(s + Scatter(0.24f), platform.SStart + 0.08f, platform.SEnd - 0.08f);
            var height = Range(0.045f, 0.125f);
            var y = platform.GetYAt(at);
            var frame = _stage.SamplePlatformFrame(at);
            b.Transform = new Transform3D(new Basis(frame.Tangent, Vector3.Up, frame.Lateral), Under(platform, at, near + 0.01f, height + 0.03f));
            b.Icosphere(Vector3.Zero, new Vector3(Range(0.06f, 0.12f), height, Range(0.045f, 0.07f)), SceneryMeshes.Moss.Lerp(SceneryMeshes.DarkMoss, _random.NextSingle()), 1);
        }

        b.Surface = surface;
        b.Wobble = 0f;
        b.AtOrigin();
    }

    /// <summary>次の1本の木目を、直前の材とつながらないようにずらす。</summary>
    private static void NextPiece(LowPolyMeshBuilder b) => b.GrainPiece = (b.GrainPiece + 1) % 100;

    /// <summary>2点の間に渡す、面取りした角材。木目は長手に流す。</summary>
    private static void AddBeam(LowPolyMeshBuilder b, Vector3 from, Vector3 to, Vector3 side, float width, float height, Color color)
    {
        var axis = (to - from).Normalized();
        var up = side.Cross(axis).Normalized();
        b.Transform = new Transform3D(new Basis(up.Cross(axis).Normalized(), axis, up), (from + to) * 0.5f);
        b.GrainAxis = axis;
        NextPiece(b);
        SceneryMeshes.AddBlock(b, Vector3.Zero, new Vector3(width, from.DistanceTo(to), height), color, 0.02f);
        b.GrainAxis = Vector3.Zero;
        b.AtOrigin();
    }

    /// <summary>足場・坂道を支える桁・梁・柱・方杖。柱は、キャラクターの通る面より奥に立てる。</summary>
    private void AddSupports(LowPolyMeshBuilder b, PlatformDef platform, bool stone)
    {
        const float lateral = -PlatformHalfWidth - 0.16f;
        var wood = stone ? SanctuaryFlags[1] : Timber;
        var light = stone ? SanctuaryFlags[3] : Planks[1];

        // 踏み板を下から受ける、ラインに沿った2本の桁。カーブに沿うよう短く継ぐ。
        var spans = Mathf.Max(1, Mathf.CeilToInt((platform.SEnd - platform.SStart) / 1.5f));
        foreach (var side in (ReadOnlySpan<float>)[0.78f, -0.78f])
        {
            for (var i = 0; i < spans; i++)
            {
                var from = Mathf.Lerp(platform.SStart + 0.12f, platform.SEnd - 0.12f, (float)i / spans);
                var to = Mathf.Lerp(platform.SStart + 0.12f, platform.SEnd - 0.12f, (i + 1f) / spans);
                if (Mathf.Min(GetClearance(platform, from), GetClearance(platform, to)) < 0.35f)
                {
                    continue;
                }

                AddBeam(
                    b, Under(platform, from, side, PlatformThickness + 0.05f), Under(platform, to, side, PlatformThickness + 0.05f),
                    _stage.SampleMainExtendedFrame(from).Lateral, 0.11f, 0.13f, light);
            }
        }

        var posts = Mathf.Max(2, Mathf.CeilToInt((platform.SEnd - platform.SStart) / 4f) + 1);
        for (var i = 0; i < posts; i++)
        {
            var s = Mathf.Lerp(platform.SStart + 0.35f, platform.SEnd - 0.35f, i / (posts - 1f));
            var clearance = GetClearance(platform, s);
            if (clearance < 0.45f)
            {
                continue;
            }

            const float joint = PlatformThickness + 0.19f;
            var frame = _stage.SamplePlatformFrame(s);
            var thick = stone ? 0.4f : 0.19f;

            // 石の沓石に載る角柱。奥へずれた上ルートでも傾かないよう、踏み板の真下の地面から立てる。上端は踏み板の高さをわずかに下回る。
            var head = Under(platform, s, lateral, 0.03f);
            var main = _stage.SampleMainExtendedFrame(s);
            var floor = GetBackHeight(s, (head - main.Position).Dot(main.Lateral));
            var foot = head with { Y = main.Position.Y + _stage.Map.GetGroundY(s) + floor };
            AddBeam(b, foot + (Vector3.Down * 0.15f), head, frame.Lateral, thick, thick, wood);
            b.Transform = new Transform3D(GetGroundBasis(frame, s), foot);
            b.Wobble = 0.012f;
            b.Surface = SurfaceKind.Stone;
            SceneryMeshes.AddBlock(b, new Vector3(0f, 0.05f, 0f), new Vector3(thick + 0.17f, 0.22f, thick + 0.17f), stone ? SanctuaryFlags[2] : Flags[1], 0.05f);
            b.Surface = stone ? SurfaceKind.Stone : SurfaceKind.Wood;
            b.Wobble = 0f;
            b.AtOrigin();

            // 桁を受けて手前へ突き出す梁と、柱との接合部の添え木・木栓。
            AddBeam(b, Under(platform, s, lateral - 0.2f, joint), Under(platform, s, PlatformHalfWidth - 0.1f, joint), Vector3.Up, 0.15f, 0.15f, light);
            if (stone)
            {
                continue;
            }

            AddBeam(b, Under(platform, s, lateral + (thick * 0.5f), joint), Under(platform, s, lateral + (thick * 0.5f) + 0.05f, joint), Vector3.Up, 0.27f, 0.27f, Planks[2]);
            AddBeam(b, Under(platform, s, PlatformHalfWidth - 0.11f, joint), Under(platform, s, PlatformHalfWidth - 0.07f, joint), Vector3.Up, 0.06f, 0.06f, Planks[2]);
            if (clearance < 1.4f)
            {
                continue;
            }

            // 柱から桁へ斜めに渡す方杖。足場の外へは出さない。
            foreach (var direction in (ReadOnlySpan<int>)[-1, 1])
            {
                var reach = s + (direction * 0.52f);
                if (reach < platform.SStart + 0.1f || reach > platform.SEnd - 0.1f)
                {
                    continue;
                }

                AddBeam(
                    b, Under(platform, s + (direction * 0.05f), lateral + 0.06f, joint + 0.47f), Under(platform, reach, lateral + 0.06f, PlatformThickness + 0.02f),
                    frame.Lateral, 0.09f, 0.1f, light);
            }
        }
    }

    private void BuildForest()
    {
        Mesh[] trees = [.. Build(5, i => SceneryMeshes.BuildTree(100 + i)), .. Build(3, i => SceneryMeshes.BuildConifer(120 + i))];
        for (var s = -14f; s < _stage.Length + 24f; s += _density.TreeStep)
        {
            if (_stage.IsRestCamp && s is > RestCamp3D.MoonGapMinS and < RestCamp3D.MoonGapMaxS)
            {
                continue;
            }

            // 奥ほど大きく密に植え、祭壇の周りは空けて広場にする。
            var lateral = -Range(_density.TreeNear, _density.TreeFar);
            if (!_stage.IsRestCamp && s > SanctuaryS && s < _stage.Length + 1f && lateral > -10f)
            {
                lateral = -Range(10f, 13f);
            }

            var scale = Range(1.0f, 1.5f) * Mathf.Lerp(1.05f, 1.7f, Mathf.Min(Mathf.InverseLerp(-4f, -13f, lateral), 1f));
            Place("Tree", trees[_random.Next(trees.Length)], s + Scatter(0.6f), lateral, Range(0f, 360f), new Vector3(scale, scale * Range(0.9f, 1.2f), scale), _backgroundPaint, footprint: 0.3f);
        }

        Mesh[] bushes = [.. Build(4, i => SceneryMeshes.BuildBush(140 + i))];
        for (var s = -12f; s < _stage.Length + 24f; s += _density.BushStep)
        {
            Place("Bush", bushes[_random.Next(bushes.Length)], s + Scatter(0.8f), -Range(3.6f, 7f), Range(0f, 360f), Vector3.One * Range(0.9f, 1.7f), _paint, footprint: 0.3f);
        }
    }

    /// <summary>森の通路の奥に点々と残る遺跡。</summary>
    private void BuildRuins()
    {
        if (_archetype is null)
        {
            ReadOnlySpan<(float S, float Lateral, float Height, bool Broken)> pillars =
            [
                (2.5f, -4.6f, 2.6f, true), (6.2f, -4.3f, 3.6f, false), (15.5f, -4.8f, 1.7f, true), (19.4f, -4.3f, 3.4f, false),
                (22.6f, -4.1f, 3.4f, false), (28.2f, -4.7f, 2.2f, true), (33.6f, -4.5f, 3.2f, true), (38.4f, -4.3f, 3.6f, false), (41.4f, -4.1f, 3.6f, false),
            ];
            for (var i = 0; i < pillars.Length; i++)
            {
                var (s, lateral, height, broken) = pillars[i];
                Place("Pillar", SceneryMeshes.BuildPillar(200 + i, height, broken), s, lateral, Range(-12f, 12f), Vector3.One, _paint, footprint: 0.5f);
            }

            Place("Arch", SceneryMeshes.BuildArch(220, 2.6f), 11f, -5.6f, 6f, Vector3.One, _paint);
            Place("Arch", SceneryMeshes.BuildArch(221, 2.2f), 31f, -6.2f, -14f, Vector3.One * 1.1f, _paint);

            Mesh[] rubble = [.. Build(3, i => SceneryMeshes.BuildRubble(230 + i))];
            foreach (var s in (ReadOnlySpan<float>)[4.2f, 9f, 17f, 25f, 29.6f, 36.5f, 44f, 57f])
            {
                Place("Rubble", rubble[_random.Next(rubble.Length)], s, -Range(3.7f, 4.6f), Range(0f, 360f), Vector3.One * Range(0.7f, 1.1f), _paint);
            }

            Mesh[] crystals = [.. Build(3, i => SceneryMeshes.BuildCrystals(240 + i, _theme.Crystal))];
            foreach (var s in (ReadOnlySpan<float>)[3.6f, 8f, 14f, 20.6f, 26.5f, 34.6f, 39.6f, 45f, 47.6f, 54.6f, 57.8f])
            {
                Place("Crystal", crystals[_random.Next(crystals.Length)], s, -Range(3.6f, 5.2f), Range(0f, 360f), Vector3.One * Range(0.6f, 1.2f), _glow);
                AddCrystalBounce(s);
            }

            return;
        }

        // プロシージャルシード時は、森の通路区間(2〜41m)の石柱・アーチ・石垣・瓦礫・結晶を、風景の型の密度でシード配置する。
        var meshSeed = _seed & 0xFF;
        var isCorridor = _archetype == SceneryArchetype.RuinCorridor;
        for (var i = 0; i < _density.Pillars; i++)
        {
            var baseS = Mathf.Lerp(2.2f, 41.2f, (i + 0.5f) / _density.Pillars);
            var s = Mathf.Clamp(baseS + Scatter(isCorridor ? 0.25f : 1.1f), 1.8f, 41.5f);

            // 回廊では、手前と奥の2列に並べて柱廊の名残に見せる。
            var lateral = !isCorridor ? -Range(4.0f, 5.2f) : i % 3 == 2 ? -Range(7.2f, 7.8f) : -Range(4.1f, 4.5f);
            var height = isCorridor ? Range(2.8f, 4.2f) : Range(1.7f, 3.8f);
            var broken = _random.NextSingle() < (isCorridor ? 0.35f : 0.45f);
            Place("Pillar", SceneryMeshes.BuildPillar(200 + i + meshSeed, height, broken), s, lateral, Range(-16f, 16f), Vector3.One, _paint, footprint: 0.5f);
        }

        for (var i = 0; i < _density.Arches; i++)
        {
            var archS = Mathf.Lerp(6f, 38f, (i + 0.5f) / _density.Arches) + Scatter(Mathf.Min(10f / _density.Arches, 5f));
            var archScale = Range(0.95f, 1.15f);
            Place("Arch", SceneryMeshes.BuildArch(220 + i + meshSeed, Range(2.1f, 2.8f)), archS, -Range(5.3f, 6.5f), Range(-16f, 16f), Vector3.One * archScale, _paint, footprint: 2f);
        }

        for (var i = 0; i < _density.Walls; i++)
        {
            // 長い石垣は沈めず、段ごと坂に沿わせる。
            var s = Mathf.Lerp(1f, 42f, (i + 0.5f) / _density.Walls) + Scatter(1.5f);
            var wall = Place("Wall", SceneryMeshes.BuildWall(260 + i + meshSeed), s, -Range(5.4f, 6.6f), 0f, Vector3.One, _paint);
            wall.Basis = GetGroundBasis(_stage.SampleMainExtendedFrame(s), s).ScaledLocal(Vector3.One * Range(0.95f, 1.25f));
        }

        Mesh[] procRubble = [.. Build(3, i => SceneryMeshes.BuildRubble(230 + i))];
        for (var s = Range(3f, 5.5f); s < _stage.Length - 2f; s += _density.RubbleStep * Range(0.8f, 1.2f))
        {
            if (s > SanctuaryS + 2f && s < _stage.Length - 4f)
            {
                continue;
            }

            Place("Rubble", procRubble[_random.Next(procRubble.Length)], s, -Range(3.7f, 4.7f), Range(0f, 360f), Vector3.One * Range(0.7f, 1.15f), _paint, footprint: 0.5f);
        }

        Mesh[] procCrystals = [.. Build(3, i => SceneryMeshes.BuildCrystals(240 + i, _theme.Crystal))];
        var lastLight = float.MinValue;
        for (var s = Range(0.3f, 0.9f) * _density.CrystalStep; s < _stage.Length - 1.5f; s += _density.CrystalStep * Range(0.8f, 1.2f))
        {
            // 大きな結晶ほど奥へ置き、小さな群れを道沿いに散らす。
            var depth = _random.NextSingle();
            var size = Mathf.Lerp(0.7f, _density.CrystalSize, depth * depth) * Range(0.85f, 1.15f);
            var lateral = -Mathf.Lerp(3.6f, _density.CrystalFar, depth);
            if (s > SanctuaryS && s < _stage.Length - 1f && lateral < -5f)
            {
                continue;
            }

            Place("Crystal", procCrystals[_random.Next(procCrystals.Length)], s, lateral, Range(0f, 360f), Vector3.One * size, _glow, footprint: 0.15f);

            // 密に生えていても、照り返しの光は一定の間隔より詰めない。
            if (s - lastLight > 3.4f)
            {
                lastLight = s;
                AddCrystalBounce(s);
            }
        }
    }

    /// <summary>ボスエリア。巨大な結晶を祀る祭壇を、石柱とアーチが囲む。</summary>
    private void BuildSanctuary()
    {
        var ground = GetBackHeight(AltarS, AltarLateral);
        Place("Altar", SceneryMeshes.BuildAltar(), AltarS, AltarLateral, 0f, Vector3.One, _paint);
        var crystal = Place("GreatCrystal", SceneryMeshes.BuildCrystals(300, _theme.Crystal), AltarS, AltarLateral, 20f, Vector3.One * 3.1f, _glow);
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
            Place("SanctuaryPillar", SceneryMeshes.BuildPillar(310 + i, height, broken), s, lateral, Range(-12f, 12f), Vector3.One * 1.12f, _paint, footprint: 0.5f);
        }

        Place("SanctuaryArch", SceneryMeshes.BuildArch(330, 3.2f), AltarS, -10.4f, 0f, Vector3.One * 1.35f, _paint);

        // 床に刻まれた、淡く光る魔法陣。
        var runes = ViewParts.CreateGlowMaterial();
        runes.AlbedoColor = _theme.Crystal with { A = 0.22f };
        foreach (var radius in (ReadOnlySpan<float>)[1.35f, 2.1f])
        {
            var ring = Add("Rune", CreateRuneRing(radius), runes, castsShadow: false);
            ring.Transform = GetDetailFrame(AltarS, -0.8f, 0.012f);
        }
    }

    private void BuildUndergrowth()
    {
        Mesh[] grass = [.. Build(4, i => SceneryMeshes.BuildGrass(400 + i))];
        for (var s = -10f; s < _stage.Length + 22f; s += _density.GrassStep)
        {
            Place("Grass", grass[_random.Next(grass.Length)], s + Scatter(0.25f), -Range(3.35f, 6.5f), Range(0f, 360f), Vector3.One * Range(0.8f, 1.5f), _paint);

            // 手前の縁は、足元を隠さない低い草だけにする。
            if (_random.NextSingle() < 0.55f)
            {
                var edge = PlaceOnGround("EdgeGrass", grass[_random.Next(grass.Length)], s + Scatter(0.25f), _near - 0.03f, Range(-20f, 20f), Vector3.One * Range(0.4f, 0.62f), _paint);

                // 細い葉の影が、石の上で黒い引っかき傷のように見えるのを避ける。
                edge.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
        }

        Mesh[] mushrooms =
        [
            SceneryMeshes.BuildMushrooms(420, new Color("e8574a")), SceneryMeshes.BuildMushrooms(421, new Color("f09a4c")), SceneryMeshes.BuildMushrooms(422, new Color("b58be0")),
        ];
        for (var s = 1.5f; s < _stage.Length; s += _density.MushroomStep)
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
                Place("Boulder", boulders[i % 3], end + (outward * (1.15f + (i * 0.95f))), 0.55f - (i * 1.7f % 3.8f), i * 77f, Vector3.One * scale, _paint, footprint: 0.5f);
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

    /// <summary>結晶の群れの手前に置く、石畳と足場の裏への照り返し。</summary>
    private void AddCrystalBounce(float s) => AddLight(s, -2.8f, 1.1f, 4.6f, 1.2f, falloff: 0.9f);

    /// <summary>結晶の光。<paramref name="height"/> は地面からの高さ。数を置けるよう影は落とさず、画面から遠いものは消す。</summary>
    /// <param name="falloff">減衰の急さ。床のすぐ上に置く光は下げて、真下だけが白く飛ばないようにする。</param>
    private void AddLight(float s, float lateral, float height, float range, float energy, float falloff = 1.3f)
    {
        var frame = _stage.SampleMainExtendedFrame(s);
        var shift = lateral < 0f ? _stage.ScenerySplitOffset(s) : 0f;
        _root.AddChild(new OmniLight3D
        {
            Name = "CrystalLight",
            Position = frame.Position + (frame.Lateral * (lateral + shift)) + (Vector3.Up * (_stage.Map.GetGroundY(s) + height)),
            LightColor = _theme.Crystal,
            LightEnergy = energy * _theme.CrystalLight,
            LightSpecular = 0f,
            OmniRange = range,
            OmniAttenuation = falloff,
            ShadowEnabled = false,
            DistanceFadeEnabled = true,
            DistanceFadeBegin = 24f,
            DistanceFadeLength = 8f,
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
    /// ラインに沿った向きを基準に、地面の高さへ合わせて置く。奥側の飾りは道中分岐の上ルートを
    /// 避けるため、さらに奥へずらして置く。
    /// </summary>
    /// <param name="footprint">足元の半幅(m)。坂の低い側で浮かないよう、この範囲でいちばん低い地面に合わせる。</param>
    private MeshInstance3D Place(
        string name, Mesh mesh, float s, float lateral, float yawDegrees, Vector3 scale, Material material, float footprint = 0f)
    {
        var frame = _stage.SampleMainExtendedFrame(s);
        if (lateral < 0f)
        {
            lateral += _stage.ScenerySplitOffset(s);
        }

        return PlaceOnFrame(name, mesh, frame, s, lateral, yawDegrees, scale, material, footprint * scale.X);
    }

    /// <summary>足元の縁など、飾りずらしをしない地面基準で置く。</summary>
    private MeshInstance3D PlaceOnGround(string name, Mesh mesh, float s, float lateral, float yawDegrees, Vector3 scale, Material material) =>
        PlaceOnFrame(name, mesh, _stage.SampleMainExtendedFrame(s), s, lateral, yawDegrees, scale, material, 0f);

    private MeshInstance3D PlaceOnFrame(
        string name, Mesh mesh, LineFrame frame, float s, float lateral, float yawDegrees, Vector3 scale, Material material, float footprint)
    {
        var map = _stage.Map;
        var ground = Mathf.Min(map.GetGroundY(s), Mathf.Min(map.GetGroundY(s - footprint), map.GetGroundY(s + footprint)));
        var basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral) * new Basis(Vector3.Up, Mathf.DegToRad(yawDegrees));
        var instance = Add(name, mesh, material);
        instance.Transform = new Transform3D(basis.ScaledLocal(scale), frame.Position + (frame.Lateral * lateral) + (Vector3.Up * (ground + GetBackHeight(s, lateral))));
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

    private float DetailRange(float min, float max) => Mathf.Lerp(min, max, _detail.NextSingle());
}
