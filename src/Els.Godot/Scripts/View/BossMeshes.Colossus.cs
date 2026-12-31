using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>エリアボス「エンシェント・ルインズ・コロッサス」のメッシュ。遺跡の石柱と石板を組み上げた守護巨神で、全高は約4.2m。</summary>
internal static partial class BossMeshes
{
    private const float ColossusHipY = 1.3f;
    private const float ColossusNeckY = 2.95f;
    private const float ColossusUpperArm = 0.82f;
    private const float ColossusLowerArm = 0.85f;
    private const float ColossusThigh = 0.52f;
    private const float ColossusShin = 0.52f;

    /// <summary>胸の結晶コアの中心。</summary>
    private static readonly Vector3 ColossusCore = new(0f, 2.16f, -0.93f);

    private static readonly Color RuinStone = new("a9a48f");
    private static readonly Color DarkRuin = new("747264");
    private static readonly Color PaleRuin = new("cfc8ae");
    private static readonly Color RuinTeal = new("4f8a86");

    public static EnemyBody CreateAreaBoss() => new()
    {
        HipY = ColossusHipY,
        NeckY = ColossusNeckY,
        Shoulder = new Vector3(1.1f, 2.62f, 0f),
        UpperArmLength = ColossusUpperArm,
        LowerArmLength = ColossusLowerArm,
        LegRoot = new Vector3(0.5f, 1.3f, 0f),
        ThighLength = ColossusThigh,
        ShinLength = ColossusShin,
        AnkleY = 0.32f,
        Foot = new Vector3(0.66f, 0f, 0f),
        LeftHand = new Vector3(-1.45f, 1.28f, -0.45f),
        SwingCenter = new Vector3(0.62f, 2.05f, -0.35f),
        SwingRadius = 1.02f,
        RestAngle = 118f,
        WeaponLength = 2.6f,
        MaxWeaponScale = 1.45f,
        Stride = 0.5f,
        StepRate = 1f,
        CenterY = 2f,
        LyingHeight = 0.9f,
        AuraSize = new Vector3(4.4f, 5.4f, 4f),
        ShadowSize = 3.6f,
        OutlineWidth = 0.075f,
        Telegraphs = true,
        CorePosition = ColossusCore,

        // 足場に胸を貫かれないよう、少し手前に立たせる。奥へずらすと、狙ってほしいコアが足場に隠れる。
        LaneOffset = -0.8f,
        Torso = BuildColossusTorso(),
        TorsoGlow = BuildColossusCore(),
        Head = BuildColossusHead(),
        Eyes = BuildColossusEyes(),
        UpperArm = BuildColossusUpperArm(),
        LowerArm = BuildColossusLowerArm(),
        Hand = BuildColossusFist(),
        Thigh = BuildColossusThigh(),
        Shin = BuildColossusShin(),
        FootMesh = BuildColossusFoot(),
        Weapon = BuildColossusPillar(),
        WeaponGlow = BuildColossusPillarRunes(),
        EyeColor = new Color("ffb63a"),
    };

    private static ArrayMesh BuildColossusTorso()
    {
        var b = new LowPolyMeshBuilder(740) { ValueJitter = 0.09f, Wobble = 0.02f };

        // 積み上げた石板の胴。角ばらせて、組み石の塊に見せる。
        b.Loft(
            8, DarkRuin,
            [
                new(1.02f, 0.62f, 0.5f), new(1.3f, 0.72f, 0.56f, Color: RuinStone), new(1.46f, 0.72f, 0.56f, Color: DarkRuin), new(1.52f, 0.64f, 0.5f, Color: RuinStone),
                new(1.76f, 0.8f, 0.62f, Color: DarkRuin), new(1.82f, 1f, 0.72f, Color: PaleRuin), new(2.5f, 1.16f, 0.8f, Color: RuinStone), new(2.82f, 0.98f, 0.66f, Color: DarkRuin),
                new(3f, 0.46f, 0.4f),
            ], 0.56f);

        // 核をはめ込んだ、八角の大きな石枠。
        b.Wobble = 0f;
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Pi / 4f);
            b.At(ColossusCore + new Vector3(sin * 0.5f, cos * 0.5f, 0.12f), new Vector3(0f, 0f, i * -45f));
            b.Box(Vector3.Zero, new Vector3(0.4f, 0.2f, 0.3f), i % 2 == 0 ? PaleRuin : Bronze, 0.05f);
        }

        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 胸の左右へ斜めに重なる石板と、肋骨のような帯。
            b.At(new Vector3(side * 0.82f, 2.42f, -0.68f), new Vector3(0f, side * -20f, side * 14f));
            b.Box(Vector3.Zero, new Vector3(0.5f, 0.5f, 0.24f), PaleRuin, 0.07f);
            b.At(new Vector3(side * 0.72f, 1.9f, -0.62f), new Vector3(0f, side * -20f, side * 20f));
            b.Box(Vector3.Zero, new Vector3(0.44f, 0.2f, 0.2f), DarkRuin, 0.05f);

            // 背中にそびえる、折れた遺跡の柱。
            b.At(new Vector3(side * 0.62f, 2.5f, 0.6f), new Vector3(10f, 0f, side * -13f));
            b.Loft(8, PaleRuin, [new(0f, 0.2f, 0.2f), new(1f, 0.18f, 0.18f, Color: DarkRuin), new(1.06f, 0.25f, 0.25f, Color: RuinStone), new(1.24f, 0.25f, 0.25f), new(1.36f, 0.12f, 0.16f, 0.04f)]);
        }

        // 腰から垂れる、紋様の色の抜けた古い布。
        ReadOnlySpan<Vector2> tabard = [new(-0.36f, 1.44f), new(0.36f, 1.44f), new(0.4f, 0.66f), new(0.2f, 0.5f), new(0.04f, 0.62f), new(-0.18f, 0.44f), new(-0.4f, 0.7f)];
        b.At(new Vector3(0f, 0f, -0.58f), new Vector3(3f, 0f, 0f));
        b.Plate(tabard, 0.05f, RuinTeal);
        b.AtOrigin();
        b.Box(new Vector3(0f, 1.4f, -0.6f), new Vector3(0.7f, 0.24f, 0.16f), Bronze, 0.05f);

        b.Wobble = 0.04f;
        b.Icosphere(new Vector3(-0.56f, 2.82f, 0.12f), new Vector3(0.56f, 0.16f, 0.46f), Moss, 1);
        b.Icosphere(new Vector3(0.6f, 2.78f, 0.16f), new Vector3(0.48f, 0.15f, 0.42f), Moss.Darkened(0.08f), 1);
        b.Icosphere(new Vector3(-0.98f, 2.1f, -0.44f), new Vector3(0.18f, 0.24f, 0.2f), Moss, 1);
        b.Icosphere(new Vector3(0.62f, 1.5f, -0.44f), new Vector3(0.22f, 0.12f, 0.16f), Moss, 1);
        return b.Build();
    }

    /// <summary>胸の中央の大きな結晶と、そこから石板の隙間を走る光の筋。</summary>
    private static ArrayMesh BuildColossusCore()
    {
        var b = new LowPolyMeshBuilder(741) { ValueJitter = 0.12f };
        b.Icosphere(ColossusCore, new Vector3(0.36f, 0.42f, 0.24f), Colors.White, 1);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.74f, 2.13f, -0.72f), new Vector3(0f, side * -20f, side * 14f));
            b.Box(Vector3.Zero, new Vector3(0.4f, 0.05f, 0.1f), Colors.White);
            b.At(new Vector3(side * 0.36f, 1.62f, -0.57f), new Vector3(0f, 0f, side * 34f));
            b.Box(Vector3.Zero, new Vector3(0.05f, 0.24f, 0.08f), Colors.White);
        }

        return b.Build();
    }

    private static ArrayMesh BuildColossusHead()
    {
        var b = new LowPolyMeshBuilder(742) { ValueJitter = 0.09f };

        // 胸へめり込むように据えた、四角い石像の頭。
        b.Loft(
            8, RuinStone,
            [
                new(2.86f, 0.3f, 0.3f, 0f, -0.3f), new(2.98f, 0.42f, 0.4f, 0f, -0.3f, DarkRuin), new(3.2f, 0.46f, 0.44f, 0f, -0.27f, PaleRuin),
                new(3.42f, 0.5f, 0.48f, 0f, -0.25f, Bronze), new(3.54f, 0.5f, 0.48f, 0f, -0.24f), new(3.66f, 0.36f, 0.36f, 0f, -0.2f),
            ], 0.5f);
        b.Box(new Vector3(0f, 3.25f, -0.7f), new Vector3(0.66f, 0.15f, 0.08f), new Color("1f1d1a"));
        b.Box(new Vector3(0f, 3.4f, -0.73f), new Vector3(0.8f, 0.12f, 0.16f), PaleRuin, 0.03f);
        b.Box(new Vector3(0f, 3.17f, -0.74f), new Vector3(0.12f, 0.3f, 0.12f), PaleRuin, 0.03f);
        b.Box(new Vector3(0f, 2.98f, -0.68f), new Vector3(0.46f, 0.1f, 0.12f), DarkRuin, 0.02f);

        // 遺跡の柱を並べた王冠。正面ほど高く、欠けたものも混ぜる。
        ReadOnlySpan<float> heights = [0.66f, 0.5f, 0.26f, 0.4f, 0.3f, 0.4f, 0.36f, 0.5f];
        for (var i = 0; i < heights.Length; i++)
        {
            b.At(new Vector3(0f, 3.52f, -0.22f), new Vector3(0f, i * 45f, 0f));
            b.Transform *= new Transform3D(new Basis(Vector3.Right, -0.1f), new Vector3(0f, 0f, -0.42f));
            var top = heights[i];
            b.Loft(
                6, PaleRuin,
                [new(0f, 0.09f, 0.09f), new(top - 0.1f, 0.08f, 0.08f, Color: Bronze), new(top - 0.07f, 0.12f, 0.12f, Color: PaleRuin), new(top, 0.12f, 0.12f)]);
        }

        b.AtOrigin();
        b.Wobble = 0.03f;
        b.Icosphere(new Vector3(0.24f, 3.62f, -0.02f), new Vector3(0.24f, 0.12f, 0.24f), Moss, 1);
        return b.Build();
    }

    private static ArrayMesh BuildColossusEyes()
    {
        var b = new LowPolyMeshBuilder(743);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.2f, 3.25f, -0.745f), new Vector3(0f, 0f, side * 10f));
            b.Ellipsoid(Vector3.Zero, new Vector3(0.12f, 0.055f, 0.03f), Colors.White, 7, 4);
        }

        return b.Build();
    }

    /// <summary>上腕と、屋根石のように張り出した巨大な肩当て。</summary>
    private static ArrayMesh BuildColossusUpperArm()
    {
        var b = new LowPolyMeshBuilder(744) { ValueJitter = 0.09f, Wobble = 0.02f };
        b.Loft(7, DarkRuin, [new(0f, 0.3f, 0.3f), new(-ColossusUpperArm, 0.25f, 0.25f), new(-ColossusUpperArm - 0.1f, 0.18f, 0.18f)]);
        b.Loft(
            8, RuinStone,
            [
                new(-0.46f, 0.46f, 0.5f, Color: DarkRuin), new(-0.3f, 0.58f, 0.62f, Color: Bronze), new(-0.2f, 0.6f, 0.64f, Color: PaleRuin), new(0.2f, 0.56f, 0.6f),
                new(0.36f, 0.66f, 0.7f, Color: PaleRuin), new(0.48f, 0.66f, 0.7f, Color: RuinStone), new(0.62f, 0.4f, 0.44f),
            ], 0.55f);
        b.Wobble = 0.04f;
        b.Icosphere(new Vector3(0f, 0.58f, 0.04f), new Vector3(0.5f, 0.14f, 0.5f), Moss, 1);
        return b.Build();
    }

    private static ArrayMesh BuildColossusLowerArm()
    {
        var b = new LowPolyMeshBuilder(745) { ValueJitter = 0.09f, Wobble = 0.02f };
        b.Loft(
            7, RuinStone,
            [
                new(0.1f, 0.2f, 0.2f), new(-0.05f, 0.32f, 0.32f, Color: PaleRuin), new(-0.44f, 0.4f, 0.4f, Color: Bronze), new(-0.56f, 0.42f, 0.42f, Color: RuinStone),
                new(-ColossusLowerArm, 0.34f, 0.34f),
            ], 0.6f);
        return b.Build();
    }

    private static ArrayMesh BuildColossusFist()
    {
        var b = new LowPolyMeshBuilder(746) { ValueJitter = 0.09f };
        b.Box(new Vector3(0f, -0.12f, 0f), new Vector3(0.62f, 0.54f, 0.62f), DarkRuin, 0.13f);
        for (var i = 0; i < 3; i++)
        {
            b.Box(new Vector3((i - 1) * 0.2f, -0.2f, -0.3f), new Vector3(0.18f, 0.34f, 0.16f), RuinStone, 0.04f);
        }

        return b.Build();
    }

    private static ArrayMesh BuildColossusThigh()
    {
        var b = new LowPolyMeshBuilder(747) { ValueJitter = 0.09f };
        b.Loft(7, DarkRuin, [new(0.2f, 0.28f, 0.28f), new(0f, 0.38f, 0.38f, Color: RuinStone), new(-ColossusThigh, 0.32f, 0.32f), new(-ColossusThigh - 0.1f, 0.22f, 0.22f)], 0.7f);
        return b.Build();
    }

    private static ArrayMesh BuildColossusShin()
    {
        var b = new LowPolyMeshBuilder(748) { ValueJitter = 0.09f };
        b.Loft(
            8, RuinStone,
            [new(0.12f, 0.26f, 0.26f), new(-0.04f, 0.4f, 0.4f, Color: PaleRuin), new(-0.24f, 0.4f, 0.4f, Color: Bronze), new(-0.31f, 0.4f, 0.4f), new(-ColossusShin, 0.37f, 0.37f)], 0.6f);
        b.Box(new Vector3(0f, -0.02f, -0.37f), new Vector3(0.4f, 0.32f, 0.16f), PaleRuin, 0.05f);
        return b.Build();
    }

    private static ArrayMesh BuildColossusFoot()
    {
        var b = new LowPolyMeshBuilder(749) { ValueJitter = 0.09f };
        b.Loft(8, DarkRuin, [new(0f, 0.46f, 0.58f, 0f, -0.1f), new(0.2f, 0.47f, 0.58f, 0f, -0.1f, RuinStone), new(0.4f, 0.36f, 0.38f)], 0.55f);
        b.Wobble = 0.03f;
        b.Icosphere(new Vector3(0.1f, 0.32f, -0.36f), new Vector3(0.24f, 0.09f, 0.2f), Moss, 1);
        return b.Build();
    }

    /// <summary>引き抜いた遺跡の柱を、そのまま棍棒にしたもの。先が折れて、柱頭だけが残る。</summary>
    private static ArrayMesh BuildColossusPillar()
    {
        var b = new LowPolyMeshBuilder(750) { ValueJitter = 0.09f, Wobble = 0.02f };
        b.Loft(8, DarkRuin, [new(0.6f, 0.12f, 0.12f), new(0.5f, 0.17f, 0.17f), new(0f, 0.15f, 0.15f), new(-0.42f, 0.17f, 0.17f)]);
        b.Loft(
            10, PaleRuin,
            [
                new(-2.6f, 0.2f, 0.24f, 0.06f, Color: DarkRuin), new(-2.46f, 0.4f, 0.4f, Color: RuinStone), new(-2.14f, 0.44f, 0.44f, Color: Bronze), new(-2.04f, 0.42f, 0.42f, Color: RuinStone),
                new(-1.96f, 0.28f, 0.28f, Color: PaleRuin), new(-0.6f, 0.25f, 0.25f, Color: Bronze), new(-0.5f, 0.31f, 0.31f, Color: RuinStone), new(-0.38f, 0.31f, 0.31f),
            ]);
        b.Wobble = 0.03f;
        b.Icosphere(new Vector3(0.12f, -1.1f, 0.1f), new Vector3(0.2f, 0.3f, 0.2f), Moss, 1);
        return b.Build();
    }

    private static ArrayMesh BuildColossusPillarRunes()
    {
        var b = new LowPolyMeshBuilder(751) { ValueJitter = 0f };
        for (var side = 0; side < 4; side++)
        {
            b.At(Vector3.Zero, new Vector3(0f, side * 90f, 0f));
            for (var i = 0; i < 3; i++)
            {
                var y = -0.85f - (i * 0.36f);
                b.Quad(new(0f, y, -0.285f), new(0.07f, y - 0.11f, -0.285f), new(0f, y - 0.22f, -0.285f), new(-0.07f, y - 0.11f, -0.285f), Colors.White);
            }
        }

        return b.Build();
    }
}
