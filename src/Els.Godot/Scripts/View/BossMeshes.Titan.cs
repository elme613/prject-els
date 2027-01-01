using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>X-8 の大型ボス「エンシェント・タイタンナイト」のメッシュ。黒曜石の鎧に金銅の飾りと燃える琥珀の紋様を持ち、全高は約2.8m（角を除く）。</summary>
internal static partial class BossMeshes
{
    private const float TitanHipY = 1f;
    private const float TitanNeckY = 2.12f;
    private const float TitanUpperArm = 0.55f;
    private const float TitanLowerArm = 0.55f;
    private const float TitanThigh = 0.42f;
    private const float TitanShin = 0.42f;

    private static readonly Color Obsidian = new("4a4658");
    private static readonly Color DarkObsidian = new("322f3e");
    private static readonly Color AshStone = new("77737f");
    private static readonly Color Gold = new("d9a03c");
    private static readonly Color DarkGold = new("a3702a");
    private static readonly Color TitanCloth = new("7c2f2c");

    public static EnemyBody CreateLargeBoss() => new()
    {
        HipY = TitanHipY,
        NeckY = TitanNeckY,
        Shoulder = new Vector3(0.78f, 1.84f, 0f),
        UpperArmLength = TitanUpperArm,
        LowerArmLength = TitanLowerArm,
        LegRoot = new Vector3(0.31f, 1f, 0f),
        ThighLength = TitanThigh,
        ShinLength = TitanShin,
        AnkleY = 0.22f,
        Foot = new Vector3(0.41f, 0f, 0f),
        LeftHand = new Vector3(-0.98f, 1f, -0.28f),
        SwingCenter = new Vector3(0.4f, 1.52f, -0.2f),
        SwingRadius = 0.66f,
        RestAngle = 114f,
        WeaponLength = 2.3f,
        MaxWeaponScale = 1.3f,
        Stride = 0.42f,
        StepRate = 1.55f,
        CenterY = 1.4f,
        LyingHeight = 0.6f,
        AuraSize = new Vector3(3.1f, 3.8f, 2.8f),
        ShadowSize = 2.5f,
        OutlineWidth = 0.055f,

        // 当たり判定と床の警告に体を一致させるため、奥へずらさない。
        LaneOffset = 0f,
        Telegraphs = true,
        Torso = BuildTitanTorso(),
        TorsoGlow = BuildTitanCore(),
        Head = BuildTitanHead(),
        Eyes = BuildTitanEyes(),
        UpperArm = BuildTitanUpperArm(),
        LowerArm = BuildTitanLowerArm(),
        Hand = BuildTitanFist(),
        Thigh = BuildTitanThigh(),
        Shin = BuildTitanShin(),
        FootMesh = BuildTitanFoot(),
        Weapon = BuildTitanSword(),
        WeaponGlow = BuildTitanRunes(),
        EyeColor = new Color("ff9d24"),
    };

    private static ArrayMesh BuildTitanTorso()
    {
        var b = new LowPolyMeshBuilder(720) { ValueJitter = 0.1f };

        // 太い腰と、肩へ向かって大きく張り出す黒曜石の胸板。
        b.Loft(
            8, DarkObsidian,
            [
                new(0.8f, 0.42f, 0.32f), new(1.02f, 0.49f, 0.37f, Color: Gold), new(1.13f, 0.5f, 0.38f), new(1.32f, 0.49f, 0.36f, Color: Obsidian),
                new(1.46f, 0.68f, 0.49f, Color: AshStone), new(1.78f, 0.82f, 0.57f, Color: Obsidian), new(2.02f, 0.68f, 0.47f, Color: Gold),
                new(2.08f, 0.6f, 0.42f, Color: DarkObsidian), new(2.18f, 0.34f, 0.28f),
            ], 0.7f);

        // 核を囲む金銅の枠と、胸の両側の飾り板。
        b.Loft(6, Gold, [new(1.4f, 0.08f, 0.08f, 0f, -0.52f), new(1.62f, 0.31f, 0.13f, 0f, -0.53f), new(1.92f, 0.13f, 0.09f, 0f, -0.48f)], 0.85f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.43f, 1.74f, -0.49f), new Vector3(-6f, side * -24f, side * 12f));
            b.Box(Vector3.Zero, new Vector3(0.34f, 0.3f, 0.09f), AshStone, 0.05f);
            b.Box(new Vector3(0f, -0.17f, -0.01f), new Vector3(0.38f, 0.06f, 0.11f), Gold, 0.02f);

            // 腰の左右を守る、段になった草摺。
            for (var i = 0; i < 3; i++)
            {
                b.At(new Vector3(side * (0.5f + (i * 0.035f)), 0.98f - (i * 0.17f), -0.02f), new Vector3(0f, 0f, side * (12f + (i * 5f))));
                b.Box(Vector3.Zero, new Vector3(0.1f, 0.2f, 0.52f - (i * 0.05f)), i % 2 == 0 ? Obsidian : AshStone, 0.03f);
            }
        }

        ReadOnlySpan<Vector2> tabard = [new(-0.24f, 1.1f), new(0.24f, 1.1f), new(0.28f, 0.52f), new(0.13f, 0.38f), new(0f, 0.47f), new(-0.14f, 0.34f), new(-0.28f, 0.54f)];
        b.At(new Vector3(0f, 0f, -0.39f), new Vector3(4f, 0f, 0f));
        b.Plate(tabard, 0.04f, TitanCloth);
        b.AtOrigin();
        b.Box(new Vector3(0f, 1.09f, -0.41f), new Vector3(0.36f, 0.25f, 0.09f), Gold, 0.05f);
        EnemyMeshes.AddCloak(b, TitanCloth.Darkened(0.12f), [(2.04f, 0.62f, 0.52f), (1.76f, 0.84f, 0.72f), (1.15f, 0.9f, 0.9f), (0.5f, 0.98f, 1.06f)], -0.2f);

        // 首の後ろに立つ、金の縁の高い襟。
        ReadOnlySpan<Vector2> collar = [new(-0.5f, 0f), new(0.5f, 0f), new(0.62f, 0.34f), new(0.3f, 0.24f), new(0f, 0.42f), new(-0.3f, 0.24f), new(-0.62f, 0.34f)];
        b.At(new Vector3(0f, 2f, 0.36f), new Vector3(-14f, 0f, 0f));
        b.Plate(collar, 0.07f, DarkGold);
        return b.Build();
    }

    /// <summary>胸の核と、そこから走る燃えるような紋様。</summary>
    private static ArrayMesh BuildTitanCore()
    {
        var b = new LowPolyMeshBuilder(721);
        b.Icosphere(new Vector3(0f, 1.66f, -0.655f), new Vector3(0.13f, 0.17f, 0.06f), Colors.White, 1);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.43f, 1.76f, -0.56f), new Vector3(-6f, side * -24f, side * 12f));
            b.Quad(new(0f, 0.09f, 0f), new(0.045f, 0f, 0f), new(0f, -0.09f, 0f), new(-0.045f, 0f, 0f), Colors.White);
            b.At(new Vector3(side * 0.24f, 1.27f, -0.36f), new Vector3(0f, side * -16f, side * -28f));
            b.Box(Vector3.Zero, new Vector3(0.035f, 0.22f, 0.05f), Colors.White);
        }

        return b.Build();
    }

    private static ArrayMesh BuildTitanHead()
    {
        var b = new LowPolyMeshBuilder(722) { ValueJitter = 0.1f };

        // 顎の尖った黒曜石の兜。
        b.Loft(
            8, Obsidian,
            [
                new(2.04f, 0.16f, 0.18f, 0f, -0.16f), new(2.16f, 0.29f, 0.3f, 0f, -0.15f, DarkObsidian), new(2.36f, 0.34f, 0.34f, 0f, -0.12f, AshStone),
                new(2.48f, 0.37f, 0.37f, 0f, -0.1f, Gold), new(2.56f, 0.36f, 0.36f, 0f, -0.09f), new(2.72f, 0.26f, 0.27f, 0f, -0.05f), new(2.82f, 0.04f, 0.04f, 0f, -0.03f),
            ], 0.82f);
        b.Box(new Vector3(0f, 2.35f, -0.44f), new Vector3(0.5f, 0.11f, 0.07f), new Color("15131a"));
        b.Loft(5, Gold, [new(2.06f, 0.035f, 0.03f, 0f, -0.5f), new(2.34f, 0.06f, 0.05f, 0f, -0.5f), new(2.52f, 0.03f, 0.03f, 0f, -0.47f)]);
        for (var i = -2; i <= 2; i++)
        {
            if (i != 0)
            {
                b.Box(new Vector3(i * 0.095f, 2.18f, -0.44f), new Vector3(0.045f, 0.15f, 0.05f), DarkGold);
            }
        }

        // 兜をぐるりと囲む王冠。正面の1本を最も高くする。
        for (var i = 0; i < 8; i++)
        {
            var angle = i * 45f;
            var height = i == 0 ? 0.42f : i % 2 == 0 ? 0.3f : 0.2f;
            b.At(new Vector3(0f, 2.5f, -0.09f), new Vector3(0f, angle, 0f));
            b.Transform *= new Transform3D(new Basis(Vector3.Right, -0.14f), new Vector3(0f, 0f, -0.35f));
            b.Loft(4, Gold, [new(0f, 0.085f, 0.04f), new(height * 0.45f, 0.06f, 0.035f), new(height, 0.006f, 0.006f)]);
        }

        b.AtOrigin();
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            AddHorn(b, side, new Vector3(0.33f, 2.5f, -0.06f), 0.52f, 0.66f, 0.13f, Gold, new Color("2b2733"));
        }

        return b.Build();
    }

    private static ArrayMesh BuildTitanEyes()
    {
        var b = new LowPolyMeshBuilder(723);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.145f, 2.355f, -0.485f), new Vector3(0f, 0f, side * 17f));
            b.Ellipsoid(Vector3.Zero, new Vector3(0.095f, 0.036f, 0.022f), Colors.White, 7, 4);
        }

        return b.Build();
    }

    /// <summary>上腕と、金の縁取りの上へ棘が3本そびえる二段の肩当て。</summary>
    private static ArrayMesh BuildTitanUpperArm()
    {
        var b = new LowPolyMeshBuilder(724) { ValueJitter = 0.1f };
        b.Loft(7, DarkObsidian, [new(0f, 0.2f, 0.2f), new(-TitanUpperArm, 0.17f, 0.17f), new(-TitanUpperArm - 0.08f, 0.12f, 0.12f)]);
        b.Loft(8, Obsidian, [new(-0.36f, 0.31f, 0.31f), new(-0.16f, 0.37f, 0.37f, Color: Gold), new(-0.1f, 0.36f, 0.36f), new(0.02f, 0.3f, 0.3f)], 0.8f);
        b.Loft(8, AshStone, [new(-0.1f, 0.42f, 0.42f, Color: Gold), new(-0.03f, 0.43f, 0.43f), new(0.17f, 0.37f, 0.37f, Color: Obsidian), new(0.32f, 0.17f, 0.17f)], 0.8f);
        for (var i = 0; i < 3; i++)
        {
            b.At(new Vector3(0f, 0.2f, 0f), new Vector3((i - 1) * 40f, 0f, 0f));
            b.Loft(5, i == 1 ? Gold : DarkGold, [new(0.05f, 0.095f, 0.095f), new(i == 1 ? 0.46f : 0.36f, 0.006f, 0.006f)]);
        }

        return b.Build();
    }

    private static ArrayMesh BuildTitanLowerArm()
    {
        var b = new LowPolyMeshBuilder(725) { ValueJitter = 0.1f };
        b.Loft(
            7, Obsidian,
            [
                new(0.07f, 0.14f, 0.14f), new(-0.03f, 0.2f, 0.2f, Color: AshStone), new(-0.27f, 0.245f, 0.245f, Color: Gold), new(-0.35f, 0.26f, 0.26f, Color: Obsidian),
                new(-TitanLowerArm, 0.21f, 0.21f),
            ], 0.82f);
        b.At(new Vector3(0f, 0f, 0.12f), new Vector3(118f, 0f, 0f));
        b.Loft(5, DarkGold, [new(0f, 0.08f, 0.08f), new(0.3f, 0.006f, 0.006f)]);
        return b.Build();
    }

    private static ArrayMesh BuildTitanFist()
    {
        var b = new LowPolyMeshBuilder(726) { ValueJitter = 0.1f };
        b.Box(new Vector3(0f, -0.07f, 0f), new Vector3(0.38f, 0.34f, 0.38f), DarkObsidian, 0.08f);
        for (var i = 0; i < 3; i++)
        {
            b.Box(new Vector3((i - 1) * 0.12f, -0.12f, -0.18f), new Vector3(0.105f, 0.21f, 0.1f), i == 1 ? AshStone : Obsidian, 0.03f);
        }

        return b.Build();
    }

    private static ArrayMesh BuildTitanThigh()
    {
        var b = new LowPolyMeshBuilder(727) { ValueJitter = 0.1f };
        b.Loft(7, DarkObsidian, [new(0.12f, 0.18f, 0.18f), new(0f, 0.25f, 0.25f, Color: Obsidian), new(-TitanThigh, 0.2f, 0.2f), new(-TitanThigh - 0.08f, 0.14f, 0.14f)]);
        return b.Build();
    }

    private static ArrayMesh BuildTitanShin()
    {
        var b = new LowPolyMeshBuilder(728) { ValueJitter = 0.1f };
        b.Loft(
            7, Obsidian,
            [new(0.08f, 0.16f, 0.16f), new(-0.03f, 0.235f, 0.235f, Color: AshStone), new(-0.17f, 0.25f, 0.25f, Color: Gold), new(-0.22f, 0.25f, 0.25f), new(-TitanShin, 0.22f, 0.22f)], 0.82f);
        b.Loft(5, Gold, [new(-0.12f, 0.12f, 0.08f, 0f, -0.22f), new(0.04f, 0.14f, 0.09f, 0f, -0.21f), new(0.24f, 0.01f, 0.01f, 0f, -0.25f)]);
        return b.Build();
    }

    private static ArrayMesh BuildTitanFoot()
    {
        var b = new LowPolyMeshBuilder(729) { ValueJitter = 0.1f };
        b.Loft(
            8, DarkObsidian,
            [new(0f, 0.29f, 0.41f, 0f, -0.09f), new(0.12f, 0.3f, 0.41f, 0f, -0.09f, Gold), new(0.17f, 0.29f, 0.38f, 0f, -0.08f, Obsidian), new(0.29f, 0.23f, 0.25f)], 0.7f);
        return b.Build();
    }

    /// <summary>戦槌のように先の太い、黒曜石の大剣。刃の縁を金で留める。</summary>
    private static ArrayMesh BuildTitanSword()
    {
        var b = new LowPolyMeshBuilder(730) { ValueJitter = 0.1f };
        b.Loft(6, new Color("5a3a2e"), [new(0.5f, 0.06f, 0.06f), new(0.06f, 0.07f, 0.07f), new(-0.28f, 0.065f, 0.065f)]);
        b.Icosphere(new Vector3(0f, 0.57f, 0f), Vector3.One * 0.13f, Gold, 1);
        b.Loft(4, Gold, [new(-0.42f, 0.2f, 0.12f), new(-0.32f, 0.56f, 0.14f), new(-0.22f, 0.2f, 0.12f)]);

        ReadOnlySpan<(float Y, float Left, float Right)> profile =
        [
            (-0.38f, 0.24f, 0.24f), (-0.74f, 0.27f, 0.27f), (-1.08f, 0.31f, 0.29f), (-1.34f, 0.34f, 0.36f), (-1.52f, 0.5f, 0.5f), (-1.92f, 0.47f, 0.49f), (-2.3f, 0.02f, 0.02f),
        ];
        for (var i = 0; i + 1 < profile.Length; i++)
        {
            var (y0, l0, r0) = profile[i];
            var (y1, l1, r1) = profile[i + 1];
            foreach (var z in (ReadOnlySpan<int>)[-1, 1])
            {
                Vector3 Core(float x, float y) => new(x * 0.62f, y, z * (Mathf.Abs(x) > 0.03f ? 0.1f : 0.01f));
                b.Quad(Core(-l0, y0), Core(r0, y0), Core(r1, y1), Core(-l1, y1), i == 3 ? Gold : Obsidian);
                b.Quad(Core(r0, y0), new(r0, y0, 0f), new(r1, y1, 0f), Core(r1, y1), AshStone);
                b.Quad(Core(-l0, y0), new(-l0, y0, 0f), new(-l1, y1, 0f), Core(-l1, y1), AshStone);
            }
        }

        return b.Build();
    }

    private static ArrayMesh BuildTitanRunes()
    {
        var b = new LowPolyMeshBuilder(731) { ValueJitter = 0f };
        foreach (var z in (ReadOnlySpan<float>)[-0.106f, 0.106f])
        {
            for (var i = 0; i < 3; i++)
            {
                var y = -0.55f - (i * 0.27f);
                b.Quad(new(0f, y, z), new(0.075f, y - 0.1f, z), new(0f, y - 0.2f, z), new(-0.075f, y - 0.1f, z), Colors.White);
            }

            // 太い刃先の、大きな紋様。
            b.Quad(new(0f, -1.54f, z), new(0.19f, -1.74f, z), new(0f, -1.98f, z), new(-0.19f, -1.74f, z), Colors.White);
        }

        return b.Build();
    }
}
