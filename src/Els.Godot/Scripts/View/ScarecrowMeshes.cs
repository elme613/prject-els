using System;
using System.Collections.Generic;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>休憩マップに立つ、技の試し撃ち用の大型カカシのメッシュ。全高は約2.1m。手足は動かないので、すべて胴と頭に含める。</summary>
internal static class ScarecrowMeshes
{
    /// <summary>頭のてっぺん（帽子の先）までの高さ(m)。</summary>
    public const float Height = 2.1f;

    /// <summary>腕木の、中心から先までの長さ(m)。</summary>
    private const float ArmReach = 0.86f;
    private const float ArmY = 1.3f;
    private const float NeckY = 1.5f;

    private static readonly Color Wood = new("8a5f3c");
    private static readonly Color Straw = new("e0b555");
    private static readonly Color DarkStraw = new("b98a38");
    private static readonly Color Sack = new("d2b688");
    private static readonly Color Rope = new("7a5632");
    private static readonly Color Cloth = new("8e3f3a");
    private static readonly Color Hat = new("a9803f");
    private static readonly Color Ink = new("33241f");
    private static readonly Color Patch = new("5f7c94");

    /// <summary>藁のほかに混ざる、木と布の色。</summary>
    private static readonly Dictionary<Color, PartKind> Materials = new()
    {
        [Wood] = PartKind.Wood, [Wood.Lightened(0.06f)] = PartKind.Wood, [Wood.Darkened(0.15f)] = PartKind.Wood,
        [Sack] = PartKind.Felt, [Rope] = PartKind.Felt, [Cloth] = PartKind.Felt, [Cloth.Lightened(0.1f)] = PartKind.Felt,
        [Cloth.Lerp(Patch, 0.75f)] = PartKind.Felt, [Patch] = PartKind.Felt, [Ink] = PartKind.Gloss,
    };

    /// <summary>動かない手足の代わりに使う、何も描かないメッシュ。</summary>
    private static readonly ArrayMesh Nothing = new();

    public static EnemyBody Create() => new()
    {
        // 腰を地面すれすれに置き、殴られると柱の根元からのけぞるようにする。
        HipY = 0.06f,
        NeckY = NeckY,
        Shoulder = new Vector3(0.2f, ArmY, 0f),
        UpperArmLength = 0.2f,
        LowerArmLength = 0.2f,
        LegRoot = new Vector3(0.05f, 0.06f, 0f),
        ThighLength = 0.05f,
        ShinLength = 0.05f,
        AnkleY = 0.01f,
        Foot = Vector3.Zero,
        LeftHand = new Vector3(-0.5f, ArmY, 0f),
        SwingCenter = new Vector3(0f, ArmY, 0f),
        SwingRadius = 0.3f,
        RestAngle = 0f,
        WeaponLength = 1f,
        MaxWeaponScale = 1f,
        Stride = 0f,
        StepRate = 0f,
        CenterY = 1.05f,
        LyingHeight = 0.3f,
        AuraSize = new Vector3(1.9f, 2.5f, 1.4f),
        ShadowSize = 1.5f,
        Torso = BuildTorso(),
        Head = BuildHead(),
        Eyes = BuildEyes(),
        UpperArm = Nothing,
        LowerArm = Nothing,
        Hand = Nothing,
        Thigh = Nothing,
        Shin = Nothing,
        FootMesh = Nothing,
        Weapon = Nothing,
        EyeColor = new Color("ffcf6a"),
    };

    /// <summary>十字に組んだ柱に、縄で縛った麦わらの胴と、ボロ布のマントを着せる。</summary>
    private static ArrayMesh BuildTorso()
    {
        var b = new LowPolyMeshBuilder(820) { ValueJitter = 0.1f, HueJitter = 0.014f, Crease = 42f, Materials = Materials };
        b.Loft(7, Wood, [new(-0.2f, 0.12f, 0.12f), new(0.3f, 0.105f, 0.105f), new(1.1f, 0.1f, 0.1f), new(1.62f, 0.085f, 0.085f)]);

        // 腕木。両袖をかぶせ、先から藁を覗かせる。
        b.At(new Vector3(0f, ArmY, 0f), new Vector3(0f, 0f, 92f));
        b.Loft(6, Wood.Lightened(0.06f), [new(-ArmReach, 0.06f, 0.06f), new(0f, 0.075f, 0.075f), new(ArmReach, 0.06f, 0.06f)]);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(0f, ArmY, 0f), new Vector3(0f, 0f, side * 92f));
            b.Loft(
                7, Cloth.Lerp(Patch, 0.75f),
                [new(-0.64f, 0.15f, 0.15f), new(-0.6f, 0.17f, 0.17f), new(-0.34f, 0.125f, 0.125f), new(-0.12f, 0.16f, 0.16f)]);
            b.Loft(7, Rope, [new(-0.56f, 0.172f, 0.172f), new(-0.51f, 0.165f, 0.165f)]);
            AddStraws(b, new Vector3(0f, -0.6f, 0f), 0.1f, 0.26f, 9);
        }

        b.AtOrigin();

        // 麦わらの胴。腰と胸で縄に締められて、樽のように膨らむ。
        b.Wobble = 0.018f;
        b.Loft(
            10, Straw,
            [
                new(0.5f, 0.33f, 0.28f, Color: DarkStraw), new(0.62f, 0.32f, 0.27f), new(0.72f, 0.265f, 0.225f), new(0.9f, 0.35f, 0.3f),
                new(1.12f, 0.37f, 0.31f), new(1.34f, 0.29f, 0.245f), new(1.47f, 0.14f, 0.13f),
            ]);
        b.Wobble = 0f;
        b.Loft(10, Rope, [new(0.69f, 0.28f, 0.24f), new(0.72f, 0.295f, 0.255f), new(0.75f, 0.28f, 0.24f)]);
        b.Loft(10, Rope, [new(1.35f, 0.29f, 0.25f), new(1.38f, 0.285f, 0.245f), new(1.41f, 0.25f, 0.215f)]);
        AddStraws(b, new Vector3(0f, 0.56f, 0f), 0.27f, 0.3f, 22);

        AddTarget(b);
        EnemyMeshes.AddCloak(b, Cloth, [(1.47f, 0.2f, 0.18f), (1.34f, 0.37f, 0.32f), (1f, 0.45f, 0.42f), (0.52f, 0.52f, 0.5f)], -0.16f);

        // 首元で留めた布と、マントの継ぎ当て。
        b.Loft(9, Cloth.Lightened(0.1f), [new(1.38f, 0.25f, 0.23f), new(1.45f, 0.26f, 0.24f), new(1.52f, 0.15f, 0.14f)]);
        b.At(new Vector3(0.3f, 0.86f, 0.41f), new Vector3(0f, 34f, 8f));
        b.Box(Vector3.Zero, new Vector3(0.17f, 0.17f, 0.02f), Patch);
        b.AtOrigin();
        return b.Build();
    }

    /// <summary>胸に縛り付けた、赤白の丸い的。正面(-Z)を向く。</summary>
    private static void AddTarget(LowPolyMeshBuilder b)
    {
        b.At(new Vector3(0f, 1.06f, -0.315f), new Vector3(-90f, 0f, 0f));
        ReadOnlySpan<(float Radius, Color Color)> rings =
            [(0.25f, Wood.Darkened(0.15f)), (0.225f, new Color("f3ead6")), (0.165f, new Color("d2402f")), (0.105f, new Color("f3ead6")), (0.05f, new Color("d2402f"))];
        for (var i = 0; i < rings.Length; i++)
        {
            var (radius, color) = rings[i];
            var top = 0.03f + (i * 0.011f);
            b.Loft(14, color, [new(i == 0 ? -0.05f : top - 0.011f, radius, radius), new(top, radius, radius)]);
        }

        b.AtOrigin();
    }

    /// <summary>口を縄で縛った麻袋の頭。縫い目の口と、つばの広い藁帽子。</summary>
    private static ArrayMesh BuildHead()
    {
        var b = new LowPolyMeshBuilder(821) { ValueJitter = 0.08f, Crease = 42f, Materials = Materials };
        b.Wobble = 0.012f;
        b.Ellipsoid(new Vector3(0f, 1.69f, 0f), new Vector3(0.235f, 0.215f, 0.225f), Sack, 10, 6);
        b.Wobble = 0f;
        b.Loft(8, Rope, [new(1.49f, 0.13f, 0.125f), new(1.53f, 0.145f, 0.14f)]);
        AddStraws(b, new Vector3(0f, 1.52f, 0f), 0.12f, 0.15f, 11);

        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Ellipsoid(new Vector3(side * 0.088f, 1.715f, -0.196f), new Vector3(0.05f, 0.056f, 0.03f), Ink, 8, 5);
        }

        // ジグザグに縫った口。
        for (var i = -2; i <= 2; i++)
        {
            var x = i * 0.038f;
            b.At(new Vector3(x, 1.6f + (Mathf.Abs(i) * 0.011f), -0.2f + (Mathf.Abs(i) * 0.006f)), new Vector3(0f, 0f, i % 2 == 0 ? 24f : -24f));
            b.Box(Vector3.Zero, new Vector3(0.012f, 0.055f, 0.016f), Ink);
        }

        b.At(new Vector3(0f, 1.8f, 0.02f), new Vector3(-7f, 0f, 5f));
        b.Loft(
            11, Hat,
            [
                new(-0.01f, 0.2f, 0.2f, Color: DarkStraw), new(-0.03f, 0.4f, 0.38f, Color: Hat.Darkened(0.14f)), new(0.005f, 0.41f, 0.39f), new(0.04f, 0.225f, 0.215f),
                new(0.09f, 0.215f, 0.205f, Color: Cloth), new(0.11f, 0.195f, 0.185f), new(0.21f, 0.13f, 0.125f), new(Height - 1.8f, 0.03f, 0.03f),
            ]);
        return b.Build();
    }

    /// <summary>目の奥で灯る、小さな光。</summary>
    private static ArrayMesh BuildEyes()
    {
        var b = new LowPolyMeshBuilder(822);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Ellipsoid(new Vector3(side * 0.088f, 1.715f, -0.222f), new Vector3(0.02f, 0.024f, 0.01f), Colors.White, 6, 4);
        }

        return b.Build();
    }

    /// <summary>根元の輪から下へ放射状に飛び出す藁。</summary>
    private static void AddStraws(LowPolyMeshBuilder b, Vector3 center, float radius, float length, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Tau / count);
            var outward = new Vector3(sin, 0f, cos);
            var side = new Vector3(cos, 0f, -sin) * 0.03f;
            var root = center + (outward * radius);
            var tip = root + (outward * (length * (0.25f + (0.16f * (i % 3))))) + (Vector3.Down * (length * (0.8f + (0.2f * (i * 7 % 4 / 3f)))));
            var back = root - (outward * 0.03f);
            var color = i % 2 == 0 ? Straw : DarkStraw.Lightened(0.1f);
            b.Triangle(root + side, root - side, tip, color);
            b.Triangle(root - side, back, tip, color);
            b.Triangle(back, root + side, tip, color);
        }
    }
}
