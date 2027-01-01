using System;
using System.Threading.Tasks;
using Godot;

namespace Els.Game.View;

/// <summary><see cref="SurfaceTextures"/> が作る凹凸の模様。値がそのままテクスチャ配列の層になる。</summary>
internal enum SurfacePattern
{
    Stone,
    Wood,
    Bark,
    Soil,
    Leaf,
    Moss,
}

/// <summary>
/// 背景の材質の、継ぎ目なく並べられる凹凸テクスチャを計算で作る。画像ファイルは使わない。
/// 1層が1つの模様で、RG に法線の傾き、B に高さ、A にラフネスのむら（0 = 磨かれた所、1 = 粗い所）を入れる。
/// </summary>
internal static class SurfaceTextures
{
    private const int Size = 512;

    private static Texture2DArray? _shared;

    /// <summary>高さ（おおむね 0〜1）と、ラフネスのむら（0〜1）。</summary>
    private delegate (float Height, float Rough) Sampler(float u, float v);

    /// <summary>全ステージで共有するテクスチャ。最初の1回だけ作る。</summary>
    public static Texture2DArray Shared => _shared ??= Create();

    private static Texture2DArray Create()
    {
        // 高さの差を傾きへ直す倍率は、模様の細かさに合わせて層ごとに変える。
        ReadOnlySpan<(Sampler Sample, float Slope)> layers = [(SampleStone, 20f), (SampleWood, 12f), (SampleBark, 13f), (SampleSoil, 15f), (CreateLeaves(), 9f), (SampleMoss, 10f)];
        var images = new Godot.Collections.Array<Image>();
        foreach (var (sample, slope) in layers)
        {
            images.Add(Bake(sample, slope));
        }

        var texture = new Texture2DArray();
        texture.CreateFromImages(images);
        return texture;
    }

    private static Image Bake(Sampler sample, float slope)
    {
        var heights = new float[Size * Size];
        var roughs = new float[Size * Size];
        Parallel.For(0, Size, y =>
        {
            for (var x = 0; x < Size; x++)
            {
                (heights[(y * Size) + x], roughs[(y * Size) + x]) = sample((x + 0.5f) / Size, (y + 0.5f) / Size);
            }
        });

        var pixels = new byte[Size * Size * 4];
        Parallel.For(0, Size, y =>
        {
            var (above, below) = (((y + Size - 1) % Size) * Size, ((y + 1) % Size) * Size);
            for (var x = 0; x < Size; x++)
            {
                var (left, right) = ((x + Size - 1) % Size, (x + 1) % Size);
                var row = y * Size;
                var normal = new Vector3((heights[row + left] - heights[row + right]) * slope, (heights[above + x] - heights[below + x]) * slope, 1f).Normalized();
                var at = (row + x) * 4;
                pixels[at] = ToByte((normal.X * 0.5f) + 0.5f);
                pixels[at + 1] = ToByte((normal.Y * 0.5f) + 0.5f);
                pixels[at + 2] = ToByte(heights[row + x]);
                pixels[at + 3] = ToByte(roughs[row + x]);
            }
        });

        // 縮小した法線は互いに打ち消し合って平らになるので、遠くでちらつかない。
        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    private static byte ToByte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);

    /// <summary>風化した切り石。ゆるい起伏に、砂のようなざらつき・欠けた穴・細いひびを重ねる。</summary>
    private static (float Height, float Rough) SampleStone(float u, float v)
    {
        var broad = Fbm(u, v, 4, 3, 11);
        var grain = Fbm(u, v, 40, 3, 12);
        var height = 0.6f + (broad * 0.42f) + (grain * 0.055f);

        // 大小の欠け。セルごとの乱数で一部の場所にだけ開け、丸い穴が並ばないよう輪郭を歪ませる。
        var (chipU, chipV) = (Fbm(u, v, 30, 2, 34) * 0.016f, Fbm(u, v, 30, 2, 35) * 0.016f);
        foreach (var (cells, depth, seed) in (ReadOnlySpan<(int, float, int)>)[(9, 0.13f, 21), (27, 0.09f, 22)])
        {
            var (near, _, id) = Worley(u + chipU, v + chipV, cells, cells, seed);
            var radius = 0.16f + (id * 0.3f);
            height -= id > 0.68f ? depth * (1f - Mathf.SmoothStep(radius * 0.35f, radius, near)) : 0f;
        }

        var (warpU, warpV) = (Fbm(u, v, 7, 2, 31) * 0.05f, Fbm(u, v, 7, 2, 32) * 0.05f);
        var (first, second, _) = Worley(u + warpU, v + warpV, 3, 3, 23);
        var crack = (1f - Mathf.SmoothStep(0.004f, 0.045f, second - first)) * Mathf.SmoothStep(-0.05f, 0.25f, Fbm(u, v, 3, 2, 33));
        height -= crack * 0.15f;
        return (height, 0.5f + ((0.6f - height) * 1.1f) + (grain * 0.35f));
    }

    /// <summary>製材した板。V の向きに流れる年輪の筋に、節と細かな繊維を入れる。</summary>
    private static (float Height, float Rough) SampleWood(float u, float v)
    {
        // 節の周りでは、木目が膨らんで避ける。
        var bulge = 0f;
        var knot = 0f;
        foreach (var (x, y, size) in (ReadOnlySpan<(float, float, float)>)[(0.27f, 0.31f, 0.05f), (0.74f, 0.78f, 0.036f)])
        {
            var (dx, dy) = (Wrap(u - x), Wrap(v - y) * 0.55f);
            var distance = Mathf.Sqrt((dx * dx) + (dy * dy));
            bulge += Mathf.Sign(dx) * size * 0.8f * Mathf.Exp(-distance * distance / (size * size * 3f)) * Mathf.Min(Mathf.Abs(dx) / size, 1f);
            knot = Mathf.Max(knot, 1f - Mathf.SmoothStep(size * 0.25f, size * 0.62f, distance));
        }

        var warp = Perlin(u, v, 3, 1, 41) * 0.9f + (Perlin(u, v, 7, 3, 42) * 0.28f);
        var phase = ((u - bulge) * 6f) + warp;
        var ring = phase - Mathf.Floor(phase);

        // 年輪の1本ごとに、なだらかに盛り上がって急に落ちる。
        var band = Mathf.SmoothStep(0f, 0.72f, ring) * (1f - Mathf.SmoothStep(0.8f, 1f, ring));
        var fiber = Perlin(u, v, 90, 5, 43) + (Perlin(u, v, 180, 9, 44) * 0.6f);
        var split = Mathf.SmoothStep(0.42f, 0.6f, Perlin(u, v, 36, 2, 45));
        var height = 0.38f + (band * 0.24f) + (fiber * 0.12f) - (split * 0.28f) - (knot * 0.24f);
        return (height, 0.72f - (band * 0.5f) + (fiber * 0.3f) + (split * 0.3f));
    }

    /// <summary>縦に裂けた樹皮。</summary>
    private static (float Height, float Rough) SampleBark(float u, float v)
    {
        var warpU = Fbm(u, v, 5, 3, 51) * 0.075f;
        var warpV = Fbm(u, v, 5, 2, 52) * 0.06f;
        var (first, second, id) = Worley(u + warpU, v + warpV, 9, 3, 53);
        var plate = Mathf.SmoothStep(0.02f, 0.3f, second - first);
        var ridge = Perlin(u + warpU, v, 34, 5, 54);
        var height = 0.16f + (plate * (0.44f + (id * 0.16f))) + (ridge * 0.2f * plate) + (Fbm(u, v, 24, 3, 55) * 0.14f);
        return (height, 1f - (plate * 0.7f) + (ridge * 0.3f));
    }

    /// <summary>粗い土。固まりの起伏に、大小の小石を埋める。</summary>
    private static (float Height, float Rough) SampleSoil(float u, float v)
    {
        var height = 0.36f + (Fbm(u, v, 5, 4, 61) * 0.5f) + (Fbm(u, v, 48, 2, 62) * 0.06f);
        var pebble = 0f;
        var (warpU, warpV) = (Fbm(u, v, 26, 2, 66) * 0.018f, Fbm(u, v, 26, 2, 67) * 0.018f);
        foreach (var (cells, rise, seed) in (ReadOnlySpan<(int, float, int)>)[(8, 0.22f, 63), (19, 0.14f, 64), (37, 0.08f, 65)])
        {
            var (near, _, id) = Worley(u + warpU, v + warpV, cells, cells, seed);
            var radius = 0.2f + (id * 0.2f);
            if (id > 0.66f && near < radius)
            {
                // 上を平たくならして、水玉ではなく、角の取れた石に見せる。
                var dome = Mathf.Min(Mathf.Sqrt(1f - (near * near / (radius * radius))) * 1.25f, 1f);
                height += dome * rise;
                pebble = Mathf.Max(pebble, Mathf.Min(dome * 2f, 1f));
            }
        }

        return (height, 0.85f - (pebble * 0.7f) + ((0.4f - height) * 0.4f));
    }

    /// <summary>細かな粒が寄り集まった苔。</summary>
    private static (float Height, float Rough) SampleMoss(float u, float v)
    {
        var clump = Fbm(u, v, 6, 3, 71);
        var (coarse, _, a) = Worley(u, v, 22, 22, 72);
        var (fine, _, b) = Worley(u, v, 47, 47, 73);
        var height = 0.28f + (clump * 0.4f) + ((1f - Mathf.Min(coarse, 1f)) * (0.24f + (a * 0.14f))) + ((1f - Mathf.Min(fine, 1f)) * (0.14f + (b * 0.1f)));
        return (height, 1.1f - height);
    }

    /// <summary>重なり合う木の葉。1枚ごとに向きと高さが違い、中央に葉脈が通る。</summary>
    private static Sampler CreateLeaves()
    {
        const int cells = 13;
        const int perCell = 2;
        var leaves = new (Vector2 Center, Vector2 Axis, float Rank)[cells * cells * perCell];
        for (var i = 0; i < leaves.Length; i++)
        {
            var cell = i / perCell;
            var center = new Vector2(cell % cells + Random(i, 0, 81), (cell / cells) + Random(i, 1, 81));
            leaves[i] = (center, Vector2.FromAngle(Random(i, 2, 81) * Mathf.Tau), Random(i, 3, 81));
        }

        return (u, v) =>
        {
            var point = new Vector2(u, v) * cells;
            var (cellX, cellY) = (Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Y));
            var height = 0.05f;
            var rough = 1f;
            for (var y = cellY - 1; y <= cellY + 1; y++)
            {
                for (var x = cellX - 1; x <= cellX + 1; x++)
                {
                    var index = ((Mathf.PosMod(y, cells) * cells) + Mathf.PosMod(x, cells)) * perCell;
                    for (var i = index; i < index + perCell; i++)
                    {
                        // 端をまたぐ葉は、隣のタイルの分だけずらして比べる。
                        var (center, axis, rank) = leaves[i];
                        var offset = point - center - new Vector2(x - Mathf.PosMod(x, cells), y - Mathf.PosMod(y, cells));
                        var along = offset.Dot(axis) / 0.95f;
                        var across = Mathf.Abs(offset.Cross(axis)) / (0.52f * Mathf.Max(1f - (along * 0.35f), 0.1f));
                        var inside = 1f - (along * along) - (across * across);
                        if (inside <= 0f)
                        {
                            continue;
                        }

                        var leaf = 0.12f + (rank * 0.5f) + (Mathf.Sqrt(inside) * 0.24f) + (along * 0.08f) - ((1f - Mathf.SmoothStep(0f, 0.16f, across)) * 0.05f);
                        if (leaf > height)
                        {
                            (height, rough) = (leaf, 0.75f - (rank * 0.55f));
                        }
                    }
                }
            }

            return (height, rough);
        };
    }

    /// <summary>端どうしのつながる、<paramref name="octaves"/> 段重ねのノイズ（おおむね ±0.7）。</summary>
    private static float Fbm(float u, float v, int frequency, int octaves, int seed)
    {
        var (sum, amplitude) = (0f, 1f);
        for (var i = 0; i < octaves; i++)
        {
            sum += Perlin(u, v, frequency << i, frequency << i, seed + (i * 101)) * amplitude;
            amplitude *= 0.5f;
        }

        return sum;
    }

    /// <summary>縦横の細かさを別々に選べる、端どうしのつながる勾配ノイズ（およそ ±0.7）。</summary>
    private static float Perlin(float u, float v, int cellsU, int cellsV, int seed)
    {
        var (x, y) = (u * cellsU, v * cellsV);
        var (x0, y0) = (Mathf.FloorToInt(x), Mathf.FloorToInt(y));
        var (fx, fy) = (x - x0, y - y0);
        var (wx, wy) = (Fade(fx), Fade(fy));
        return Mathf.Lerp(
            Mathf.Lerp(Corner(0, 0), Corner(1, 0), wx),
            Mathf.Lerp(Corner(0, 1), Corner(1, 1), wx), wy);

        float Corner(int dx, int dy)
        {
            var (sin, cos) = MathF.SinCos(Random(Mathf.PosMod(x0 + dx, cellsU), Mathf.PosMod(y0 + dy, cellsV), seed) * Mathf.Tau);
            return (cos * (fx - dx)) + (sin * (fy - dy));
        }

        static float Fade(float t) => t * t * t * ((t * ((t * 6f) - 15f)) + 10f);
    }

    /// <summary>端どうしのつながるセル模様。いちばん近い点と2番目に近い点までの距離（セル単位）と、近い点の乱数（0〜1）。</summary>
    private static (float First, float Second, float Id) Worley(float u, float v, int cellsU, int cellsV, int seed)
    {
        var (x, y) = (u * cellsU, v * cellsV);
        var (x0, y0) = (Mathf.FloorToInt(x), Mathf.FloorToInt(y));
        var (first, second, id) = (9f, 9f, 0f);
        for (var cy = y0 - 1; cy <= y0 + 1; cy++)
        {
            for (var cx = x0 - 1; cx <= x0 + 1; cx++)
            {
                var (wrappedX, wrappedY) = (Mathf.PosMod(cx, cellsU), Mathf.PosMod(cy, cellsV));
                var dx = cx + Random(wrappedX, wrappedY, seed) - x;
                var dy = cy + Random(wrappedX, wrappedY, seed + 7) - y;
                var distance = (dx * dx) + (dy * dy);
                if (distance < first)
                {
                    (first, second, id) = (distance, first, Random(wrappedX, wrappedY, seed + 13));
                }
                else if (distance < second)
                {
                    second = distance;
                }
            }
        }

        return (Mathf.Sqrt(first), Mathf.Sqrt(second), id);
    }

    /// <summary>端をまたいだときの最短の差（±0.5）。</summary>
    private static float Wrap(float difference) => difference - Mathf.Round(difference);

    private static float Random(int x, int y, int seed)
    {
        var h = unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (seed * 83492791)));
        h = unchecked((h ^ (h >> 16)) * 0x7FEB352Du);
        h = unchecked((h ^ (h >> 15)) * 0x846CA68Bu);
        return ((h ^ (h >> 16)) & 0xFFFFFFu) / (float)0x1000000;
    }
}
