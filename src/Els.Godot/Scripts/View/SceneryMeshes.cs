using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>森の古代遺跡ステージに置く小道具のメッシュ。原点は足元で、+Z が手前（カメラ側）。形はシードだけで決まる。</summary>
internal static class SceneryMeshes
{
    public static readonly Color Moss = new("86ad55");
    public static readonly Color DarkMoss = new("64904a");
    private static readonly Color Bark = new("8a6242");
    private static readonly Color Stone = new("b3b09c");
    private static readonly Color DarkStone = new("8f9284");
    private static readonly Color PaleStone = new("cbc5ab");
    private static readonly Color Cream = new("f3e8cd");

    private static readonly Color[] Leaves = [new("a9d17a"), new("8cc46f"), new("c3dc84"), new("7fbd85"), new("98cf9a")];

    /// <summary>多面体の樹冠を重ねた、丸っこい木。高さは約4m。</summary>
    public static ArrayMesh BuildTree(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.018f };
        var bend = Range(random, -0.25f, 0.25f);
        b.Loft(
            7, Bark,
            [
                new(-0.3f, 0.36f, 0.36f), new(0.12f, 0.25f, 0.25f), new(0.9f, 0.17f, 0.17f, bend * 0.4f), new(1.8f, 0.13f, 0.13f, bend), new(2.4f, 0.09f, 0.09f, bend * 1.3f),
            ]);
        b.Wobble = 0.1f;
        var leaf = Leaves[random.Next(Leaves.Length)];
        b.Icosphere(new Vector3(bend, 2.5f, 0f), new Vector3(1.25f, 0.95f, 1.15f), leaf, 1);
        b.Icosphere(new Vector3(bend - 0.7f, 2.15f, 0.25f), new Vector3(0.8f, 0.62f, 0.75f), leaf.Darkened(0.08f), 1);
        b.Icosphere(new Vector3(bend + 0.75f, 2.3f, 0.15f), new Vector3(0.78f, 0.62f, 0.75f), leaf.Darkened(0.05f), 1);
        b.Icosphere(new Vector3(bend + Range(random, -0.2f, 0.2f), 3.3f, 0f), new Vector3(0.85f, 0.75f, 0.8f), leaf.Lightened(0.12f), 1);
        return b.Build();
    }

    /// <summary>段々に重なる、とんがった木。高さは約5m。</summary>
    public static ArrayMesh BuildConifer(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.018f };
        b.Loft(6, Bark, [new(-0.3f, 0.26f, 0.26f), new(1.3f, 0.15f, 0.15f)]);
        b.Wobble = 0.06f;
        var leaf = new Color("79b687").Lerp(Leaves[random.Next(Leaves.Length)], 0.35f);
        for (var i = 0; i < 4; i++)
        {
            var y = 0.9f + (i * 0.95f);
            var radius = 1.25f - (i * 0.26f);
            b.Loft(9, leaf.Lightened(i * 0.05f), [new(y, radius * 0.3f, radius * 0.3f), new(y + 0.08f, radius, radius), new(y + 1.35f, 0.04f, 0.04f)]);
        }

        return b.Build();
    }

    public static ArrayMesh BuildBush(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.018f, Wobble = 0.05f };
        var leaf = Leaves[random.Next(Leaves.Length)];
        b.Icosphere(new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.45f, 0.5f), leaf, 1);
        b.Icosphere(new Vector3(-0.5f, 0.2f, 0.12f), new Vector3(0.4f, 0.32f, 0.38f), leaf.Darkened(0.07f), 1);
        b.Icosphere(new Vector3(0.5f, 0.22f, 0.08f), new Vector3(0.42f, 0.34f, 0.4f), leaf.Lightened(0.08f), 1);
        return b.Build();
    }

    /// <summary>苔むした石柱。</summary>
    /// <param name="height">柱の高さ(m)。</param>
    /// <param name="broken">上が斜めに折れているか。折れていなければ柱頭を載せる。</param>
    public static ArrayMesh BuildPillar(int seed, float height, bool broken)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f };
        b.Box(new Vector3(0f, 0.12f, 0f), new Vector3(1.05f, 0.5f, 1.05f), DarkStone, 0.05f);
        b.Box(new Vector3(0f, 0.44f, 0f), new Vector3(0.86f, 0.18f, 0.86f), Stone, 0.04f);

        // 輪切りの石を、少しずつずらして積む。
        var y = 0.53f;
        while (y < height)
        {
            var next = Mathf.Min(y + Range(random, 0.5f, 0.75f), height);
            var shift = new Vector2(Range(random, -0.025f, 0.025f), Range(random, -0.025f, 0.025f));
            var color = random.NextSingle() < 0.3f ? Stone.Lerp(Moss, 0.4f) : Stone.Lerp(PaleStone, random.NextSingle());
            var slant = broken && next >= height ? 0.14f : 0f;
            var bottom = LowPolyMeshBuilder.CreateRing(8, new Ring(y, 0.34f, 0.34f, shift.X, shift.Y));
            var lower = LowPolyMeshBuilder.CreateRing(8, new Ring(y + 0.04f, 0.37f, 0.37f, shift.X, shift.Y));
            var upper = LowPolyMeshBuilder.CreateRing(8, new Ring(next - 0.03f, 0.36f, 0.36f, shift.X, shift.Y));
            for (var i = 0; i < upper.Length; i++)
            {
                upper[i].Y += (upper[i].X * slant * 3f) + (slant * Range(random, -0.8f, 0.8f));
            }

            b.Loft([bottom, lower, upper], _ => color, capStart: true, capEnd: true);
            y = next;
        }

        if (!broken)
        {
            b.Loft(8, PaleStone, [new(height, 0.36f, 0.36f), new(height + 0.16f, 0.48f, 0.48f)]);
            b.Box(new Vector3(0f, height + 0.27f, 0f), new Vector3(1.05f, 0.24f, 1.05f), Stone, 0.04f);
            AddMossCap(b, new Vector3(0.05f, height + 0.39f, 0f), 0.5f);
        }

        AddMossCap(b, new Vector3(-0.3f, 0.52f, 0.3f), 0.28f);
        AddIvy(b, random, height);
        return b.Build();
    }

    /// <summary>崩れたアーチ。左右の柱の上に迫石が並び、途中で欠けている。幅は約4.4m。</summary>
    public static ArrayMesh BuildArch(int seed, float height)
    {
        const float half = 1.75f;
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f };
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var y = -0.2f; y < height - 0.05f; y += 0.62f)
            {
                var color = random.NextSingle() < 0.3f ? Stone.Lerp(Moss, 0.4f) : Stone.Lerp(PaleStone, random.NextSingle());
                b.Box(new Vector3((side * half) + Range(random, -0.03f, 0.03f), y + 0.31f, 0f), new Vector3(0.82f, 0.6f, 0.8f), color, 0.05f);
            }

            b.Box(new Vector3(side * half, height + 0.12f, 0f), new Vector3(1.02f, 0.22f, 0.96f), PaleStone, 0.04f);
        }

        const int count = 9;
        for (var i = 0; i < count; i++)
        {
            // 右上の2つは崩れ落ちている。
            if (i is 6 or 7)
            {
                continue;
            }

            var angle = Mathf.Pi * (1f - ((i + 0.5f) / count));
            var center = new Vector3(Mathf.Cos(angle) * half, height + 0.2f + (Mathf.Sin(angle) * half * 0.8f), 0f);
            b.At(center, new Vector3(0f, 0f, Mathf.RadToDeg(angle) - 90f + Range(random, -3f, 3f)));
            b.Box(Vector3.Zero, new Vector3(0.6f, 0.62f, 0.76f), Stone.Lerp(PaleStone, random.NextSingle()), 0.05f);
        }

        b.AtOrigin();
        AddMossCap(b, new Vector3(-0.5f, height + 1.86f, 0f), 0.5f);
        AddMossCap(b, new Vector3(-half, height + 0.26f, 0.2f), 0.42f);
        AddMossCap(b, new Vector3(half, height + 0.26f, 0.1f), 0.5f);
        b.At(new Vector3(0.6f, 0.2f, 0.7f), new Vector3(12f, 28f, 20f));
        b.Box(Vector3.Zero, new Vector3(0.7f, 0.55f, 0.65f), Stone, 0.06f);
        b.At(new Vector3(1.0f, 0.15f, 1.3f), new Vector3(-18f, 60f, 8f));
        b.Box(Vector3.Zero, new Vector3(0.55f, 0.45f, 0.5f), DarkStone, 0.06f);
        return b.Build();
    }

    /// <summary>崩れて転がった切り石の山。</summary>
    public static ArrayMesh BuildRubble(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f };
        for (var i = 0; i < 4; i++)
        {
            var size = Range(random, 0.3f, 0.6f);
            b.At(
                new Vector3(Range(random, -0.7f, 0.7f), size * 0.3f, Range(random, -0.4f, 0.4f)),
                new Vector3(Range(random, -20f, 20f), Range(random, 0f, 90f), Range(random, -20f, 20f)));
            b.Box(Vector3.Zero, new Vector3(size * 1.2f, size * 0.8f, size), i % 2 == 0 ? Stone : DarkStone, 0.05f);
        }

        b.AtOrigin();
        AddMossCap(b, new Vector3(0f, 0.28f, 0.1f), 0.32f);
        return b.Build();
    }

    /// <summary>苔をかぶった大岩。半径は約1m。</summary>
    public static ArrayMesh BuildBoulder(int seed)
    {
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f, Wobble = 0.13f };
        b.Icosphere(new Vector3(0f, 0.55f, 0f), new Vector3(1f, 0.95f, 0.9f), DarkStone.Lerp(new Color("a48f74"), 0.3f), 1);
        b.Icosphere(new Vector3(0f, 1.02f, 0f), new Vector3(0.82f, 0.52f, 0.74f), Moss, 1);
        return b.Build();
    }

    /// <summary>寄り添って生える、水玉のキノコ。いちばん大きいもので高さ約0.5m。</summary>
    public static ArrayMesh BuildMushrooms(int seed, Color cap)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed);
        for (var i = 0; i < 3; i++)
        {
            var size = 1f - (i * 0.28f);
            b.At(
                new Vector3((i == 1 ? -0.24f : i == 2 ? 0.22f : 0f), 0f, i * 0.07f),
                new Vector3(Range(random, -6f, 6f), Range(random, 0f, 90f), i == 1 ? 10f : i == 2 ? -12f : Range(random, -4f, 4f)));
            b.Loft(6, Cream, [new(-0.03f, 0.07f * size, 0.07f * size), new(0.3f * size, 0.05f * size, 0.05f * size)]);
            b.Loft(
                8, cap,
                [
                    new(0.27f * size, 0.09f * size, 0.09f * size, Color: Cream), new(0.27f * size, 0.22f * size, 0.22f * size),
                    new(0.37f * size, 0.19f * size, 0.19f * size), new(0.46f * size, 0.1f * size, 0.1f * size), new(0.49f * size, 0.02f * size, 0.02f * size),
                ]);
            for (var spot = 0; spot < 4; spot++)
            {
                var angle = (spot * Mathf.Pi * 0.5f) + 0.5f;
                b.Icosphere(
                    new Vector3(Mathf.Cos(angle) * 0.17f * size, 0.38f * size, Mathf.Sin(angle) * 0.17f * size), new Vector3(0.035f, 0.03f, 0.035f) * size, Colors.White, 0);
            }
        }

        return b.Build();
    }

    /// <summary>細長い葉の草むら。高さは約0.35m。</summary>
    public static ArrayMesh BuildGrass(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.12f, HueJitter = 0.02f };
        for (var i = 0; i < 11; i++)
        {
            var angle = Range(random, 0f, Mathf.Tau);
            var root = new Vector3(Range(random, -0.22f, 0.22f), -0.02f, Range(random, -0.1f, 0.1f));
            var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.028f;
            var tip = root + new Vector3(root.X * 0.7f, Range(random, 0.18f, 0.36f), Range(random, -0.08f, 0.08f));
            b.Triangle(root - side, root + side, tip, i % 3 == 0 ? new Color("b5d46c") : DarkMoss.Lightened(0.12f));
        }

        return b.Build();
    }

    /// <summary>六角柱の遺跡クリスタルの群れ。いちばん高い柱は1m。</summary>
    public static ArrayMesh BuildCrystals(int seed, Color color)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.16f, HueJitter = 0.02f };
        ReadOnlySpan<(float X, float Z, float Height, float Tilt)> shards =
            [(0f, 0f, 1f, 3f), (-0.2f, 0.06f, 0.66f, 20f), (0.21f, 0.04f, 0.74f, -18f), (0.07f, 0.2f, 0.4f, -8f), (-0.1f, -0.16f, 0.5f, 10f)];
        foreach (var (x, z, height, tilt) in shards)
        {
            b.At(new Vector3(x, -0.05f, z), new Vector3(Range(random, -6f, 6f), Range(random, 0f, 60f), tilt));
            AddCrystal(b, height, height * 0.15f, color);
        }

        return b.Build();
    }

    /// <summary>上端の尖った六角柱。</summary>
    public static void AddCrystal(LowPolyMeshBuilder b, float height, float radius, Color color) => b.Loft(
        6, color, [new(0f, radius * 0.75f, radius * 0.75f), new(height * 0.72f, radius, radius, Color: color.Lightened(0.35f)), new(height, radius * 0.08f, radius * 0.08f)]);

    /// <summary>ボスの祭壇。3段の円い石段。半径は約3m。</summary>
    public static ArrayMesh BuildAltar()
    {
        var b = new LowPolyMeshBuilder(901) { ValueJitter = 0.08f };
        for (var i = 0; i < 3; i++)
        {
            var radius = 3f - (i * 0.62f);
            var y = i * 0.32f;
            b.Loft(
                14, i == 1 ? Stone : PaleStone,
                [new(y - 0.3f, radius, radius), new(y + 0.26f, radius, radius), new(y + 0.32f, radius - 0.06f, radius - 0.06f)]);
        }

        for (var i = 0; i < 7; i++)
        {
            var angle = i * 0.9f;
            AddMossCap(b, new Vector3(Mathf.Cos(angle) * 2.5f, 0.33f, Mathf.Sin(angle) * 2.5f), 0.34f);
        }

        return b.Build();
    }

    private static void AddMossCap(LowPolyMeshBuilder b, Vector3 center, float radius)
    {
        var wobble = b.Wobble;
        b.Wobble = 0.03f;
        b.Icosphere(center, new Vector3(radius, radius * 0.24f, radius * 0.9f), Moss, 1);
        b.Wobble = wobble;
    }

    /// <summary>柱に絡みつくツタの葉。</summary>
    private static void AddIvy(LowPolyMeshBuilder b, Random random, float height)
    {
        for (var i = 0; i < 12; i++)
        {
            var t = i / 12f;
            var angle = 0.6f + (t * 3.4f);
            var center = new Vector3(Mathf.Cos(angle) * 0.38f, 0.5f + (t * height * 0.75f), Mathf.Sin(angle) * 0.38f);
            b.Icosphere(center, new Vector3(0.09f, 0.08f, 0.09f) * Range(random, 0.7f, 1.3f), DarkMoss, 0);
        }
    }

    private static float Range(Random random, float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
}
