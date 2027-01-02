using System;
using System.Collections.Generic;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>雑魚敵（森のキノコ兵・ゴブリン騎士）のメッシュ。全高は約1.3m、2頭身。</summary>
internal static class EnemyMeshes
{
    private const float HipY = 0.3f;
    private const float NeckY = 0.68f;
    private const float UpperArm = 0.15f;
    private const float LowerArm = 0.15f;
    private const float Thigh = 0.13f;
    private const float Shin = 0.13f;
    private const float AnkleY = 0.07f;

    private static readonly Color Cream = new("f4e6c8");
    private static readonly Color Leather = new("7d5636");
    private static readonly Color Iron = new("8f99a3");
    private static readonly Color Gold = new("e8b84a");
    private static readonly Color Ink = new("3a2a2c");
    private static readonly Color GoblinSkin = new("86b34e");

    /// <summary>服や頭に混ざる、革と金具の色。</summary>
    private static readonly Dictionary<Color, PartKind> Materials = new() { [Leather] = PartKind.Leather, [Iron] = PartKind.Metal, [Gold] = PartKind.Metal };

    /// <summary><see cref="CreateMinion"/> で作れる見た目の数。</summary>
    public const int MinionVariants = 3;

    /// <param name="variant">0 = 赤いキノコ兵、1 = 角兜のゴブリン騎士、2 = 紫のキノコ兵。</param>
    public static EnemyBody CreateMinion(int variant)
    {
        var goblin = variant == 1;
        var cap = variant == 0 ? new Color("e2483d") : new Color("9a6bd0");
        var tunic = variant switch { 0 => new Color("8a9a55"), 1 => new Color("a5623e"), _ => new Color("5f8f93") };
        var cloak = variant switch { 0 => new Color("4f7d57"), 1 => new Color("5a5f8f"), _ => new Color("c98a4e") };
        var skin = goblin ? GoblinSkin : Cream;
        return new EnemyBody
        {
            HipY = HipY,
            NeckY = NeckY,
            Shoulder = new Vector3(0.18f, 0.6f, 0f),
            UpperArmLength = UpperArm,
            LowerArmLength = LowerArm,
            LegRoot = new Vector3(0.095f, 0.3f, 0f),
            ThighLength = Thigh,
            ShinLength = Shin,
            AnkleY = AnkleY,
            Foot = new Vector3(0.125f, 0f, 0f),
            LeftHand = new Vector3(-0.29f, 0.42f, -0.1f),
            SwingCenter = new Vector3(0.12f, 0.53f, -0.02f),
            SwingRadius = 0.27f,
            RestAngle = 58f,
            WeaponLength = 0.72f,
            MaxWeaponScale = 1.55f,
            Stride = 0.17f,
            StepRate = 4.2f,
            CenterY = 0.6f,
            LyingHeight = 0.24f,
            AuraSize = new Vector3(1.25f, 1.65f, 1.25f),
            ShadowSize = 0.95f,
            Torso = BuildTorso(tunic, cloak, 600 + variant),
            Head = goblin ? BuildGoblinHead() : BuildMushroomHead(cap, 610 + variant),
            Eyes = BuildEyes(goblin),
            UpperArm = BuildSegment(UpperArm, 0.062f, 0.055f, tunic.Darkened(0.12f), 620, PartKind.Felt),
            LowerArm = BuildSegment(LowerArm, 0.055f, 0.06f, goblin ? Iron : skin, 621, goblin ? PartKind.Metal : PartKind.Skin),
            Hand = BuildHand(goblin ? Leather : skin, goblin ? PartKind.Leather : PartKind.Skin),
            Thigh = BuildSegment(Thigh, 0.075f, 0.065f, Leather, 622, PartKind.Leather),
            Shin = BuildSegment(Shin, 0.066f, 0.07f, Leather.Lightened(0.1f), 623, PartKind.Leather),
            FootMesh = BuildFoot(goblin ? Iron : Leather.Darkened(0.15f), goblin ? PartKind.Metal : PartKind.Gloss),
            Weapon = goblin ? BuildSword() : BuildClub(),
            EyeColor = goblin ? new Color("ffe04a") : new Color("fff6d8"),
        };
    }

    /// <summary>付け根から -Y へ伸びる、少し太さの変わる筒。</summary>
    /// <param name="part"><see cref="PartKind.Plain"/> なら、石らしく角を残す。</param>
    public static ArrayMesh BuildSegment(float length, float top, float bottom, Color color, int seed, PartKind part = PartKind.Plain)
    {
        var b = part == PartKind.Plain ? new LowPolyMeshBuilder(seed) : LowPolyMeshBuilder.CreateSoft(seed, part);
        b.Loft(6, color, [new(top * 0.5f, top * 0.7f, top * 0.7f), new(0f, top, top), new(-length, bottom, bottom), new(-length - (bottom * 0.4f), bottom * 0.7f, bottom * 0.7f)]);
        return b.Build();
    }

    /// <summary>背中側だけを覆う、裾の広がったマント。</summary>
    /// <param name="rows">上から順の (高さ, 横の半径, 奥行きの半径)。</param>
    public static void AddCloak(LowPolyMeshBuilder b, Color color, ReadOnlySpan<(float Y, float Rx, float Rz)> rows, float hemJitter)
    {
        const int points = 9;
        var part = b.Part;
        b.Part = PartKind.Felt;
        var rings = new List<Vector3[]>();
        for (var row = 0; row < rows.Length; row++)
        {
            var (y, rx, rz) = rows[row];
            var ring = new Vector3[points];
            for (var i = 0; i < points; i++)
            {
                // 右脇から背中(+Z)を回って左脇まで。
                var (sin, cos) = Mathf.SinCos(Mathf.Lerp(-0.62f, 0.62f, i / (points - 1f)) * Mathf.Pi);
                var fold = row == 0 ? 1f : i % 2 == 0 ? 1.05f : 0.95f;
                var hem = row == rows.Length - 1 && i % 2 == 0 ? hemJitter : 0f;
                ring[i] = new Vector3(sin * rx * fold, y + hem, cos * rz * fold);
            }

            rings.Add(ring);
        }

        b.Loft(rings, band => band % 2 == 0 ? color : color.Darkened(0.08f), closed: false);
        b.Part = part;
    }

    private static ArrayMesh BuildTorso(Color tunic, Color cloak, int seed)
    {
        var b = LowPolyMeshBuilder.CreateSoft(seed, PartKind.Felt, materials: Materials);
        b.Loft(
            8, tunic,
            [
                new(0.2f, 0.215f, 0.185f, Color: tunic.Darkened(0.12f)), new(0.34f, 0.195f, 0.165f, Color: Leather), new(0.4f, 0.195f, 0.165f),
                new(0.54f, 0.185f, 0.155f), new(0.65f, 0.13f, 0.12f), new(0.7f, 0.09f, 0.09f),
            ]);
        b.Box(new Vector3(0f, 0.37f, -0.165f), new Vector3(0.09f, 0.075f, 0.03f), Gold, 0.012f);
        AddCloak(b, cloak, [(0.69f, 0.15f, 0.14f), (0.6f, 0.225f, 0.2f), (0.4f, 0.265f, 0.26f), (0.15f, 0.31f, 0.33f)], -0.05f);

        // 首元で留めるスカーフ。
        b.Loft(8, cloak.Lightened(0.12f), [new(0.62f, 0.17f, 0.165f), new(0.67f, 0.185f, 0.18f), new(0.72f, 0.13f, 0.13f)]);
        b.Icosphere(new Vector3(0f, 0.645f, -0.18f), new Vector3(0.036f, 0.036f, 0.025f), Gold, 0);
        return b.Build();
    }

    /// <summary>白い水玉の傘をかぶった、丸い頬のキノコ頭。</summary>
    private static ArrayMesh BuildMushroomHead(Color cap, int seed)
    {
        var b = LowPolyMeshBuilder.CreateSoft(seed, PartKind.Skin);
        b.Ellipsoid(new Vector3(0f, 0.86f, 0f), new Vector3(0.25f, 0.2f, 0.235f), Cream, 10, 6);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Part = PartKind.Gloss;
            b.Ellipsoid(new Vector3(side * 0.1f, 0.875f, -0.213f), new Vector3(0.042f, 0.058f, 0.03f), Ink, 8, 5);
            b.Part = PartKind.Felt;
            b.Ellipsoid(new Vector3(side * 0.175f, 0.81f, -0.178f), new Vector3(0.036f, 0.022f, 0.02f), new Color("f2a08c"), 6, 4);

            // への字に怒った眉。
            b.At(new Vector3(side * 0.105f, 0.952f, -0.212f), new Vector3(0f, side * -16f, side * 20f));
            b.Box(Vector3.Zero, new Vector3(0.1f, 0.026f, 0.03f), new Color("6b4a34"));
            b.AtOrigin();
        }

        b.Box(new Vector3(0f, 0.795f, -0.228f), new Vector3(0.07f, 0.02f, 0.02f), Ink);

        // ここから傘。
        b.At(new Vector3(0f, 0f, 0.02f), new Vector3(-3f, 0f, 0f));
        b.Loft(
            12, cap,
            [
                new(0.95f, 0.2f, 0.2f, Color: new Color("ead3ad")), new(0.93f, 0.4f, 0.39f, Color: cap.Darkened(0.12f)), new(0.985f, 0.43f, 0.42f),
                new(1.1f, 0.385f, 0.375f), new(1.215f, 0.27f, 0.26f, Color: cap.Lightened(0.08f)), new(1.285f, 0.13f, 0.125f), new(1.305f, 0.02f, 0.02f),
            ]);
        ReadOnlySpan<(float Angle, float Y, float Radius, float Size)> spots =
        [
            (0f, 1.13f, 0.355f, 0.075f), (0.95f, 1.05f, 0.4f, 0.05f), (-0.9f, 1.07f, 0.395f, 0.058f), (1.75f, 1.14f, 0.35f, 0.07f), (-1.8f, 1.13f, 0.355f, 0.062f),
            (2.65f, 1.07f, 0.395f, 0.06f), (-2.6f, 1.15f, 0.34f, 0.07f), (0.5f, 1.245f, 0.2f, 0.05f), (-2.2f, 1.26f, 0.17f, 0.045f),
        ];
        foreach (var (angle, y, radius, size) in spots)
        {
            var (sin, cos) = Mathf.SinCos(angle);
            b.Icosphere(new Vector3(sin * radius, y, -cos * radius), new Vector3(size, size * 0.85f, size), new Color("fff4dc"), 1);
        }

        return b.Build();
    }

    /// <summary>角付きの鉄兜をかぶった、耳の長いゴブリン頭。</summary>
    private static ArrayMesh BuildGoblinHead()
    {
        var b = LowPolyMeshBuilder.CreateSoft(613, PartKind.Skin, materials: Materials);
        b.Ellipsoid(new Vector3(0f, 0.88f, 0f), new Vector3(0.25f, 0.21f, 0.235f), GoblinSkin, 10, 6);
        b.Loft(6, GoblinSkin.Darkened(0.06f), [new(0.79f, 0.05f, 0.04f, 0f, -0.22f), new(0.84f, 0.045f, 0.05f, 0f, -0.255f), new(0.9f, 0.025f, 0.025f, 0f, -0.225f)]);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 黄色い目を引き立てる、暗いくま。
            b.Part = PartKind.Gloss;
            b.At(new Vector3(side * 0.105f, 0.892f, -0.205f), new Vector3(0f, side * -20f, side * 16f));
            b.Ellipsoid(Vector3.Zero, new Vector3(0.066f, 0.044f, 0.025f), Ink, 8, 5);
            b.AtOrigin();
            b.Part = PartKind.Skin;

            // 横へ伸びる尖った耳。
            Vector3[] root = [new(side * 0.22f, 0.93f, 0.02f), new(side * 0.21f, 0.86f, -0.035f), new(side * 0.21f, 0.8f, 0.02f), new(side * 0.2f, 0.86f, 0.06f)];
            var tip = new Vector3(side * 0.46f, 0.96f, 0.06f);
            for (var i = 0; i < 4; i++)
            {
                b.Triangle(root[i], root[(i + 1) % 4], tip, i < 2 ? GoblinSkin.Lerp(new Color("e39a7a"), 0.4f) : GoblinSkin);
            }

            // 前へ反り返る角。
            b.Part = PartKind.Gloss;
            var horn = new List<Vector3[]>();
            for (var i = 0; i < 5; i++)
            {
                var t = i / 4f;
                var center = new Vector3(side * (0.2f + (0.13f * Mathf.Sin(t * 1.9f))), 1.05f + (0.27f * t), -0.02f - (0.07f * t * t));
                horn.Add(CreateRing(center, 0.052f * (1f - (t * 0.93f)), 12));
            }

            b.Loft(horn, band => band == 0 ? Gold : new Color("f1e4c2"));

            b.At(new Vector3(side * 0.045f, 0.768f, -0.215f), new Vector3(-12f, 0f, 0f));
            b.Loft(4, Colors.White, [new(0f, 0.016f, 0.012f), new(0.05f, 0.002f, 0.002f)]);
            b.AtOrigin();
            b.Part = PartKind.Skin;
        }

        // 兜の鉢・縁・鼻当て。
        b.Loft(
            10, Iron,
            [
                new(0.945f, 0.265f, 0.255f, Color: Gold), new(0.985f, 0.285f, 0.275f), new(1.08f, 0.25f, 0.24f), new(1.165f, 0.155f, 0.15f), new(1.2f, 0.02f, 0.02f),
            ]);
        b.Box(new Vector3(0f, 0.945f, -0.26f), new Vector3(0.05f, 0.13f, 0.035f), Gold, 0.01f);
        b.Icosphere(new Vector3(0f, 1.215f, 0f), Vector3.One * 0.036f, Gold, 0);
        return b.Build();
    }

    /// <summary>キノコ兵は瞳のハイライト、ゴブリンは黄色い目そのもの。</summary>
    private static ArrayMesh BuildEyes(bool goblin)
    {
        var b = LowPolyMeshBuilder.CreateSoft(614, PartKind.Plain);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            if (goblin)
            {
                b.At(new Vector3(side * 0.105f, 0.89f, -0.213f), new Vector3(0f, side * -20f, side * 16f));
                b.Ellipsoid(Vector3.Zero, new Vector3(0.052f, 0.03f, 0.025f), Colors.White, 7, 4);
            }
            else
            {
                b.Ellipsoid(new Vector3((side * 0.1f) + 0.014f, 0.897f, -0.241f), new Vector3(0.014f, 0.018f, 0.008f), Colors.White, 6, 4);
            }
        }

        return b.Build();
    }

    private static ArrayMesh BuildHand(Color color, PartKind part)
    {
        var b = LowPolyMeshBuilder.CreateSoft(624, part);
        b.Icosphere(new Vector3(0f, -0.03f, 0f), Vector3.One * 0.074f, color, 1);
        return b.Build();
    }

    private static ArrayMesh BuildFoot(Color color, PartKind part)
    {
        var b = LowPolyMeshBuilder.CreateSoft(625, part);
        b.Loft(8, color, [new(0f, 0.085f, 0.13f, 0f, -0.035f), new(0.05f, 0.092f, 0.135f, 0f, -0.035f), new(0.105f, 0.066f, 0.075f, 0f, 0.005f)], 0.85f);
        return b.Build();
    }

    /// <summary>鋲を打った、先の太いこん棒。</summary>
    private static ArrayMesh BuildClub()
    {
        var b = LowPolyMeshBuilder.CreateSoft(630, PartKind.Wood, materials: Materials);
        var wood = new Color("a06d40");
        b.Loft(
            7, wood,
            [
                new(0.14f, 0.045f, 0.045f), new(0.1f, 0.036f, 0.036f, Color: Leather), new(-0.12f, 0.042f, 0.042f), new(-0.34f, 0.085f, 0.085f, Color: Iron),
                new(-0.39f, 0.095f, 0.095f), new(-0.6f, 0.13f, 0.13f), new(-0.7f, 0.1f, 0.1f), new(-0.73f, 0.03f, 0.03f),
            ]);
        for (var i = 0; i < 5; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Tau / 5f);
            b.Icosphere(new Vector3(sin * 0.125f, -0.55f, cos * 0.125f), Vector3.One * 0.034f, Iron, 0);
        }

        return b.Build();
    }

    /// <summary>刃こぼれした木剣。</summary>
    private static ArrayMesh BuildSword()
    {
        var b = LowPolyMeshBuilder.CreateSoft(631, PartKind.Wood, materials: Materials);
        var wood = new Color("d3a568");
        b.Loft(6, Leather, [new(0.12f, 0.03f, 0.03f), new(-0.09f, 0.034f, 0.034f)]);
        b.Icosphere(new Vector3(0f, 0.14f, 0f), Vector3.One * 0.042f, Gold, 0);
        b.Box(new Vector3(0f, -0.115f, 0f), new Vector3(0.27f, 0.055f, 0.08f), Leather.Darkened(0.2f), 0.014f);
        b.Loft(
            4, wood,
            [new(-0.13f, 0.085f, 0.03f), new(-0.4f, 0.1f, 0.03f, 0.008f), new(-0.6f, 0.095f, 0.028f), new(-0.73f, 0.012f, 0.01f)], 0.6f);
        b.Loft(4, Iron, [new(-0.36f, 0.104f, 0.04f), new(-0.41f, 0.104f, 0.04f)], 0.6f);
        return b.Build();
    }

    /// <summary>水平な輪。角や牙のように、曲がって細くなる部品に使う。</summary>
    public static Vector3[] CreateRing(Vector3 center, float radius, int sides) =>
        LowPolyMeshBuilder.CreateRing(sides, new Ring(center.Y, radius, radius, center.X, center.Z));
}
