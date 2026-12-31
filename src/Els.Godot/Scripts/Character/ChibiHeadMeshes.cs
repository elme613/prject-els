using System;
using Godot;

namespace Els.Game.Character;

/// <summary>頭・髪・帽子のメッシュ。原点は頭の中心、-Z が正面。髪と帽子は、頭の表面を少し膨らませた面に沿わせて作る。</summary>
internal static class ChibiHeadMeshes
{
    /// <summary>顔テクスチャが覆う幅と高さ(m)。高さを少し縮めて、大きな目と口を平たいあごの上に収める。</summary>
    private const float FaceWidth = 0.45f;
    private const float FaceHeight = 0.42f;

    /// <summary>顔の絵の中心の高さ。</summary>
    private const float FaceLift = -0.004f;

    /// <summary>顔の絵を頭の丸みに巻き付ける割合（0で正面からの平面投影）と、その半径。</summary>
    private const float FaceWrap = 0.3f;
    private const float FaceWrapRadius = 0.175f;

    /// <summary>左右に揺れる髪の付け根（右側）。深くかぶった帽子の縁の下に出す。</summary>
    private static readonly Vector3 TailRoot = new(0.205f, -0.036f, 0.045f);

    private static readonly Color Cream = new("fdf6e8");
    private static readonly Color DarkBrown = new("5a4238");

    /// <summary>頭の水平断面。<paramref name="Front"/> と <paramref name="Back"/> は中心から正面・後ろまでの距離。</summary>
    private readonly record struct Section(float Y, float Width, float Front, float Back);

    /// <summary>ほぼ垂直な前面と頬から、角丸で折れて平たいあご底につながる輪郭。</summary>
    private static readonly Section[] HeadProfile =
    [
        new(-0.153f, 0.002f, 0.002f, 0.002f), new(-0.152f, 0.068f, 0.124f, 0.064f), new(-0.144f, 0.105f, 0.149f, 0.09f), new(-0.127f, 0.142f, 0.162f, 0.118f),
        new(-0.096f, 0.175f, 0.167f, 0.144f), new(-0.048f, 0.194f, 0.168f, 0.168f), new(0.005f, 0.198f, 0.168f, 0.178f), new(0.055f, 0.194f, 0.167f, 0.178f),
        new(0.1f, 0.178f, 0.156f, 0.166f), new(0.15f, 0.128f, 0.116f, 0.122f), new(0.176f, 0.05f, 0.046f, 0.05f),
    ];

    /// <summary>断面の角ばり（スーパー楕円の指数。2で楕円）。前面は大きくして平らに潰す。</summary>
    private const float FrontPower = 3f;
    private const float BackPower = 2.3f;

    /// <summary>後頭部を縦に割る角度。0 が正面で、+ が体の右(+X)。残りの正面の範囲だけに顔を貼る。</summary>
    private static readonly float[] BackAzimuths = [100f, 130f, 160f, 200f, 230f, 260f];

    private const float FaceEdge = 100f;
    private const int FaceSides = 20;
    private const int FaceBands = 26;

    /// <summary>頭の表面の点。</summary>
    /// <param name="inflate">中心から外へ膨らませる割合。</param>
    private static Vector3 HeadPoint(float azimuth, float y, float inflate = 1f)
    {
        var i = 0;
        while (i < HeadProfile.Length - 2 && y > HeadProfile[i + 1].Y)
        {
            i++;
        }

        // 前後の断面も使って、断面の間を曲線でつなぐ。あご底の中心は曲線に含めず、平らなまま保つ。
        var from = HeadProfile[i];
        var to = HeadProfile[i + 1];
        var before = HeadProfile[Math.Max(i - 1, Math.Min(i, 1))];
        var after = HeadProfile[Math.Min(i + 2, HeadProfile.Length - 1)];
        var t = Mathf.Clamp((y - from.Y) / (to.Y - from.Y), 0f, 1f);
        float Curve(float a, float b, float pre, float post) => i == 0
            ? Mathf.Lerp(a, b, t)
            : Mathf.CubicInterpolateInTime(a, b, pre, post, t, to.Y - from.Y, before.Y - from.Y, after.Y - from.Y);
        var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(azimuth));
        var width = Curve(from.Width, to.Width, before.Width, after.Width);
        var depth = cos > 0f ? Curve(from.Front, to.Front, before.Front, after.Front) : Curve(from.Back, to.Back, before.Back, after.Back);
        var radius = SuperRadius(sin / width, cos / depth, cos > 0f ? FrontPower : BackPower);
        return new Vector3(radius * sin, y, -radius * cos) * inflate;
    }

    /// <summary>スーパー楕円の、中心からある向きの縁までの距離。引数は向きの成分を各軸の半径で割ったもの。</summary>
    private static float SuperRadius(float x, float z, float power) =>
        Mathf.Pow(Mathf.Pow(Mathf.Abs(x), power) + Mathf.Pow(Mathf.Abs(z), power), -1f / power);

    /// <summary>顔の絵を貼る、頭の前面。ここだけは細かく割り、陰影もなめらかにする。</summary>
    public static ArrayMesh BuildFacePlate(Color skin)
    {
        var b = new LowPolyMeshBuilder(101);
        var bottom = HeadProfile[0].Y;
        var height = HeadProfile[^1].Y - bottom;
        for (var band = 0; band < FaceBands; band++)
        {
            // 丸みの強いあごと頭頂ほど細かく割る。
            var y0 = bottom + (height * (0.5f - (0.5f * Mathf.Cos(Mathf.Pi * band / FaceBands))));
            var y1 = bottom + (height * (0.5f - (0.5f * Mathf.Cos(Mathf.Pi * (band + 1) / FaceBands))));
            for (var side = 0; side < FaceSides; side++)
            {
                var a0 = Mathf.Lerp(-FaceEdge, FaceEdge, side / (float)FaceSides);
                var a1 = Mathf.Lerp(-FaceEdge, FaceEdge, (side + 1) / (float)FaceSides);
                b.FaceQuad(HeadPoint(a0, y0), HeadPoint(a1, y0), HeadPoint(a1, y1), HeadPoint(a0, y1), skin, ToFaceUv, GetFaceNormal);
            }
        }

        return b.Build();
    }

    /// <summary>ほぼ正面を向く法線。平らな顔に合わせ、あごや頬に濃い影が出ないようにする。</summary>
    private static Vector3 GetFaceNormal(Vector3 point) => new Vector3(point.X * 0.7f, (point.Y + 0.03f) * 0.7f, point.Z - 0.1f).Normalized();

    /// <summary>正面からの平面投影に少しだけ丸みを足す。斜めから見ても目鼻が歪みにくい。</summary>
    private static Vector2 ToFaceUv(Vector3 point)
    {
        var across = Mathf.Lerp(point.X, Mathf.Atan2(point.X, -point.Z) * FaceWrapRadius, FaceWrap);

        // 正面から見た人の左右に合わせるので、体の右(+X)が画像の左になる。
        return new Vector2(0.5f - (across / FaceWidth), 0.5f - ((point.Y - FaceLift) / FaceHeight));
    }

    /// <summary>髪に覆われる後頭部と、髪型ごとの前髪・後ろ髪。</summary>
    public static ArrayMesh BuildHead(ChibiAppearance look)
    {
        var b = new LowPolyMeshBuilder(102);
        for (var ring = 0; ring + 1 < HeadProfile.Length; ring++)
        {
            for (var side = 0; side + 1 < BackAzimuths.Length; side++)
            {
                var a0 = BackAzimuths[side];
                var a1 = BackAzimuths[side + 1];
                var y0 = HeadProfile[ring].Y;
                var y1 = HeadProfile[ring + 1].Y;
                b.Quad(HeadPoint(a0, y0), HeadPoint(a1, y0), HeadPoint(a1, y1), HeadPoint(a0, y1), look.HairColor);
            }
        }

        BuildHairCap(b, look);
        BuildBangs(b, look);
        return b.Build();
    }

    /// <summary>頭をすっぽり覆い、髪を中に収める帽子か。王冠と天使の輪は、ふくらませた髪の上に載せる。</summary>
    private static bool CoversHair(HatStyle hat) => hat is not (HatStyle.None or HatStyle.Crown or HatStyle.Halo);

    /// <summary>頭頂と後頭部を覆う髪。裾はぎざぎざにする。</summary>
    private static void BuildHairCap(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var hair = look.HairColor;

        // 帽子の中に収める必要がないときは、少しふくらませる。
        var volume = CoversHair(look.Hat) ? 1.06f : 1.13f;
        ReadOnlySpan<float> heights = [0.06f, 0.1f, 0.15f, 0.176f];
        for (var i = 0; i + 1 < heights.Length; i++)
        {
            for (var a = -180f; a < 180f; a += 30f)
            {
                b.Quad(
                    HeadPoint(a, heights[i], volume), HeadPoint(a + 30f, heights[i], volume),
                    HeadPoint(a + 30f, heights[i + 1], volume), HeadPoint(a, heights[i + 1], volume), hair);
            }
        }

        // 前髪と後ろ髪の間から、こめかみの肌がのぞかないよう埋める。
        foreach (var a in (ReadOnlySpan<float>)[-100f, -74f, 74f, 100f])
        {
            b.Quad(HeadPoint(a - 14f, -0.01f, volume), HeadPoint(a + 14f, -0.01f, volume), HeadPoint(a + 14f, 0.062f, volume), HeadPoint(a - 14f, 0.062f, volume), hair);
        }

        b.Ellipsoid(new Vector3(0f, 0.17f * volume, 0f), new Vector3(0.07f, 0.02f, 0.07f), hair, 8, 4);

        // 後ろ髪。横から後ろへ、裾を不ぞろいに垂らす。
        var (length, flare, start) = look.Hair switch
        {
            HairStyle.Bob => (-0.186f, 1.13f, 72f),
            HairStyle.Short => (-0.125f, 1.12f, 80f),
            _ => (-0.135f, 1.08f, 84f),
        };
        const int Sides = 8;
        var step = (360f - (start * 2f)) / Sides;
        for (var i = 0; i < Sides; i++)
        {
            var a0 = start + (step * i);
            var a1 = a0 + step;
            var middle = (a0 + a1) * 0.5f;
            var y1 = Mathf.Lerp(0.06f, length, 0.55f);
            var bulge = Mathf.Lerp(volume, flare, 0.7f) + 0.02f;
            Vector3 Hem(float a, float y) => HeadPoint(a, Mathf.Max(y, -0.11f), flare) with { Y = y };
            b.Quad(HeadPoint(a0, 0.06f, volume), HeadPoint(a1, 0.06f, volume), HeadPoint(a1, y1, bulge), HeadPoint(a0, y1, bulge), hair);

            // 裾は1束ごとに尖らせる。
            var root0 = Hem(a0, length + 0.028f);
            var root1 = Hem(a1, length + 0.028f);
            var tip = Hem(middle + ((i & 1) == 0 ? 6f : -6f), length - ((i & 1) == 0 ? 0.022f : 0.006f));
            b.Quad(HeadPoint(a0, y1, bulge), HeadPoint(a1, y1, bulge), root1, root0, hair, (i & 1) == 0);
            b.Triangle(root0, root1, tip, hair);
        }
    }

    /// <summary>前髪の束。</summary>
    /// <param name="Azimuth">付け根の向き（度）。</param>
    /// <param name="Width">付け根の幅の半分（度）。</param>
    /// <param name="TipY">毛先の高さ。まぶたの上端は約0、瞳の中心は約 -0.05。</param>
    /// <param name="Lift">浮かせる割合。隣の束の上に重ねるときに大きくする。</param>
    private readonly record struct Bang(float Azimuth, float Width, float TipAzimuth, float TipY, float Lift = 0f);

    /// <summary>まぶたに少しかかる前髪と、頬を左右から包む太い横髪。</summary>
    private static void BuildBangs(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var hair = look.HairColor;

        // 中央の太い束を眉間へ深く垂らし、左右の束は目尻へ流す。間のすき間から瞳をのぞかせる。
        ReadOnlySpan<Bang> bangs = look.Hair switch
        {
            HairStyle.Bob => [new(-50f, 21f, -57f, -0.03f), new(51f, 21f, 58f, -0.036f), new(27f, 19f, 34f, 0.02f), new(-4f, 27f, -5f, -0.034f, 0.035f), new(17f, 9f, 20f, 0.002f, 0.055f)],
            HairStyle.Short => [new(-51f, 20f, -46f, -0.004f), new(-27f, 19f, -17f, 0.004f, 0.03f), new(52f, 20f, 60f, -0.026f), new(6f, 25f, 15f, -0.022f, 0.045f), new(33f, 17f, 42f, 0.016f, 0.02f)],
            HairStyle.TwinBuns => [new(-50f, 21f, -58f, -0.024f), new(50f, 21f, 58f, -0.024f), new(-19f, 21f, -28f, 0.014f, 0.02f), new(13f, 24f, 3f, -0.032f, 0.04f)],
            HairStyle.TwinBraids => [new(-50f, 21f, -59f, -0.026f), new(50f, 21f, 59f, -0.026f), new(24f, 21f, 34f, 0.016f, 0.015f), new(-10f, 27f, -3f, -0.024f, 0.045f)],
            _ => [new(-51f, 20f, -58f, -0.028f), new(50f, 21f, 58f, -0.024f), new(-28f, 18f, -34f, 0.014f, 0.015f), new(10f, 28f, 4f, -0.03f, 0.045f), new(-13f, 9f, -17f, 0f, 0.055f)],
        };
        foreach (var bang in bangs)
        {
            AddBang(b, bang, CoversHair(look.Hat) ? 0.125f : 0.15f, hair);
        }

        // 頬の輪郭にかぶさる横髪。
        var length = look.Hair switch { HairStyle.Bob => -0.17f, HairStyle.Short => -0.115f, HairStyle.TwinBuns => -0.29f, HairStyle.TwinBraids => -0.25f, _ => -0.26f };
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(side * -38f)), HeadPoint(side * 70f, 0f, 0.945f));
            b.Loft(6, hair,
            [
                new(0.1f, 0.012f, 0.012f, side * -0.022f, 0.026f), new(0.055f, 0.036f, 0.026f, side * -0.005f, 0.008f), new(0.01f, 0.044f, 0.03f, side * 0.002f), new(-0.07f, 0.043f, 0.03f, side * -0.002f, -0.002f),
                new(Mathf.Lerp(-0.07f, length, 0.55f), 0.03f, 0.022f, side * 0.002f), new(length, 0.001f, 0.001f, side * -0.012f),
            ]);

            // 後ろ側に短い束を重ねて、毛先を割る。
            b.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(side * -70f)), HeadPoint(side * 85f, 0f, 1.02f));
            b.Loft(5, hair, [new(0.08f, 0.012f, 0.01f, Z: 0.024f), new(0.04f, 0.032f, 0.022f, Z: 0.006f), new(-0.04f, 0.038f, 0.026f), new(length * 0.6f, 0.026f, 0.02f), new(length * 0.86f, 0.001f, 0.001f, side * 0.01f)]);
        }

        b.AtOrigin();
        if (look.Hat == HatStyle.None)
        {
            // 帽子がないときは、つむじからアホ毛を立てる。
            b.At(new Vector3(0f, 0.19f, -0.01f), new Vector3(-24f, 0f, -14f));
            b.Loft(4, hair, [new(0f, 0.022f, 0.016f), new(0.05f, 0.02f, 0.014f, Z: -0.006f), new(0.11f, 0.001f, 0.001f, Z: -0.04f)]);
            b.AtOrigin();
        }
    }

    /// <summary>頭の表面に沿い、中央が盛り上がって先の尖る、厚みのある前髪の束。</summary>
    private static void AddBang(LowPolyMeshBuilder b, in Bang bang, float topY, Color color)
    {
        var edge = 1.075f + bang.Lift;
        var ridge = 1.155f + bang.Lift;
        ReadOnlySpan<(float Drop, float Width)> sections = [(0f, 1f), (0.42f, 0.96f), (0.74f, 0.6f)];
        Span<Vector3> previous = stackalloc Vector3[5];
        Span<Vector3> current = stackalloc Vector3[5];
        for (var i = 0; i < sections.Length; i++)
        {
            var (drop, width) = sections[i];
            var azimuth = Mathf.Lerp(bang.Azimuth, bang.TipAzimuth, drop * drop);
            var y = Mathf.Lerp(topY, bang.TipY, drop);
            var half = bang.Width * width;

            // 両脇は頭の表面まで折り返して、束の厚みを見せる。
            current[0] = HeadPoint(azimuth - (half * 0.94f), y, 1.01f);
            current[1] = HeadPoint(azimuth - half, y, edge);
            current[2] = HeadPoint(azimuth, y, ridge);
            current[3] = HeadPoint(azimuth + half, y, edge);
            current[4] = HeadPoint(azimuth + (half * 0.94f), y, 1.01f);
            for (var side = 0; i > 0 && side < 4; side++)
            {
                b.Quad(previous[side], previous[side + 1], current[side + 1], current[side], color, flipDiagonal: side >= 2);
            }

            current.CopyTo(previous);
        }

        var tip = HeadPoint(bang.TipAzimuth, bang.TipY, edge);
        for (var side = 0; side < 4; side++)
        {
            b.Triangle(previous[side], previous[side + 1], tip, color);
        }
    }

    /// <summary>左右に揺れる髪の付け根の位置。</summary>
    public static Vector3 GetTailRoot(HairStyle style, int side)
    {
        var root = style switch
        {
            HairStyle.TwinBuns => TailRoot + new Vector3(0.012f, -0.03f, -0.005f),
            HairStyle.Bob or HairStyle.Short => TailRoot + new Vector3(-0.012f, 0.066f, -0.02f),
            _ => TailRoot,
        };
        return new Vector3(root.X * side, root.Y, root.Z);
    }

    /// <summary>左右に揺れる髪（ツインテ・三つ編み・お団子・ボブの横髪）。原点は付け根。</summary>
    public static ArrayMesh BuildTail(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 121 : 122);
        var hair = look.HairColor;
        switch (look.Hair)
        {
            case HairStyle.TwinTails:
                // 髪留めの玉と、外へ広がりながら落ちる長い房。先は3つに割れる。
                b.Icosphere(new Vector3(side * 0.018f, 0.008f, 0f), Vector3.One * 0.04f, look.ShoeColor);
                b.Loft(7, hair,
                [
                    new(0.02f, 0.018f, 0.022f, side * 0.03f), new(-0.03f, 0.036f, 0.042f, side * 0.052f, 0.004f), new(-0.13f, 0.047f, 0.056f, side * 0.078f, 0.01f),
                    new(-0.25f, 0.045f, 0.058f, side * 0.094f, 0.014f), new(-0.34f, 0.036f, 0.05f, side * 0.104f, 0.014f),
                ]);
                b.Loft(5, hair, [new(-0.32f, 0.03f, 0.034f, side * 0.106f, -0.014f), new(-0.4f, 0.024f, 0.026f, side * 0.122f, -0.03f), new(-0.47f, 0.001f, 0.001f, side * 0.146f, -0.05f)]);
                b.Loft(5, hair, [new(-0.32f, 0.03f, 0.034f, side * 0.106f, 0.034f), new(-0.4f, 0.022f, 0.026f, side * 0.114f, 0.052f), new(-0.455f, 0.001f, 0.001f, side * 0.126f, 0.078f)]);
                b.Loft(5, hair, [new(-0.32f, 0.026f, 0.03f, side * 0.098f, 0.012f), new(-0.39f, 0.02f, 0.022f, side * 0.094f, 0.012f), new(-0.43f, 0.001f, 0.001f, side * 0.088f, 0.008f)]);
                break;
            case HairStyle.TwinBraids:
                // 2列の玉を互い違いに重ねて、編み目に見せる。
                var y = 0f;
                for (var i = 0; i < 6; i++)
                {
                    var size = 0.044f - (i * 0.0028f);
                    var x = side * (0.03f + (i * 0.006f));
                    b.At(new Vector3(x - 0.013f, y, 0f), new Vector3(0f, 0f, 32f));
                    b.Ellipsoid(Vector3.Zero, new Vector3(size * 0.62f, size, size * 0.82f), hair, 6, 4);
                    b.At(new Vector3(x + 0.013f, y - 0.022f, 0f), new Vector3(0f, 0f, -32f));
                    b.Ellipsoid(Vector3.Zero, new Vector3(size * 0.62f, size, size * 0.82f), hair, 6, 4);
                    y -= 0.047f;
                }

                b.At(new Vector3(side * 0.064f, y + 0.004f, 0f));
                b.Loft(7, look.ShoeColor, [new(0.014f, 0.028f, 0.03f), new(-0.014f, 0.028f, 0.03f)]);
                foreach (var wing in (ReadOnlySpan<int>)[-1, 1])
                {
                    b.At(new Vector3(side * 0.064f, y + 0.004f, -0.026f), new Vector3(0f, 0f, wing * 14f));
                    b.Plate([new(0f, -0.006f), new(wing * 0.042f, -0.022f), new(wing * 0.042f, 0.022f), new(0f, 0.006f)], 0.014f, look.ShoeColor);
                }

                b.At(new Vector3(side * 0.064f, y, 0f));
                b.Loft(6, hair, [new(-0.008f, 0.018f, 0.02f), new(-0.05f, 0.036f, 0.034f), new(-0.092f, 0.001f, 0.001f, side * 0.014f)]);
                b.AtOrigin();
                break;
            case HairStyle.TwinBuns:
                b.Wobble = 0.004f;
                b.Icosphere(new Vector3(side * 0.07f, 0.006f, 0f), new Vector3(0.094f, 0.096f, 0.092f), hair);
                b.Wobble = 0f;
                b.Loft(8, look.ShoeColor, [new(-0.02f, 0.02f, 0.05f, side * -0.018f), new(0.04f, 0.02f, 0.05f, side * -0.018f)]);
                break;
            case HairStyle.Bob:
                // 頬にかかる、毛先の重い横髪。
                b.Loft(6, hair,
                [
                    new(0.02f, 0.02f, 0.044f, side * 0.004f), new(-0.08f, 0.028f, 0.062f, side * 0.022f, -0.012f), new(-0.17f, 0.03f, 0.066f, side * 0.026f, -0.02f),
                    new(-0.225f, 0.008f, 0.018f, side * 0.014f, -0.05f),
                ]);
                break;
            default:
                b.Loft(5, hair, [new(0.01f, 0.014f, 0.034f, side * 0.004f), new(-0.05f, 0.024f, 0.042f, side * 0.016f), new(-0.12f, 0.001f, 0.001f, side * 0.034f, 0.026f)]);
                break;
        }

        return b.Build();
    }

    /// <summary>帽子をかぶせる位置と傾き。前を上げて後ろを下げ、額から後頭部までを深く包む。</summary>
    public static Transform3D GetHatMount(HatStyle style)
    {
        var (pitch, roll) = style switch
        {
            HatStyle.Beret => (12f, 7f),
            HatStyle.Mushroom => (13f, 3f),
            HatStyle.PomBeanie => (12f, 3f),
            HatStyle.Crown => (5f, 7f),
            HatStyle.Witch => (15f, 5f),
            HatStyle.Halo => (9f, 0f),
            _ => (13f, 0f),
        };
        return new Transform3D(Basis.FromEuler(new Vector3(pitch, 0f, roll) * (Mathf.Pi / 180f)), Vector3.Zero);
    }

    public static ArrayMesh BuildHat(ChibiAppearance look)
    {
        var b = new LowPolyMeshBuilder(141);
        switch (look.Hat)
        {
            case HatStyle.BunnyHood:
                BuildBunnyHood(b, look);
                break;
            case HatStyle.CatBeanie:
                BuildCatBeanie(b, look);
                break;
            case HatStyle.Beret:
                BuildBeret(b, look);
                break;
            case HatStyle.BearHood:
                BuildBearHood(b, look);
                break;
            case HatStyle.PomBeanie:
                BuildPomBeanie(b, look);
                break;
            case HatStyle.Mushroom:
                BuildMushroom(b, look);
                break;
            case HatStyle.Crown:
                BuildCrown(b, look);
                break;
            case HatStyle.Witch:
                BuildWitchHat(b, look);
                break;
            case HatStyle.Halo:
                BuildHalo(b);
                break;
        }

        return b.Build();
    }

    private static Color Shade(Color color, float amount = 0.14f)
    {
        color.ToHsv(out var h, out var s, out var v);
        return Color.FromHsv(h, Mathf.Min(s * 1.2f, 1f), v * (1f - amount));
    }

    /// <summary>半楕円体のドーム。縁の高さを中心に、横に <paramref name="Width"/>、上に <paramref name="Height"/> 広がる。</summary>
    /// <param name="Droop">耳を包むように、縁の左右を下げる量。</param>
    /// <param name="Taper">上へ向かうすぼまり方。1 で楕円、小さいほど肩が張ってもっちりする。</param>
    /// <param name="Power">上から見た角ばり。頭に合わせて、2より大きくすると角丸の四角に近づく。</param>
    private readonly record struct Dome(float Base, float Width, float Height, float Droop, float Taper = 0.66f, float Power = 2.4f)
    {
        /// <summary>向き（ラジアン）ごとの、円からのふくらみ。</summary>
        public float GetSquare(float azimuth)
        {
            var (sin, cos) = Mathf.SinCos(azimuth);
            return SuperRadius(sin, cos, Power);
        }

        /// <summary>ドームの表面の位置と、その面を正面(-Z)とする向き。目や水玉を貼るときに使う。</summary>
        public Transform3D At(float azimuth, float elevation, float lift = 0f)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(-azimuth)) * new Basis(Vector3.Right, Mathf.DegToRad(elevation));
            var direction = basis * Vector3.Forward;
            var radius = Width * GetSquare(Mathf.DegToRad(azimuth)) * GetWidth(Mathf.DegToRad(elevation)) / Mathf.Cos(Mathf.DegToRad(elevation));
            var point = (direction * new Vector3(radius, Height, radius)) + (direction * lift);
            return new Transform3D(basis, Sag(new Vector3(point.X, Base + point.Y, point.Z)));
        }

        /// <summary>仰角（ラジアン）ごとの横幅の割合。</summary>
        public float GetWidth(float angle) => Mathf.Pow(Mathf.Cos(angle), Taper);

        /// <summary>左右の縁ほど下げる。頂上へ近づくほど影響を弱める。</summary>
        public Vector3 Sag(Vector3 point)
        {
            var x = point.X / Width;
            var fade = Mathf.Clamp(1f - ((point.Y - Base) / Height), 0f, 1f);
            return point with { Y = point.Y - (Droop * x * x * fade) };
        }
    }

    private const int HatSides = 16;

    /// <summary>ドームに合わせて縁を曲げながら、断面を積む。</summary>
    private static void AddHatRings(LowPolyMeshBuilder b, in Dome dome, Color color, ReadOnlySpan<Ring> rings)
    {
        var points = new Vector3[rings.Length][];
        var colors = new Color[rings.Length];
        for (var i = 0; i < rings.Length; i++)
        {
            points[i] = LowPolyMeshBuilder.CreateRing(HatSides, rings[i]);
            for (var j = 0; j < HatSides; j++)
            {
                var point = points[i][j];
                var (x, z) = (point.X - rings[i].X, point.Z - rings[i].Z);
                var square = dome.GetSquare(Mathf.Atan2(x, -z));
                points[i][j] = dome.Sag(new Vector3(rings[i].X + (x * square), point.Y, rings[i].Z + (z * square)));
            }

            colors[i] = rings[i].Color ?? color;
        }

        b.Loft(points, band => colors[band]);
    }

    /// <summary>頭をすっぽり覆う、縁に厚みのあるドーム。</summary>
    /// <param name="rimHeight">縁の色を塗る高さ。</param>
    private static void AddDome(LowPolyMeshBuilder b, in Dome dome, Color color, Color rim, float rimHeight)
    {
        ReadOnlySpan<float> elevations = [17f, 34f, 51f, 67f, 80f];
        Span<Ring> rings = stackalloc Ring[elevations.Length + 5];
        var width = dome.Width;
        rings[0] = new(dome.Base + 0.03f, width * 0.84f, width * 0.84f, Color: rim);
        rings[1] = new(dome.Base - 0.01f, width * 0.87f, width * 0.87f, Color: rim);
        rings[2] = new(dome.Base - 0.008f, width * 0.935f, width * 0.935f, Color: rim);
        var angle = Mathf.Asin(rimHeight / dome.Height);
        rings[3] = new(dome.Base + rimHeight, width * dome.GetWidth(angle), width * dome.GetWidth(angle));
        for (var i = 0; i < elevations.Length; i++)
        {
            var elevation = Mathf.Max(Mathf.DegToRad(elevations[i]), angle + 0.02f);
            var radius = width * dome.GetWidth(elevation);
            rings[i + 4] = new(dome.Base + (dome.Height * Mathf.Sin(elevation)), radius, radius);
        }

        rings[^1] = new(dome.Base + dome.Height, 0.01f, 0.01f);
        AddHatRings(b, dome, color, rings);
    }

    /// <summary>ニット帽の、ぽってり太い折り返し。</summary>
    private static void AddCuff(LowPolyMeshBuilder b, in Dome dome, Color color, Color line, Color edge, float width, float bottom, float top)
    {
        float Y(float t) => Mathf.Lerp(bottom, top, t);
        AddHatRings(b, dome, color,
        [
            new(Y(0.3f), width * 0.88f, width * 0.88f, Color: edge), new(Y(0f), width * 0.93f, width * 0.93f, Color: edge), new(Y(0.06f), width, width, Color: edge),
            new(Y(0.3f), width * 1.02f, width * 1.02f, Color: color), new(Y(0.74f), width * 1.02f, width * 1.02f, Color: line),
            new(Y(0.92f), width, width, Color: line), new(Y(1f), width * 0.93f, width * 0.93f),
        ]);
    }

    private static void BuildBunnyHood(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var dome = new Dome(0.045f, 0.245f, 0.29f, 0.03f);
        AddDome(b, dome, look.HatColor.Lerp(look.HatAccentColor, 0.35f), Shade(look.HatColor), 0.062f);
        var earRim = look.HatColor.Lerp(look.HatAccentColor, 0.75f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // しずく形の大きな耳。明るい縁の内側に、濃い内耳を重ねる。
            b.At(new Vector3(side * 0.078f, 0.285f, 0.02f), new Vector3(4f, side * -8f, side * -35f));
            b.Loft(9, earRim,
                [new(0f, 0.05f, 0.032f), new(0.06f, 0.084f, 0.04f), new(0.15f, 0.116f, 0.042f), new(0.23f, 0.11f, 0.038f), new(0.295f, 0.074f, 0.028f), new(0.322f, 0.034f, 0.014f)]);
            b.Loft(9, look.HatColor,
                [new(0.045f, 0.034f, 0.008f, Z: -0.034f), new(0.085f, 0.07f, 0.012f, Z: -0.036f), new(0.155f, 0.092f, 0.012f, Z: -0.038f), new(0.228f, 0.084f, 0.012f, Z: -0.034f), new(0.28f, 0.044f, 0.008f, Z: -0.026f)]);

            // ぷっくりした白い丸パッチに、縫い付けたような大きなバツ印の目。
            var patch = dome.At(side * 37f, 18f);
            b.Transform = patch;
            b.Ellipsoid(Vector3.Zero, new Vector3(0.084f, 0.096f, 0.036f), Cream, 10, 6);
            foreach (var angle in (ReadOnlySpan<float>)[14f, 104f])
            {
                b.Transform = patch * new Transform3D(new Basis(Vector3.Forward, Mathf.DegToRad(angle * side)), new Vector3(0f, 0f, -0.038f));
                b.Box(Vector3.Zero, new Vector3(0.142f, 0.036f, 0.022f), DarkBrown);
            }
        }
    }

    private static void BuildCatBeanie(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var dome = new Dome(0.045f, 0.238f, 0.31f, 0.032f);
        var dark = Shade(look.HatColor);
        AddDome(b, dome, look.HatColor.Lerp(look.HatAccentColor, 0.25f), dark, 0.115f);
        AddCuff(b, dome, look.HatAccentColor.Lerp(look.HatColor, 0.3f), look.HatAccentColor.Lerp(Cream, 0.6f), dark, 0.257f, 0.012f, 0.112f);

        // 四角錐の大きな耳。
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.134f, 0.255f, 0.01f), new Vector3(2f, side * -12f, side * -17f));
            b.Loft(4, look.HatColor.Lerp(look.HatAccentColor, 0.25f), [new(0f, 0.114f, 0.076f), new(0.09f, 0.086f, 0.054f), new(0.225f, 0.014f, 0.012f, side * 0.014f)]);
            b.Transform *= new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(15f)), new Vector3(0f, 0.035f, -0.047f));
            b.Plate([new(-0.052f, 0f), new(0.052f, 0f), new(0.01f * side, 0.14f)], 0.008f, dark);
        }
    }

    private static void BuildBeret(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // 額を締めるバンドから横へ大きく張り出し、どんぐりの傘のようにふっくら盛り上がる。
        var dome = new Dome(0.03f, 0.3f, 0.4f, 0.03f);
        var band = look.HatAccentColor;
        b.Wobble = 0.005f;
        AddHatRings(b, dome, look.HatColor,
        [
            new(0.05f, 0.2f, 0.2f, Color: band), new(0.03f, 0.214f, 0.212f, Color: band), new(0.034f, 0.232f, 0.23f, Color: band),
            new(0.1f, 0.262f, 0.258f, Color: band.Lerp(look.HatColor, 0.15f)), new(0.162f, 0.302f, 0.296f), new(0.225f, 0.306f, 0.3f), new(0.3f, 0.272f, 0.266f),
            new(0.365f, 0.196f, 0.192f), new(0.408f, 0.11f, 0.108f), new(0.424f, 0.01f, 0.01f),
        ]);
        b.Wobble = 0f;
        b.At(new Vector3(0f, 0.412f, 0f), new Vector3(-6f, 0f, -8f));
        b.Loft(5, Shade(look.HatAccentColor, 0.05f), [new(0f, 0.016f, 0.016f), new(0.062f, 0.012f, 0.012f), new(0.078f, 0.016f, 0.016f)]);
    }

    private static void BuildBearHood(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var dome = new Dome(0.035f, 0.294f, 0.34f, 0.038f);
        AddDome(b, dome, look.HatColor, Shade(look.HatColor), 0.055f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.215f, 0.322f, 0.01f), new Vector3(0f, side * -12f, side * -20f));
            b.Icosphere(Vector3.Zero, new Vector3(0.096f, 0.096f, 0.062f), look.HatColor);
            b.Icosphere(new Vector3(0f, -0.004f, -0.042f), new Vector3(0.062f, 0.062f, 0.028f), Shade(look.HatColor, 0.1f));

            b.Transform = dome.At(side * 33f, 36f);
            b.Icosphere(Vector3.Zero, new Vector3(0.024f, 0.03f, 0.018f), DarkBrown);
        }

        // 前へ突き出た、もっちり大きな鼻先。
        b.Transform = dome.At(0f, 21f);
        b.Ellipsoid(Vector3.Zero, new Vector3(0.098f, 0.068f, 0.058f), look.HatAccentColor, 12, 6);
        b.Icosphere(new Vector3(0f, 0.034f, -0.046f), new Vector3(0.034f, 0.024f, 0.02f), DarkBrown);
    }

    private static void BuildPomBeanie(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var dome = new Dome(0.045f, 0.268f, 0.318f, 0.034f);
        AddDome(b, dome, look.HatColor, look.HatAccentColor, 0.112f);
        AddCuff(b, dome, look.HatAccentColor, look.HatColor.Lightened(0.4f), look.HatAccentColor, 0.28f, 0.004f, 0.116f);

        // 大小の球を重ねた、もこもこのポンポン。
        b.At(new Vector3(0f, 0.435f, 0.006f));
        b.Wobble = 0.009f;
        b.ValueJitter = 0.09f;
        b.Icosphere(Vector3.Zero, Vector3.One * 0.108f, look.HatColor);
        b.Wobble = 0f;
    }

    /// <summary>宝石をはめた黄金の帯から、先に真珠の付いた山が立つ王冠。中には帽子の色のふっくらした布を入れる。</summary>
    private static void BuildCrown(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        const int Peaks = 6;
        const float Base = 0.128f;
        var gold = new Color("ffcb45");
        var shade = new Color("dd8f2a");
        b.ValueJitter = 0.09f;

        // 帯の上の縁は、山と谷が交互に並ぶ。山の先ほど外へ開かせる。
        foreach (var (inset, color) in (ReadOnlySpan<(float, Color)>)[(0f, gold), (0.012f, shade)])
        {
            Vector3[] Wall(float y, float radius) => GetCrownRing(Peaks * 2, _ => Base + y, _ => radius - inset);
            Vector3[] rim = GetCrownRing(Peaks * 2, i => Base + (i % 2 == 0 ? 0.168f : 0.082f), i => (i % 2 == 0 ? 0.226f : 0.2f) - inset);
            b.Loft([Wall(0f, 0.19f), Wall(0.056f, 0.194f), rim], _ => color);
        }

        // 帯の上下を縁取る、太い輪。
        AddCrownBand(b, Base, 0.196f, 0.02f, shade);
        AddCrownBand(b, Base + 0.056f, 0.2f, 0.015f, new Color("ffe08a"));
        b.Ellipsoid(new Vector3(0f, Base + 0.05f, 0f), new Vector3(0.18f, 0.085f, 0.17f), look.HatColor, 10, 6);

        ReadOnlySpan<Color> gems = [new("f2456b"), new("4fc3f7"), new("5fd98a")];
        for (var i = 0; i < Peaks; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / Peaks);
            b.Transform = new Transform3D(new Basis(Vector3.Up, -Mathf.Tau * i / Peaks), new Vector3(sin * 0.2f, Base + 0.03f, -cos * 0.19f));
            b.Glowing = true;
            b.Icosphere(Vector3.Zero, i == 0 ? new Vector3(0.036f, 0.04f, 0.02f) : new Vector3(0.022f, 0.022f, 0.015f), gems[i % gems.Length], i == 0 ? 1 : 0);
            b.Glowing = false;
            b.AtOrigin();
            b.Icosphere(new Vector3(sin * 0.227f, Base + 0.178f, -cos * 0.216f), Vector3.One * (i == 0 ? 0.026f : 0.021f), Cream);
        }
    }

    /// <summary>頭の形に合わせてわずかに前後へつぶした、王冠の断面。最初の点が正面に来る。</summary>
    private static Vector3[] GetCrownRing(int points, Func<int, float> getY, Func<int, float> getRadius)
    {
        var ring = new Vector3[points];
        for (var i = 0; i < points; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / points);
            ring[i] = new Vector3(sin * getRadius(i), getY(i), -cos * getRadius(i) * 0.95f);
        }

        return ring;
    }

    private static void AddCrownBand(LowPolyMeshBuilder b, float y, float radius, float height, Color color)
    {
        Vector3[] Edge(float offset, float r) => GetCrownRing(12, _ => y + offset, _ => r);
        b.Loft([Edge(-height * 0.5f, radius - 0.012f), Edge(-height * 0.35f, radius + 0.004f), Edge(height * 0.35f, radius + 0.004f), Edge(height * 0.5f, radius - 0.012f)], _ => color);
    }

    /// <summary>波打つ大きなツバと、途中でくたっと折れ曲がった先端の魔女帽。リボンに星のバックルを付ける。</summary>
    private static void BuildWitchHat(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var cloth = Shade(look.HatColor, 0.3f);
        var lining = Shade(look.HatColor, 0.48f);
        var ribbon = look.HatAccentColor.Lerp(look.LaceColor, 0.45f);

        // ツバ。前後は少し上へ反らせて顔を見せ、左右は下げる。
        const int Sides = 20;
        Vector3[] Brim(float radius, float y, float wave)
        {
            var ring = new Vector3[Sides];
            for (var i = 0; i < Sides; i++)
            {
                var angle = Mathf.Tau * i / Sides;
                var (sin, cos) = Mathf.SinCos(angle);
                var lift = ((cos * cos) - (0.75f * sin * sin)) * 0.05f * wave;
                ring[i] = new Vector3(sin * radius, y + lift + (Mathf.Sin((angle * 5f) + 0.6f) * 0.009f * wave), -cos * radius * 0.96f);
            }

            return ring;
        }

        b.Loft([Brim(0.2f, 0.07f, 0f), Brim(0.31f, 0.046f, 0.6f), Brim(0.41f, 0.048f, 1f)], _ => lining);
        b.Loft([Brim(0.41f, 0.048f, 1f), Brim(0.416f, 0.06f, 1f), Brim(0.4f, 0.07f, 1f)], _ => ribbon);
        b.Loft([Brim(0.4f, 0.07f, 1f), Brim(0.31f, 0.074f, 0.6f), Brim(0.225f, 0.1f, 0f)], _ => cloth);

        // 上へ行くほど横へ流れ、最後は垂れ下がる、しわの寄ったとんがり。
        b.Wobble = 0.006f;
        b.Loft(12, cloth,
        [
            new(0.085f, 0.232f, 0.224f, Color: ribbon), new(0.15f, 0.226f, 0.216f), new(0.156f, 0.216f, 0.207f), new(0.24f, 0.18f, 0.172f, 0.006f, 0.012f),
            new(0.262f, 0.184f, 0.176f, 0.01f, 0.016f), new(0.35f, 0.126f, 0.12f, 0.024f, 0.034f), new(0.37f, 0.128f, 0.122f, 0.03f, 0.038f),
            new(0.45f, 0.08f, 0.078f, 0.07f, 0.056f),
        ]);
        b.Wobble = 0f;

        // 折れた先端は、横倒しにして継ぐ。
        b.At(new Vector3(0.066f, 0.44f, 0.054f), new Vector3(8f, 0f, -62f));
        b.Loft(8, cloth, [new(-0.02f, 0.074f, 0.074f), new(0.05f, 0.064f, 0.062f), new(0.115f, 0.042f, 0.042f, 0.012f), new(0.2f, 0.004f, 0.004f, 0.05f)]);
        b.AtOrigin();
        b.Glowing = true;
        var star = new Color("ffd95a");
        b.Icosphere(new Vector3(0.262f, 0.496f, 0.076f), Vector3.One * 0.027f, star, 0);
        b.Glowing = false;

        // 正面の星のバックルと、ツバの上に散らした小さな星。
        b.At(new Vector3(0f, 0.126f, -0.222f), new Vector3(8f, 0f, 0f));
        AddStar(b, 0.075f, 0.022f, star);
        foreach (var (azimuth, height, distance, size) in (ReadOnlySpan<(float, float, float, float)>)[(58f, 0.27f, 0.178f, 0.036f), (-46f, 0.21f, 0.198f, 0.03f), (-104f, 0.3f, 0.146f, 0.034f), (150f, 0.24f, 0.188f, 0.036f)])
        {
            var facing = new Basis(Vector3.Up, Mathf.DegToRad(-azimuth));
            b.Transform = new Transform3D(facing * new Basis(Vector3.Right, Mathf.DegToRad(22f)), (facing * new Vector3(0f, 0f, -distance)) + (Vector3.Up * height));
            AddStar(b, size, 0.012f, star);
        }

        b.AtOrigin();
    }

    /// <summary>正面(-Z)を向いた、丸みのある星。</summary>
    internal static void AddStar(LowPolyMeshBuilder b, float radius, float depth, Color color)
    {
        Span<Vector2> outline = stackalloc Vector2[10];
        for (var i = 0; i < outline.Length; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / outline.Length);
            outline[i] = new Vector2(sin, cos) * radius * (i % 2 == 0 ? 1f : 0.52f);
        }

        b.Plate(outline, depth, color);
    }

    /// <summary>頭の上に浮かぶ、光る輪。小さな羽と星を添える。</summary>
    private static void BuildHalo(LowPolyMeshBuilder b)
    {
        const int Segments = 20;
        const int Sides = 6;
        const float Y = 0.3f;
        const float Radius = 0.17f;
        const float Thickness = 0.026f;
        b.ValueJitter = 0.035f;
        b.Glowing = true;

        // 断面を1周分つないだ輪。最初の断面を最後にも置いて閉じる。
        var rings = new Vector3[Segments + 1][];
        for (var i = 0; i <= Segments; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * (i % Segments) / Segments);
            rings[i] = new Vector3[Sides];
            for (var j = 0; j < Sides; j++)
            {
                var (tubeSin, tubeCos) = Mathf.SinCos(Mathf.Tau * j / Sides);
                var radius = Radius + (tubeCos * Thickness);
                rings[i][j] = new Vector3(sin * radius, Y + (tubeSin * Thickness * 0.8f), -cos * radius);
            }
        }

        b.Loft(rings, band => band % 5 == 0 ? new Color("ffd768") : new Color("f2b02e"));
        b.At(new Vector3(0f, Y, -Radius - 0.02f));
        AddStar(b, 0.056f, 0.02f, new Color("ffcf4a"));
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 輪の左右から広がる小さな羽。
            b.At(new Vector3(side * (Radius + 0.01f), Y, 0f), new Vector3(0f, side * -20f, side * 16f));
            for (var i = 0; i < 3; i++)
            {
                var tip = new Vector3(side * (0.115f - (i * 0.024f)), 0.06f - (i * 0.044f), 0.01f);
                b.Quad(new Vector3(0f, 0.02f - (i * 0.012f), -0.008f), tip + new Vector3(side * -0.03f, 0.022f, 0f), tip, new Vector3(0f, -0.012f - (i * 0.008f), 0.008f), new Color("fffaf0"));
            }
        }

        b.AtOrigin();
        b.Glowing = false;
    }

    private static void BuildMushroom(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // 裏側のひだ → 濃い縁 → 高く丸い傘。
        var dome = new Dome(0.02f, 0.358f, 0.446f, 0.03f, Taper: 0.92f, Power: 2f);
        var gill = Cream.Lerp(look.HatColor, 0.4f);
        var rim = Shade(look.HatColor, 0.2f);
        Ring Cap(float degrees)
        {
            var angle = Mathf.DegToRad(degrees);
            var radius = dome.Width * dome.GetWidth(angle);
            return new Ring(dome.Base + (dome.Height * Mathf.Sin(angle)), radius, radius);
        }

        AddHatRings(b, dome, look.HatColor,
        [
            new(0.075f, 0.18f, 0.18f, Color: gill), new(0.018f, 0.286f, 0.282f, Color: gill), new(-0.008f, 0.322f, 0.318f, Color: rim), new(0.01f, 0.354f, 0.35f, Color: rim),
            Cap(7f), Cap(19f), Cap(32f), Cap(46f), Cap(60f), Cap(74f), Cap(85f), new(dome.Base + dome.Height, 0.01f, 0.01f),
        ]);

        // 正面に特大の水玉を1つ、まわりに大小を散らす。
        ReadOnlySpan<(float Azimuth, float Elevation, float Size)> spots =
        [
            (12f, 28f, 0.086f), (-46f, 22f, 0.062f), (62f, 12f, 0.064f), (-92f, 32f, 0.064f), (-34f, 60f, 0.054f), (98f, 50f, 0.064f),
            (150f, 24f, 0.066f), (-142f, 26f, 0.072f), (178f, 56f, 0.062f),
        ];
        foreach (var (azimuth, elevation, size) in spots)
        {
            b.Transform = dome.At(azimuth, elevation, -0.006f);
            b.Ellipsoid(Vector3.Zero, new Vector3(size, size, 0.028f), look.HatAccentColor, 9, 4);
        }
    }
}
