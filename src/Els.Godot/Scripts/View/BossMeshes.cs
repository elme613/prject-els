using System;
using System.Collections.Generic;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ボス3種のメッシュ。ここでは精鋭ボス「フォレスト・ゴーレムナイト」を作る。苔むした石の鎧をまとい、全高は約2m（角を除く）。
/// 大型ボスは BossMeshes.Titan.cs、エリアボスは BossMeshes.Colossus.cs にある。
/// </summary>
internal static partial class BossMeshes
{
    private const float HipY = 0.72f;
    private const float NeckY = 1.5f;
    private const float UpperArm = 0.38f;
    private const float LowerArm = 0.38f;
    private const float Thigh = 0.3f;
    private const float Shin = 0.3f;
    private const float AnkleY = 0.16f;

    private static readonly Color Stone = new("a5a598");
    private static readonly Color DarkStone = new("77796f");
    private static readonly Color PaleStone = new("c6c2ae");
    private static readonly Color Bronze = new("c08d45");
    private static readonly Color Cloth = new("3f6b52");
    private static readonly Color Horn = new("e9dcb8");
    private static readonly Color GolemGrip = new("6d4b34");
    private static Color Moss => SceneryMeshes.Moss;

    /// <summary>石の体に混ざる、金具・布・苔・握りの色。ここにない色は石として扱う。</summary>
    /// <remarks>色は他のファイルにも分かれているので、すべて用意できてから作る。</remarks>
    private static Dictionary<Color, PartKind> Materials => field ??= new()
    {
        [Bronze] = PartKind.Metal, [Gold] = PartKind.Metal, [DarkGold] = PartKind.Metal,
        [Cloth] = PartKind.Felt, [TitanCloth] = PartKind.Felt, [RuinTeal] = PartKind.Felt,
        [Moss] = PartKind.Felt, [Moss.Darkened(0.08f)] = PartKind.Felt,
        [GolemGrip] = PartKind.Leather, [TitanGrip] = PartKind.Leather,
        [Horn] = PartKind.Gloss, [Horn.Darkened(0.1f)] = PartKind.Gloss,
        [Obsidian] = PartKind.Leather, [DarkObsidian] = PartKind.Leather,
    };

    /// <summary>ランの精鋭ボス。練習場とダンジョンのボスも同じ。</summary>
    public static EnemyBody Create() => new()
    {
        HipY = HipY,
        NeckY = NeckY,
        Shoulder = new Vector3(0.52f, 1.3f, 0f),
        UpperArmLength = UpperArm,
        LowerArmLength = LowerArm,
        LegRoot = new Vector3(0.21f, 0.72f, 0f),
        ThighLength = Thigh,
        ShinLength = Shin,
        AnkleY = AnkleY,
        Foot = new Vector3(0.28f, 0f, 0f),
        LeftHand = new Vector3(-0.66f, 0.72f, -0.18f),
        SwingCenter = new Vector3(0.26f, 1.08f, -0.12f),
        SwingRadius = 0.46f,
        RestAngle = 116f,
        WeaponLength = 1.62f,
        MaxWeaponScale = 1.3f,
        TwoHanded = false,
        Stride = 0.3f,
        StepRate = 2.1f,
        CenterY = 1f,
        LyingHeight = 0.42f,
        AuraSize = new Vector3(2.2f, 2.7f, 2f),
        ShadowSize = 1.9f,
        OutlineWidth = 0.04f,
        Telegraphs = true,
        Torso = BuildTorso(),
        TorsoGlow = BuildCore(),
        Head = BuildHead(),
        Eyes = BuildEyes(),
        UpperArm = BuildUpperArm(),
        LowerArm = BuildLowerArm(),
        Hand = BuildFist(),
        Thigh = EnemyMeshes.BuildSegment(Thigh, 0.17f, 0.14f, DarkStone, 701),
        Shin = BuildShin(),
        FootMesh = BuildFoot(),
        Weapon = BuildGreatsword(),
        WeaponGlow = BuildRunes(),
        EyeColor = new Color("ffd23c"),
    };

    /// <summary>角の立った石を組むビルダー。苔や丸石のような、緩い角でつながる面だけをならす。</summary>
    private static LowPolyMeshBuilder CreateStone(int seed, float valueJitter, float wobble = 0f) =>
        new(seed) { ValueJitter = valueJitter, Wobble = wobble, Crease = 38f, Materials = Materials };

    /// <summary>根元から外へ張り出し、先が上へ反る角を1本足す。</summary>
    /// <param name="side">左が -1、右が 1。</param>
    /// <param name="reach">横へ張り出す長さ。</param>
    /// <param name="rise">先の、根元からの高さ。</param>
    private static void AddHorn(LowPolyMeshBuilder b, int side, Vector3 root, float reach, float rise, float radius, Color band, Color horn)
    {
        const int count = 8;
        var rings = new List<Vector3[]>();
        for (var i = 0; i < count; i++)
        {
            var t = i / (count - 1f);
            var center = new Vector3(
                side * (root.X + (reach * Mathf.Sin(t * 1.75f))), root.Y - (rise * 0.18f * Mathf.Sin(t * Mathf.Pi)) + (rise * t * t), root.Z - (reach * 0.35f * t));
            var size = radius * (1f - (t * 0.95f));
            var (sin, cos) = Mathf.SinCos(side * -Mathf.Lerp(1.4f, 0.05f, t));
            var ring = LowPolyMeshBuilder.CreateRing(6, new Ring(0f, size, size));
            for (var k = 0; k < ring.Length; k++)
            {
                // 輪の面を、角の伸びる向きへ傾ける。
                ring[k] = center + new Vector3(ring[k].X * cos, ring[k].X * sin, ring[k].Z);
            }

            rings.Add(ring);
        }

        b.Loft(rings, i => i is 0 or 3 ? band : i % 2 == 0 ? horn : horn.Darkened(0.12f), capStart: true);
    }

    private static ArrayMesh BuildTorso()
    {
        var b = CreateStone(700, 0.08f);

        // 腰・くびれ・張り出した胸板。
        b.Loft(
            8, DarkStone,
            [
                new(0.58f, 0.3f, 0.23f), new(0.74f, 0.34f, 0.26f, Color: Bronze), new(0.84f, 0.35f, 0.27f), new(0.96f, 0.35f, 0.26f, Color: Stone),
                new(1.06f, 0.47f, 0.35f, Color: PaleStone), new(1.28f, 0.55f, 0.4f, Color: Stone), new(1.44f, 0.47f, 0.34f), new(1.54f, 0.26f, 0.22f),
            ], 0.72f);

        // 胸板の合わせ目と、核を囲む枠。
        b.Loft(8, Bronze, [new(1.06f, 0.2f, 0.09f, 0f, -0.36f), new(1.2f, 0.23f, 0.11f, 0f, -0.365f), new(1.34f, 0.18f, 0.08f, 0f, -0.33f)], 0.8f);

        // 前垂れと、苔色の破れたマント。
        ReadOnlySpan<Vector2> tabard = [new(-0.17f, 0.8f), new(0.17f, 0.8f), new(0.2f, 0.38f), new(0.08f, 0.3f), new(0f, 0.36f), new(-0.1f, 0.27f), new(-0.2f, 0.4f)];
        b.At(new Vector3(0f, 0f, -0.27f), new Vector3(4f, 0f, 0f));
        b.Plate(tabard, 0.03f, Cloth);
        b.AtOrigin();
        b.Box(new Vector3(0f, 0.79f, -0.29f), new Vector3(0.24f, 0.17f, 0.06f), Bronze, 0.03f);
        EnemyMeshes.AddCloak(b, Cloth.Lightened(0.05f), [(1.46f, 0.42f, 0.38f), (1.25f, 0.56f, 0.5f), (0.85f, 0.6f, 0.62f), (0.42f, 0.66f, 0.74f)], -0.13f);

        // 肩から胸へかぶさる苔と、背中に生えた小さなキノコ。
        b.Wobble = 0.03f;
        b.Icosphere(new Vector3(-0.2f, 1.47f, 0.06f), new Vector3(0.3f, 0.1f, 0.28f), Moss, 1);
        b.Icosphere(new Vector3(0.26f, 1.45f, 0.1f), new Vector3(0.26f, 0.09f, 0.25f), Moss.Darkened(0.08f), 1);
        b.Icosphere(new Vector3(-0.36f, 1.3f, -0.24f), new Vector3(0.14f, 0.12f, 0.1f), Moss, 1);
        b.Icosphere(new Vector3(0.24f, 0.98f, -0.27f), new Vector3(0.12f, 0.07f, 0.08f), Moss, 1);
        b.Wobble = 0f;
        return b.Build();
    }

    /// <summary>胸の奥で脈打つ核。</summary>
    private static ArrayMesh BuildCore()
    {
        var b = new LowPolyMeshBuilder(702);
        b.Icosphere(new Vector3(0f, 1.2f, -0.455f), new Vector3(0.1f, 0.12f, 0.05f), Colors.White, 1);
        return b.Build();
    }

    private static ArrayMesh BuildHead()
    {
        var b = CreateStone(703, 0.08f);

        // 面頬の付いた石の大兜。
        b.Loft(
            8, Stone,
            [
                new(1.44f, 0.15f, 0.16f, 0f, -0.1f), new(1.53f, 0.235f, 0.235f, 0f, -0.1f, DarkStone), new(1.66f, 0.255f, 0.255f, 0f, -0.09f, Color: PaleStone),
                new(1.76f, 0.285f, 0.285f, 0f, -0.07f), new(1.88f, 0.23f, 0.235f, 0f, -0.05f), new(1.98f, 0.11f, 0.12f, 0f, -0.03f), new(2f, 0.02f, 0.02f, 0f, -0.03f),
            ], 0.85f);

        // 目の溝と、鼻筋・額の銅の飾り。
        b.Box(new Vector3(0f, 1.68f, -0.325f), new Vector3(0.36f, 0.075f, 0.05f), new Color("26231f"));
        b.Box(new Vector3(0f, 1.66f, -0.36f), new Vector3(0.055f, 0.26f, 0.05f), Bronze, 0.012f);
        b.Loft(6, Bronze, [new(1.76f, 0.09f, 0.045f, 0f, -0.35f), new(1.87f, 0.055f, 0.045f, 0f, -0.29f), new(2.06f, 0.01f, 0.01f, 0f, -0.27f)]);
        for (var i = -1; i <= 1; i++)
        {
            b.Box(new Vector3(i * 0.085f, 1.55f, -0.33f), new Vector3(0.03f, 0.1f, 0.04f), new Color("3a362f"));
        }

        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 横へ大きく張り出し、先だけ上へ反る大角。足場の下に立っても刺さらない高さに収める。
            var horn = new List<Vector3[]>();
            for (var i = 0; i < 7; i++)
            {
                var t = i / 6f;
                var center = new Vector3(side * (0.25f + (0.4f * Mathf.Sin(t * 1.7f))), 1.74f - (0.06f * t) + (0.3f * t * t), -0.06f - (0.2f * t));
                var radius = 0.088f * (1f - (t * 0.94f));
                var (sin, cos) = Mathf.SinCos(side * -Mathf.Lerp(1.3f, 0.1f, t));
                var ring = LowPolyMeshBuilder.CreateRing(6, new Ring(0f, radius, radius));
                for (var k = 0; k < ring.Length; k++)
                {
                    // 輪の面を、角の伸びる向きへ傾ける。
                    ring[k] = center + new Vector3(ring[k].X * cos, ring[k].X * sin, ring[k].Z);
                }

                horn.Add(ring);
            }

            b.Loft(horn, band => band == 0 ? Bronze : band % 2 == 0 ? Horn : Horn.Darkened(0.1f), capStart: true);
        }

        b.Wobble = 0.025f;
        b.Icosphere(new Vector3(-0.07f, 1.95f, 0.03f), new Vector3(0.2f, 0.09f, 0.2f), Moss, 1);
        b.Icosphere(new Vector3(0.18f, 1.84f, 0.09f), new Vector3(0.13f, 0.1f, 0.14f), Moss.Darkened(0.08f), 1);
        return b.Build();
    }

    private static ArrayMesh BuildEyes()
    {
        var b = new LowPolyMeshBuilder(704);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.1f, 1.685f, -0.358f), new Vector3(0f, 0f, side * 14f));
            b.Ellipsoid(Vector3.Zero, new Vector3(0.062f, 0.03f, 0.018f), Colors.White, 7, 4);
        }

        return b.Build();
    }

    /// <summary>上腕と、苔とトゲの載った大きな肩当て。</summary>
    private static ArrayMesh BuildUpperArm()
    {
        var b = CreateStone(705, 0.08f);
        b.Loft(7, DarkStone, [new(0f, 0.15f, 0.15f), new(-UpperArm, 0.125f, 0.125f), new(-UpperArm - 0.06f, 0.09f, 0.09f)]);
        b.Wobble = 0.03f;
        b.Icosphere(new Vector3(0f, 0.03f, 0f), new Vector3(0.29f, 0.25f, 0.29f), PaleStone, 1);
        b.Icosphere(new Vector3(0f, 0.19f, 0.02f), new Vector3(0.23f, 0.11f, 0.23f), Moss, 1);
        b.Wobble = 0f;
        b.Loft(8, Bronze, [new(-0.09f, 0.255f, 0.255f), new(-0.14f, 0.265f, 0.265f), new(-0.17f, 0.22f, 0.22f)]);
        for (var i = 0; i < 3; i++)
        {
            b.At(new Vector3(0f, 0.13f, 0f), new Vector3((i - 1) * 42f, 0f, 0f));
            b.Loft(5, Stone, [new(0.08f, 0.065f, 0.065f), new(0.27f, 0.006f, 0.006f)]);
        }

        return b.Build();
    }

    private static ArrayMesh BuildLowerArm()
    {
        var b = CreateStone(706, 0.08f);
        b.Loft(
            7, Stone,
            [new(0.05f, 0.1f, 0.1f), new(-0.02f, 0.145f, 0.145f), new(-0.2f, 0.175f, 0.175f, Color: Bronze), new(-0.26f, 0.185f, 0.185f), new(-LowerArm, 0.15f, 0.15f)], 0.85f);
        return b.Build();
    }

    private static ArrayMesh BuildFist()
    {
        var b = CreateStone(707, 0.08f);
        b.Box(new Vector3(0f, -0.05f, 0f), new Vector3(0.27f, 0.24f, 0.27f), DarkStone, 0.06f);
        for (var i = 0; i < 3; i++)
        {
            b.Box(new Vector3((i - 1) * 0.085f, -0.09f, -0.13f), new Vector3(0.075f, 0.15f, 0.07f), Stone, 0.02f);
        }

        return b.Build();
    }

    private static ArrayMesh BuildShin()
    {
        var b = CreateStone(708, 0.08f);
        b.Loft(7, Stone, [new(0.06f, 0.11f, 0.11f), new(-0.02f, 0.165f, 0.165f, Color: PaleStone), new(-0.12f, 0.17f, 0.17f), new(-Shin, 0.15f, 0.15f)], 0.85f);
        b.Icosphere(new Vector3(0f, 0f, -0.13f), new Vector3(0.1f, 0.12f, 0.08f), Bronze, 0);
        return b.Build();
    }

    private static ArrayMesh BuildFoot()
    {
        var b = CreateStone(709, 0.08f);
        b.Loft(
            8, DarkStone,
            [new(0f, 0.2f, 0.28f, 0f, -0.06f), new(0.11f, 0.205f, 0.28f, 0f, -0.06f, Stone), new(0.2f, 0.16f, 0.18f, 0f, 0f)], 0.7f);
        b.Wobble = 0.02f;
        b.Icosphere(new Vector3(0.04f, 0.17f, -0.16f), new Vector3(0.11f, 0.05f, 0.1f), Moss, 1);
        return b.Build();
    }

    /// <summary>遺跡の石板を削り出した、巨大な大剣。</summary>
    private static ArrayMesh BuildGreatsword()
    {
        var b = CreateStone(710, 0.08f);
        b.Loft(6, GolemGrip, [new(0.36f, 0.045f, 0.045f), new(0.05f, 0.052f, 0.052f), new(-0.2f, 0.05f, 0.05f)]);
        b.Icosphere(new Vector3(0f, 0.41f, 0f), Vector3.One * 0.09f, Bronze, 1);
        b.Box(new Vector3(0f, -0.24f, 0f), new Vector3(0.62f, 0.13f, 0.17f), Bronze, 0.035f);

        // 中央が厚く、左右の刃先へ薄くなる。刃こぼれを付けて石らしくする。
        ReadOnlySpan<(float Y, float Left, float Right)> profile =
            [(-0.28f, 0.19f, 0.19f), (-0.55f, 0.24f, 0.225f), (-0.78f, 0.22f, 0.25f), (-1.05f, 0.265f, 0.245f), (-1.3f, 0.25f, 0.27f), (-1.46f, 0.2f, 0.2f), (-1.64f, 0.01f, 0.01f)];
        for (var i = 0; i + 1 < profile.Length; i++)
        {
            var (y0, l0, r0) = profile[i];
            var (y1, l1, r1) = profile[i + 1];
            foreach (var z in (ReadOnlySpan<int>)[-1, 1])
            {
                Vector3 Core(float x, float y) => new(x * 0.55f, y, z * (Mathf.Abs(x) > 0.02f ? 0.062f : 0.006f));
                b.Quad(Core(-l0, y0), Core(r0, y0), Core(r1, y1), Core(-l1, y1), Stone);
                b.Quad(Core(r0, y0), new(r0, y0, 0f), new(r1, y1, 0f), Core(r1, y1), PaleStone);
                b.Quad(Core(-l0, y0), new(-l0, y0, 0f), new(-l1, y1, 0f), Core(-l1, y1), PaleStone);
            }
        }

        b.Wobble = 0.02f;
        b.Icosphere(new Vector3(0.1f, -0.36f, 0f), new Vector3(0.14f, 0.09f, 0.1f), Moss, 1);
        return b.Build();
    }

    /// <summary>大剣の腹に刻まれた、光る紋様。</summary>
    private static ArrayMesh BuildRunes()
    {
        var b = new LowPolyMeshBuilder(711) { ValueJitter = 0f };
        foreach (var z in (ReadOnlySpan<float>)[-0.066f, 0.066f])
        {
            for (var i = 0; i < 4; i++)
            {
                var y = -0.55f - (i * 0.22f);
                b.Quad(new(0f, y, z), new(0.05f, y - 0.07f, z), new(0f, y - 0.14f, z), new(-0.05f, y - 0.07f, z), Colors.White);
            }
        }

        return b.Build();
    }
}
