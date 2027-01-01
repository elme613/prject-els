using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>森の古代遺跡ステージに置く小道具のメッシュ。原点は足元で、+Z が手前（カメラ側）。形はシードだけで決まる。</summary>
internal static class SceneryMeshes
{
    public static readonly Color Moss = new("8f9c48");
    public static readonly Color DarkMoss = new("667d40");
    private static readonly Color Bark = new("a87850");
    private static readonly Color Stone = new("aa9d83");
    private static readonly Color DarkStone = new("998e77");
    private static readonly Color PaleStone = new("bbae90");
    private static readonly Color Cream = new("f3e8cd");

    /// <summary>葉の色の、日なたで黄みを帯びる側と、茂みの奥で沈む側。</summary>
    private static readonly Color SunLeaf = new("e6dc7c");
    private static readonly Color DeepLeaf = new("3f7350");

    private static readonly Color[] Leaves = [new("c9bf58"), new("94ab4e"), new("7da065"), new("6f9a58"), new("b0b650")];
    private static readonly Color[] BushLeaves = [new("9cae50"), new("679478"), new("7a9c4c"), new("6f9c84")];

    /// <summary>多面体の樹冠を重ねた、丸っこい木。高さは約4m。</summary>
    public static ArrayMesh BuildTree(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.014f };
        var bend = Range(random, -0.25f, 0.25f);
        b.Tint = TintTrunk;
        b.Surface = SurfaceKind.Bark;
        b.Loft(
            7, Bark,
            [
                new(-0.3f, 0.36f, 0.36f), new(0.12f, 0.25f, 0.25f), new(0.9f, 0.17f, 0.17f, bend * 0.4f), new(1.8f, 0.13f, 0.13f, bend), new(2.4f, 0.09f, 0.09f, bend * 1.3f),
            ]);
        b.Wobble = 0.1f;
        b.Surface = SurfaceKind.Leaf;
        var leaf = Leaves[random.Next(Leaves.Length)];
        AddFoliage(b, new Vector3(bend, 2.5f, 0f), new Vector3(1.25f, 0.95f, 1.15f), leaf, 1.5f, 4f);
        AddFoliage(b, new Vector3(bend - 0.7f, 2.15f, 0.25f), new Vector3(0.8f, 0.62f, 0.75f), leaf.Lerp(DeepLeaf, 0.1f), 1.5f, 4f);
        AddFoliage(b, new Vector3(bend + 0.75f, 2.3f, 0.15f), new Vector3(0.78f, 0.62f, 0.75f), leaf.Lerp(DeepLeaf, 0.06f), 1.5f, 4f);
        AddFoliage(b, new Vector3(bend + Range(random, -0.2f, 0.2f), 3.3f, 0f), new Vector3(0.85f, 0.75f, 0.8f), leaf, 1.5f, 4f);
        return b.Build();
    }

    /// <summary>段々に重なる、とんがった木。高さは約5m。</summary>
    public static ArrayMesh BuildConifer(int seed)
    {
        const int tiers = 4;
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.014f };
        b.Tint = TintTrunk;
        b.Surface = SurfaceKind.Bark;
        b.Loft(6, Bark, [new(-0.3f, 0.26f, 0.26f), new(1.3f, 0.15f, 0.15f)]);
        b.Wobble = 0.05f;
        b.Surface = SurfaceKind.Leaf;
        var leaf = new Color("668f5c").Lerp(Leaves[random.Next(Leaves.Length)], 0.22f);
        for (var i = 0; i < tiers; i++)
        {
            var y = 0.9f + (i * 0.95f);
            var radius = 1.25f - (i * 0.26f);
            var tierColor = leaf.Lerp(SunLeaf, i * 0.05f);

            // 上の段に隠れる付け根ほど深く、裾の張り出しほど明るくする。
            b.Tint = (point, color) =>
            {
                var t = Mathf.Clamp((point.Y - y) / 1.05f, 0f, 1f);
                return color.Lerp(DeepLeaf, i + 1 < tiers ? t * t * 0.6f : 0f).Lerp(SunLeaf, (1f - t) * 0.1f);
            };
            b.Loft(
                8, tierColor,
                [
                    new(y + 0.1f, radius * 0.3f, radius * 0.3f, Color: tierColor.Lerp(DeepLeaf, 0.55f)), new(y, radius * 0.97f, radius * 0.97f),
                    new(y + 0.09f, radius, radius), new(y + 0.72f, radius * 0.5f, radius * 0.5f), new(y + 1.4f, 0.03f, 0.03f),
                ]);
        }

        return b.Build();
    }

    public static ArrayMesh BuildBush(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, HueJitter = 0.014f, Wobble = 0.05f, Surface = SurfaceKind.Leaf };
        var leaf = BushLeaves[seed % BushLeaves.Length];
        AddFoliage(b, new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.45f, 0.5f), leaf, -0.1f, 0.85f);
        AddFoliage(b, new Vector3(-0.5f, 0.2f, 0.12f), new Vector3(0.4f, 0.32f, 0.38f), leaf.Lerp(DeepLeaf, 0.1f), -0.1f, 0.85f);
        AddFoliage(b, new Vector3(0.5f, 0.22f, 0.08f), new Vector3(0.42f, 0.34f, 0.4f), leaf, -0.1f, 0.85f);
        AddFoliage(b, new Vector3(Range(random, -0.2f, 0.25f), 0.16f, 0.42f), new Vector3(0.3f, 0.24f, 0.26f), leaf.Lerp(SunLeaf, 0.08f), -0.1f, 0.85f);
        return b.Build();
    }

    /// <summary>苔むした石柱。</summary>
    /// <param name="height">柱の高さ(m)。</param>
    /// <param name="broken">上が斜めに折れているか。折れていなければ柱頭を載せる。</param>
    public static ArrayMesh BuildPillar(int seed, float height, bool broken)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f };
        b.Tint = TintRuin;
        b.Wobble = 0.018f;
        AddBlock(b, new Vector3(0f, 0.12f, 0f), new Vector3(1.05f, 0.5f, 1.05f), DarkStone, 0.07f);
        AddBlock(b, new Vector3(0f, 0.44f, 0f), new Vector3(0.86f, 0.18f, 0.86f), Stone, 0.05f);

        // 輪切りの石を、少しずつずらして積む。
        var y = 0.53f;
        while (y < height)
        {
            var next = Mathf.Min(y + Range(random, 0.5f, 0.75f), height);
            var shift = new Vector2(Range(random, -0.025f, 0.025f), Range(random, -0.025f, 0.025f));
            var color = random.NextSingle() < 0.3f ? Stone.Lerp(Moss, 0.4f) : Stone.Lerp(PaleStone, random.NextSingle());
            var slant = broken && next >= height ? 0.14f : 0f;

            // 継ぎ目は深めに面取りして影を溜め、角をところどころ欠けさせる。
            Vector3[] Course(float ringY, float radius) => LowPolyMeshBuilder.CreateRing(8, new Ring(ringY, radius, radius, shift.X, shift.Y));
            Vector3[][] courses = [Course(y, 0.315f), Course(y + 0.05f, 0.37f), Course(next - 0.05f, 0.362f), Course(next - 0.005f, 0.31f)];
            for (var i = 0; i < courses[2].Length; i++)
            {
                var lift = (courses[2][i].X * slant * 3f) + (slant * Range(random, -0.8f, 0.8f));
                courses[2][i].Y += lift;
                courses[3][i].Y += lift;
            }

            for (var chip = random.Next(3); chip > 0; chip--)
            {
                var corner = random.Next(8);
                var top = random.NextSingle() < 0.6f;
                var chipped = courses[top ? 2 : 1];
                chipped[corner] = chipped[corner].Lerp(new Vector3(shift.X, chipped[corner].Y + (top ? -0.16f : 0.16f), shift.Y), Range(random, 0.12f, 0.24f));
            }

            b.Loft(courses, _ => color, capStart: true, capEnd: true);
            if (random.NextSingle() < 0.55f)
            {
                // 継ぎ目の段に根付いた苔のかたまり。
                var angle = Range(random, -1.2f, 1.2f);
                AddMossTuft(b, new Vector3(Mathf.Sin(angle) * 0.35f, y + 0.03f, Mathf.Cos(angle) * 0.35f), Range(random, 0.09f, 0.16f));
            }

            y = next;
        }

        if (!broken)
        {
            b.Loft(8, PaleStone, [new(height, 0.36f, 0.36f), new(height + 0.16f, 0.48f, 0.48f)]);
            AddBlock(b, new Vector3(0f, height + 0.27f, 0f), new Vector3(1.05f, 0.24f, 1.05f), Stone, 0.06f);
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
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f, Wobble = 0.022f, Tint = TintRuin };
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var y = -0.2f; y < height - 0.05f; y += 0.62f)
            {
                var color = random.NextSingle() < 0.3f ? Stone.Lerp(Moss, 0.4f) : Stone.Lerp(PaleStone, random.NextSingle());
                AddBlock(b, new Vector3((side * half) + Range(random, -0.03f, 0.03f), y + 0.31f, 0f), new Vector3(0.82f, 0.6f, 0.8f), color, 0.07f);
            }

            AddBlock(b, new Vector3(side * half, height + 0.12f, 0f), new Vector3(1.02f, 0.22f, 0.96f), PaleStone, 0.04f);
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
            AddBlock(b, Vector3.Zero, new Vector3(0.6f, 0.62f, 0.76f), Stone.Lerp(PaleStone, random.NextSingle()), 0.05f);
        }

        b.AtOrigin();
        AddMossCap(b, new Vector3(-0.5f, height + 1.86f, 0f), 0.5f);
        AddMossCap(b, new Vector3(-half, height + 0.26f, 0.2f), 0.42f);
        AddMossCap(b, new Vector3(half, height + 0.26f, 0.1f), 0.5f);
        b.At(new Vector3(0.6f, 0.2f, 0.7f), new Vector3(12f, 28f, 20f));
        AddBlock(b, Vector3.Zero, new Vector3(0.7f, 0.55f, 0.65f), Stone, 0.06f);
        b.At(new Vector3(1.0f, 0.15f, 1.3f), new Vector3(-18f, 60f, 8f));
        AddBlock(b, Vector3.Zero, new Vector3(0.55f, 0.45f, 0.5f), DarkStone, 0.06f);
        return b.Build();
    }

    /// <summary>切り石を互い違いに積んだ、上の方の崩れた石垣。長さは約3.2m、高さは1m前後。</summary>
    public static ArrayMesh BuildWall(int seed)
    {
        const float half = 1.6f;
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f, Wobble = 0.022f, Tint = TintRuin };
        for (var row = 0; row < 4; row++)
        {
            // 上の段ほど両端から崩れて短くなる。
            var from = -half + (row * Range(random, 0.1f, 0.5f));
            var to = half - (row * Range(random, 0.1f, 0.5f));
            for (var x = from + (row % 2 * 0.2f); x < to - 0.25f;)
            {
                var length = Mathf.Min(Range(random, 0.5f, 0.85f), to - x);
                var color = random.NextSingle() < 0.3f ? Stone.Lerp(Moss, 0.4f) : Stone.Lerp(row == 0 ? DarkStone : PaleStone, random.NextSingle());
                AddBlock(b, new Vector3(x + (length * 0.5f), 0.02f + (row * 0.3f), Range(random, -0.03f, 0.03f)), new Vector3(length - 0.02f, 0.31f, 0.52f), color, 0.05f);
                x += length;
            }
        }

        AddMossCap(b, new Vector3(Range(random, -0.5f, 0.5f), 1.08f, 0f), 0.34f);
        AddMossCap(b, new Vector3(-1.2f, 0.34f, 0.2f), 0.26f);
        return b.Build();
    }

    /// <summary>崩れて転がった切り石の山。</summary>
    public static ArrayMesh BuildRubble(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f, Wobble = 0.022f, Tint = TintRuin };
        for (var i = 0; i < 4; i++)
        {
            var size = Range(random, 0.3f, 0.6f);
            b.At(
                new Vector3(Range(random, -0.7f, 0.7f), size * 0.3f, Range(random, -0.4f, 0.4f)),
                new Vector3(Range(random, -20f, 20f), Range(random, 0f, 90f), Range(random, -20f, 20f)));
            AddBlock(b, Vector3.Zero, new Vector3(size * 1.2f, size * 0.8f, size), i % 2 == 0 ? Stone : DarkStone, 0.05f);
        }

        b.AtOrigin();
        AddMossCap(b, new Vector3(0f, 0.28f, 0.1f), 0.32f);
        return b.Build();
    }

    /// <summary>苔をかぶった大岩。半径は約1m。</summary>
    public static ArrayMesh BuildBoulder(int seed)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.08f, Wobble = 0.13f, Surface = SurfaceKind.Rock };
        var rock = DarkStone.Lerp(new Color("b99c78"), 0.4f);
        b.Tint = (point, color) => color.Lerp(new Color("8c7659"), Mathf.Clamp(0.4f - (point.Y * 0.45f), 0f, 0.4f));
        b.Icosphere(new Vector3(0f, 0.55f, 0f), new Vector3(1f, 0.95f, 0.9f), rock, 1);
        b.Wobble = 0.07f;
        b.Icosphere(new Vector3(0.72f, 0.1f, 0.52f), new Vector3(0.36f, 0.3f, 0.32f), rock.Lerp(PaleStone, 0.3f), 1);
        b.Icosphere(new Vector3(-0.66f, 0.06f, 0.62f), new Vector3(0.26f, 0.2f, 0.24f), rock, 1);

        // 苔は1枚の帽子ではなく、大小のこぶを重ねて、ふちが岩肌へ垂れるように盛る。
        b.Wobble = 0.06f;
        b.Surface = SurfaceKind.Moss;
        AddFoliage(b, new Vector3(0f, 1.1f, 0f), new Vector3(0.8f, 0.42f, 0.72f), Moss, 0.5f, 1.7f);
        for (var i = 0; i < 6; i++)
        {
            var angle = (i * Mathf.Tau / 6f) + Range(random, -0.3f, 0.3f);
            var size = Range(random, 0.28f, 0.44f);
            AddFoliage(
                b, new Vector3(Mathf.Cos(angle) * 0.68f, Range(random, 0.92f, 1.06f), Mathf.Sin(angle) * 0.6f), new Vector3(size, size * 0.62f, size * 0.9f), Moss.Lerp(DarkMoss, random.NextSingle() * 0.5f), 0.5f, 1.7f);
        }

        return b.Build();
    }

    /// <summary>寄り添って生える、水玉のキノコ。いちばん大きいもので高さ約0.5m。</summary>
    public static ArrayMesh BuildMushrooms(int seed, Color cap)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { Surface = SurfaceKind.Smooth, Tint = (point, color) => color.Lightened(Mathf.Clamp((point.Y - 0.25f) * 0.5f, 0f, 0.12f)) };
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
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.12f, HueJitter = 0.02f, Tint = TintBlade, Surface = SurfaceKind.Leaf };
        for (var i = 0; i < 11; i++)
        {
            var angle = Range(random, 0f, Mathf.Tau);
            var root = new Vector3(Range(random, -0.22f, 0.22f), -0.02f, Range(random, -0.1f, 0.1f));
            var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.028f;
            var tip = root + new Vector3(root.X * 0.7f, Range(random, 0.18f, 0.36f), Range(random, -0.08f, 0.08f));
            b.Triangle(root - side, root + side, tip, i % 3 == 0 ? new Color("c3cc62") : new Color("93ab4c"));
        }

        return b.Build();
    }

    /// <summary>六角柱の遺跡クリスタルの群れ。いちばん高い柱は1m。</summary>
    public static ArrayMesh BuildCrystals(int seed, Color color)
    {
        var random = new Random(seed);
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.16f, HueJitter = 0.02f, FaceUv = true };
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
        var b = new LowPolyMeshBuilder(901) { ValueJitter = 0.08f, Wobble = 0.02f };
        for (var i = 0; i < 3; i++)
        {
            var radius = 3f - (i * 0.62f);
            var y = i * 0.32f;
            b.Loft(
                14, i == 1 ? Stone : PaleStone,
                [new(y - 0.3f, radius, radius), new(y + 0.25f, radius, radius), new(y + 0.32f, radius - 0.08f, radius - 0.08f)]);
        }

        for (var i = 0; i < 7; i++)
        {
            var angle = i * 0.9f;
            AddMossCap(b, new Vector3(Mathf.Cos(angle) * 2.5f, 0.33f, Mathf.Sin(angle) * 2.5f), 0.34f);
        }

        return b.Build();
    }

    /// <summary>四隅と上下の縁を面取りした切り石・角材。</summary>
    public static void AddBlock(LowPolyMeshBuilder b, Vector3 center, Vector3 size, Color color, float bevel)
    {
        var half = size * 0.5f;
        var cut = Mathf.Min(bevel, Mathf.Min(half.X, Mathf.Min(half.Y, half.Z)) * 0.8f);
        Vector3[] Section(float y, float shrink)
        {
            var (x, z) = (half.X - shrink, half.Z - shrink);
            return
            [
                center + new Vector3(-x + cut, y, -z), center + new Vector3(x - cut, y, -z), center + new Vector3(x, y, -z + cut), center + new Vector3(x, y, z - cut),
                center + new Vector3(x - cut, y, z), center + new Vector3(-x + cut, y, z), center + new Vector3(-x, y, z - cut), center + new Vector3(-x, y, -z + cut),
            ];
        }

        b.Loft([Section(-half.Y, cut), Section(-half.Y + cut, 0f), Section(half.Y - cut, 0f), Section(half.Y, cut)], _ => color, capStart: true, capEnd: true);
    }

    /// <summary>葉や苔のひとかたまり。かたまりごとの上下と木全体の高さに合わせ、上は黄緑、下は柔らかな深緑へなじませる。</summary>
    private static void AddFoliage(LowPolyMeshBuilder b, Vector3 center, Vector3 radii, Color color, float bottom, float top, int subdivisions = 1)
    {
        var previous = b.Tint;
        b.Tint = (point, leaf) =>
        {
            var clump = Mathf.Clamp(((point.Y - center.Y) / radii.Y * 0.5f) + 0.5f, 0f, 1f);
            var height = Mathf.Clamp(Mathf.InverseLerp(bottom, top, point.Y), 0f, 1f);
            var light = (clump * 0.55f) + (height * 0.45f);
            return leaf.Lerp(DeepLeaf, (1f - light) * (1f - light) * 0.62f).Lerp(SunLeaf, light * light * 0.34f);
        };
        b.Icosphere(center, radii, color, subdivisions);
        b.Tint = previous;
    }

    /// <summary>石に盛り上がる苔。平たい本体のまわりに小さなこぶを寄せ、手前へ少し垂らす。</summary>
    private static void AddMossCap(LowPolyMeshBuilder b, Vector3 center, float radius)
    {
        var (wobble, surface) = (b.Wobble, b.Surface);
        b.Surface = SurfaceKind.Moss;
        b.Wobble = radius * 0.07f;
        AddFoliage(b, center, new Vector3(radius, radius * 0.24f, radius * 0.9f), Moss, center.Y - (radius * 0.4f), center.Y + (radius * 0.3f));
        for (var i = 0; i < 5; i++)
        {
            var angle = (i * 1.9f) + (center.X * 7f) + (center.Y * 3f);
            var size = radius * (0.3f + (0.07f * (i % 3)));
            var lobe = center + new Vector3(Mathf.Cos(angle) * radius * 0.72f, -radius * 0.05f, Mathf.Sin(angle) * radius * 0.66f);
            AddFoliage(b, lobe, new Vector3(size, size * 0.62f, size), Moss.Lerp(DarkMoss, i % 2 * 0.35f), center.Y - (radius * 0.4f), center.Y + (radius * 0.3f), subdivisions: 0);
        }

        (b.Wobble, b.Surface) = (wobble, surface);
    }

    /// <summary>石の継ぎ目や角に付く、小さな苔のこぶ。</summary>
    private static void AddMossTuft(LowPolyMeshBuilder b, Vector3 center, float radius)
    {
        var (wobble, surface) = (b.Wobble, b.Surface);
        b.Surface = SurfaceKind.Moss;
        b.Wobble = radius * 0.1f;
        AddFoliage(b, center, new Vector3(radius, radius * 0.5f, radius * 0.7f), Moss, center.Y - radius, center.Y + (radius * 0.5f), subdivisions: 0);
        AddFoliage(b, center + new Vector3(radius * 0.7f, -radius * 0.25f, 0f), new Vector3(radius * 0.6f, radius * 0.55f, radius * 0.5f), DarkMoss, center.Y - radius, center.Y + (radius * 0.5f), subdivisions: 0);
        (b.Wobble, b.Surface) = (wobble, surface);
    }

    /// <summary>幹は地面から照り返しを受ける根元を明るめの苔色へ、葉に隠れる上の方をわずかに深くする。</summary>
    private static Color TintTrunk(Vector3 point, Color color) =>
        color.Lerp(DarkMoss, Mathf.Clamp(0.35f - (point.Y * 0.7f), 0f, 0.35f)).Lerp(new Color("7a5a44"), Mathf.Clamp((point.Y - 1f) * 0.3f, 0f, 0.35f));

    /// <summary>遺跡の石は、地面に近いほど湿った苔の色を帯びる。</summary>
    private static Color TintRuin(Vector3 point, Color color) => color.Lerp(DarkMoss, Mathf.Clamp(0.3f - (point.Y * 0.38f), 0f, 0.3f));

    /// <summary>草の葉は根元を深く、先を明るくする。</summary>
    public static Color TintBlade(Vector3 point, Color color) => color.Lerp(DeepLeaf, Mathf.Clamp(0.4f - (point.Y * 2.2f), 0f, 0.4f));

    /// <summary>柱に絡みつくツタの葉。</summary>
    private static void AddIvy(LowPolyMeshBuilder b, Random random, float height)
    {
        b.Surface = SurfaceKind.Leaf;
        for (var i = 0; i < 12; i++)
        {
            var t = i / 12f;
            var angle = 0.6f + (t * 3.4f);
            var center = new Vector3(Mathf.Cos(angle) * 0.38f, 0.5f + (t * height * 0.75f), Mathf.Sin(angle) * 0.38f);
            b.Icosphere(center, new Vector3(0.09f, 0.08f, 0.09f) * Range(random, 0.7f, 1.3f), i % 3 == 0 ? Moss : DarkMoss, 0);
        }
    }

    private static float Range(Random random, float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
}
