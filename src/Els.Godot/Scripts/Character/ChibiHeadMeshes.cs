using System;
using Godot;

namespace Els.Game.Character;

/// <summary>頭・髪・帽子のメッシュ。原点は頭の中心、-Z が正面。髪と帽子は、頭の表面を少し膨らませた面に沿わせて作る。</summary>
internal static class ChibiHeadMeshes
{
    /// <summary>顔テクスチャが覆う幅と高さ(m)。目尻が横髪の際に、口があごのすぐ上に来る大きさにする。</summary>
    private const float FaceWidth = 0.406f;
    private const float FaceHeight = 0.396f;

    /// <summary>顔の絵の中心の高さ。</summary>
    private const float FaceLift = -0.009f;

    /// <summary>あご先へ向けて絵を詰め始める位置。絵の中心から下への距離を、絵の高さに対する割合で表す。</summary>
    private const float ChinEase = 0.2f;

    /// <summary>顔の絵を頭の丸みに巻き付ける割合（0で正面からの平面投影）と、その半径。</summary>
    private const float FaceWrap = 0.2f;
    private const float FaceWrapRadius = 0.172f;

    /// <summary>左右に揺れる髪の付け根（右側）。深くかぶった帽子の縁の下に出す。</summary>
    private static readonly Vector3 TailRoot = new(0.196f, -0.036f, 0.042f);

    private static readonly Color Cream = new("fdf6e8");
    private static readonly Color DarkBrown = new("5a4238");

    /// <summary>水平断面。<paramref name="Front"/> と <paramref name="Back"/> は中心から正面・後ろまでの距離。</summary>
    private readonly record struct Section(float Y, float Width, float Front, float Back);

    /// <summary>頬の下までもっちり丸く、あごが広い U の字に閉じる、おもちのような輪郭。両端は1点に閉じる。</summary>
    private static readonly Section[] HeadProfile =
    [
        new(-0.155f, 0f, 0f, 0f), new(-0.151f, 0.052f, 0.064f, 0.026f), new(-0.14f, 0.093f, 0.107f, 0.056f), new(-0.118f, 0.134f, 0.139f, 0.094f),
        new(-0.09f, 0.163f, 0.157f, 0.127f), new(-0.055f, 0.18f, 0.166f, 0.153f), new(-0.015f, 0.187f, 0.169f, 0.17f), new(0.035f, 0.185f, 0.168f, 0.177f), new(0.08f, 0.17f, 0.157f, 0.166f),
        new(0.12f, 0.142f, 0.133f, 0.141f), new(0.155f, 0.097f, 0.092f, 0.097f), new(0.175f, 0.045f, 0.043f, 0.045f), new(0.18f, 0f, 0f, 0f),
    ];

    /// <summary>断面の角ばり（スーパー楕円の指数。2で楕円）。前面だけ、両目と口が素直に正面を向くよう、角を立てない程度に張らせる。</summary>
    private const float FrontPower = 2.45f;
    private const float BackPower = 2f;

    /// <summary>後ろ髪の束を1周に並べる数と、1束分の角度。</summary>
    private const int HairSides = 16;
    private const float HairStep = 360f / HairSides;

    /// <summary>髪1束を、丸く見えるようさらに割る数。</summary>
    private const int StrandDetail = 4;

    /// <summary>顔を貼る正面の範囲の端の角度と、残りの後頭部を縦に割る数。角度は 0 が正面で、+ が体の右(+X)。</summary>
    private const float FaceEdge = 100f;
    private const int BackSides = 14;

    /// <summary>髪のドームの裾の高さ。前は前髪が、後ろは後ろ髪がここから下を受け持つ。</summary>
    private const float HairlineY = 0.052f;

    private const int FaceSides = 20;
    private const int FaceBands = 26;

    /// <summary>頭の表面の点。</summary>
    /// <param name="inflate">中心から外へ膨らませる割合。</param>
    private static Vector3 HeadPoint(float azimuth, float y, float inflate = 1f) => ProfilePoint(HeadProfile, azimuth, y) * inflate;

    /// <summary>断面を積んだ輪郭の、表面の点。</summary>
    private static Vector3 ProfilePoint(ReadOnlySpan<Section> profile, float azimuth, float y)
    {
        var i = 0;
        while (i < profile.Length - 2 && y > profile[i + 1].Y)
        {
            i++;
        }

        // 前後の断面も使って、断面の間を曲線でつなぐ。半径の2乗を補間すると、あご先と頭頂が尖らず丸く閉じる。
        var from = profile[i];
        var to = profile[i + 1];
        var before = profile[Math.Max(i - 1, 0)];
        var after = profile[Math.Min(i + 2, profile.Length - 1)];
        var t = Mathf.Clamp((y - from.Y) / (to.Y - from.Y), 0f, 1f);
        float Curve(float a, float b, float pre, float post) => Mathf.Sqrt(Mathf.Max(
            Mathf.CubicInterpolateInTime(a * a, b * b, pre * pre, post * post, t, to.Y - from.Y, before.Y - from.Y, after.Y - from.Y), 1e-7f));
        var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(azimuth));
        var width = Curve(from.Width, to.Width, before.Width, after.Width);
        var depth = cos > 0f ? Curve(from.Front, to.Front, before.Front, after.Front) : Curve(from.Back, to.Back, before.Back, after.Back);
        var radius = SuperRadius(sin / width, cos / depth, cos > 0f ? FrontPower : BackPower);
        return new Vector3(radius * sin, y, -radius * cos);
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

    /// <summary>実際の面より少し正面を向く法線。頬の片側へ柔らかく陰らせながら、あごに濃い影が出ないようにする。</summary>
    private static Vector3 GetFaceNormal(Vector3 point) => new Vector3(point.X * 0.95f, (point.Y + 0.03f) * 0.75f, point.Z - 0.06f).Normalized();

    /// <summary>正面からの平面投影に少しだけ丸みを足す。斜めから見ても目鼻が歪みにくい。</summary>
    private static Vector2 ToFaceUv(Vector3 point)
    {
        var across = Mathf.Lerp(point.X, Mathf.Atan2(point.X, -point.Z) * FaceWrapRadius, FaceWrap);

        // 口から下は少し詰めて、大きく開けた口があご先へはみ出さないようにする。
        var up = (point.Y - FaceLift) / FaceHeight;
        up += Mathf.Min(up + ChinEase, 0f) * 0.2f;

        // 正面から見た人の左右に合わせるので、体の右(+X)が画像の左になる。
        return new Vector2(0.5f - (across / FaceWidth), 0.5f - up);
    }

    /// <summary>髪に覆われる後頭部と、髪型ごとの前髪・後ろ髪。</summary>
    public static ArrayMesh BuildHead(ChibiAppearance look)
    {
        var b = LowPolyMeshBuilder.CreateSoft(102, PartKind.Hair);
        for (var ring = 0; ring + 1 < HeadProfile.Length; ring++)
        {
            for (var side = 0; side < BackSides; side++)
            {
                var a0 = Mathf.Lerp(FaceEdge, 360f - FaceEdge, side / (float)BackSides);
                var a1 = Mathf.Lerp(FaceEdge, 360f - FaceEdge, (side + 1f) / BackSides);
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

    /// <summary>頭から髪の表面までのふくらみ。帽子に収めるときは薄く、見せるときはふんわりさせる。</summary>
    private static float GetHairVolume(HatStyle hat) => CoversHair(hat) ? 1.05f : 1.1f;

    /// <summary>頭頂から後頭部へ丸くつながり、襟足で不ぞろいな毛先に割れる髪。</summary>
    private static void BuildHairCap(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var hair = look.HairColor;
        var volume = GetHairVolume(look.Hat);
        ReadOnlySpan<float> heights = [HairlineY, 0.072f, 0.092f, 0.11f, 0.126f, 0.141f, 0.154f, 0.165f, 0.173f, 0.178f, 0.18f];
        const float Step = HairStep / StrandDetail * 2f;
        for (var i = 0; i + 1 < heights.Length; i++)
        {
            for (var a = 0f; a < 360f; a += Step)
            {
                b.Quad(
                    HeadPoint(a, heights[i], volume), HeadPoint(a + Step, heights[i], volume),
                    HeadPoint(a + Step, heights[i + 1], volume), HeadPoint(a, heights[i + 1], volume), hair);
            }
        }

        // 前髪と後ろ髪の間から、こめかみの肌がのぞかないよう埋める。目尻に掛からないよう、前は斜めに切り上げる。
        Vector3 Temple(float a) => HeadPoint(a, Mathf.Lerp(HairlineY, -0.012f, Mathf.Clamp((Mathf.Abs(a) - 45f) / HairStep, 0f, 1f)), volume);
        foreach (var start in (ReadOnlySpan<float>)[-90f, 45f])
        {
            for (var a = start; a < start + 45f; a += Step)
            {
                b.Quad(Temple(a), Temple(a + Step), HeadPoint(a + Step, HairlineY, volume), HeadPoint(a, HairlineY, volume), hair);
            }
        }

        // 後ろ髪の輪郭。ボブは毛先を内へ巻き、ほかは後頭部の丸みから襟足へすぼめる。最後の断面から毛先を尖らせる。
        Section[] nape = look.Hair switch
        {
            HairStyle.Bob => [new(0.005f, 0.211f, 0.19f, 0.202f), new(-0.05f, 0.219f, 0.196f, 0.208f), new(-0.105f, 0.216f, 0.19f, 0.203f), new(-0.15f, 0.196f, 0.168f, 0.18f)],
            HairStyle.Short => [new(0.005f, 0.206f, 0.186f, 0.2f), new(-0.045f, 0.202f, 0.181f, 0.193f), new(-0.09f, 0.186f, 0.168f, 0.169f), new(-0.12f, 0.162f, 0.15f, 0.142f)],
            _ => [new(0.005f, 0.203f, 0.184f, 0.194f), new(-0.045f, 0.198f, 0.178f, 0.184f), new(-0.09f, 0.181f, 0.164f, 0.156f), new(-0.125f, 0.148f, 0.14f, 0.12f)],
        };

        // 毛先の、最後の断面からの長さと、内へすぼめる割合。
        var (tipLength, curl) = look.Hair switch { HairStyle.Bob => (0.034f, 0.84f), HairStyle.Short => (0.036f, 0.92f), _ => (0.036f, 0.86f) };
        var margin = look.Hair == HairStyle.Bob ? 3 : 4;

        // 断面の間も曲線でつなぎ、束ごとに浮き沈みさせて流れを見せる。
        const int RowDetail = 3;
        var strands = (HairSides - (margin * 2)) * StrandDetail;
        var rows = (nape.Length * RowDetail) + 1;
        var points = new Vector3[rows + 3][];
        for (var row = 0; row < points.Length; row++)
        {
            points[row] = new Vector3[strands + 1];
        }

        for (var i = 0; i <= strands; i++)
        {
            var azimuth = (margin * HairStep) + (i * HairStep / StrandDetail);
            var strand = i / (float)StrandDetail;
            var wave = 0.5f - (0.5f * Mathf.Cos(strand * Mathf.Tau));
            for (var row = 0; row < rows; row++)
            {
                var along = row / (float)RowDetail;
                var band = Mathf.Min((int)along, nape.Length - 1);
                Vector3 Knot(int index) => index <= 0
                    ? HeadPoint(azimuth, HairlineY, volume) + (Vector3.Up * (index * -0.05f))
                    : SectionPoint(nape[Mathf.Min(index, nape.Length) - 1], azimuth);
                var point = Knot(band).CubicInterpolate(Knot(band + 1), Knot(band - 1), Knot(band + 2), along - band);
                var groove = 1f - (0.022f * (1f - wave) * along);
                points[row][i] = new Vector3(point.X * groove, point.Y, point.Z * groove);
            }

            // 毛先は1束ごとに長さを変え、束の中央を丸く尖らせて内へ巻く。
            var index = Mathf.Min((int)strand, (strands / StrandDetail) - 1);
            var tip = tipLength * ((index & 1) == 0 ? 1f : 0.6f) * Mathf.Pow(wave, 0.7f);
            for (var row = rows; row < points.Length; row++)
            {
                var t = (row - rows + 1) / 3f;
                var root = points[rows - 1][i];
                var inward = Mathf.Lerp(1f, curl, t * t);
                points[row][i] = new Vector3(root.X * inward, root.Y - (tip * t), root.Z * inward);
            }
        }

        b.Loft(points, _ => hair, closed: false);
    }

    /// <summary>断面の縁の点。</summary>
    /// <param name="inflate">軸から外へ膨らませる割合。</param>
    private static Vector3 SectionPoint(in Section section, float azimuth, float inflate = 1f)
    {
        var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(azimuth));
        var radius = SuperRadius(sin / section.Width, cos / (cos > 0f ? section.Front : section.Back), BackPower) * inflate;
        return new Vector3(radius * sin, section.Y, -radius * cos);
    }

    /// <summary>前髪の束。</summary>
    /// <param name="Azimuth">付け根の向き（度）。</param>
    /// <param name="Width">付け根の幅の半分（度）。</param>
    /// <param name="TipY">毛先の高さ。まぶたの上端は約0.02、瞳の中心は約 -0.05。</param>
    /// <param name="Lift">浮かせる割合。隣の束の上に重ねるときに大きくする。</param>
    private readonly record struct Bang(float Azimuth, float Width, float TipAzimuth, float TipY, float Lift = 0f);

    /// <summary>まぶたの上で軽く分かれる前髪と、頬を左右から包む太い横髪。</summary>
    private static void BuildBangs(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var hair = look.HairColor;

        // 中央の太い束を眉間へ垂らし、左右の束は目尻へ流す。間のすき間からまぶたと上まつ毛を見せる。
        ReadOnlySpan<Bang> bangs = look.Hair switch
        {
            HairStyle.Bob => [new(-52f, 21f, -63f, 0f), new(53f, 21f, 64f, -0.002f), new(27f, 19f, 34f, 0.03f), new(-4f, 24f, -5f, -0.014f, 0.035f), new(17f, 9f, 20f, 0.016f, 0.055f)],
            HairStyle.Short => [new(-52f, 20f, -54f, 0.01f), new(-27f, 19f, -17f, 0.018f, 0.03f), new(53f, 20f, 64f, 0f), new(6f, 23f, 15f, -0.006f, 0.045f), new(33f, 17f, 42f, 0.027f, 0.02f)],
            HairStyle.TwinBuns => [new(-52f, 21f, -63f, 0.004f), new(52f, 21f, 63f, 0.004f), new(-19f, 20f, -28f, 0.026f, 0.02f), new(13f, 22f, 3f, -0.013f, 0.04f)],
            HairStyle.TwinBraids => [new(-52f, 21f, -64f, 0.004f), new(52f, 21f, 64f, 0.004f), new(24f, 20f, 34f, 0.028f, 0.015f), new(-10f, 24f, -3f, -0.008f, 0.045f)],
            _ => [new(-52f, 20f, -63f, 0.002f), new(52f, 21f, 63f, 0.004f), new(-28f, 18f, -34f, 0.026f, 0.015f), new(10f, 25f, 4f, -0.012f, 0.045f), new(-13f, 9f, -17f, 0.014f, 0.055f)],
        };
        foreach (var bang in bangs)
        {
            AddBang(b, bang, CoversHair(look.Hat) ? 0.115f : 0.142f, GetHairVolume(look.Hat), hair);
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
            AddCowlick(b, hair);
        }
    }

    /// <summary>つむじから立ち上がり、片側へくるんと垂れるアホ毛。大小2束を重ねる。</summary>
    private static void AddCowlick(LowPolyMeshBuilder b, Color hair)
    {
        ReadOnlySpan<(float Yaw, float Size)> tufts = [(-20f, 1f), (145f, 0.72f)];

        // ひし形の断面を、角をならして丸い房に見せる。
        var crease = b.Crease;
        b.Crease = 100f;
        foreach (var (yaw, size) in tufts)
        {
            b.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)).Scaled(Vector3.One * size), new Vector3(0f, 0.186f, 0.01f));
            ReadOnlySpan<(Vector2 Center, Vector2 Normal, float Half)> path =
            [
                (new(-0.006f, 0f), new(1f, -0.1f), 0.018f), (new(0.002f, 0.026f), new(0.9f, -0.42f), 0.025f), (new(0.022f, 0.05f), new(0.56f, -0.83f), 0.023f),
                (new(0.052f, 0.059f), new(0f, -1f), 0.015f), (new(0.08f, 0.046f), new(-0.6f, -0.8f), 0.0008f),
            ];
            var rings = new Vector3[path.Length][];
            for (var i = 0; i < path.Length; i++)
            {
                var (center, normal, half) = path[i];
                var across = new Vector3(normal.X, normal.Y, 0f) * half;
                var middle = new Vector3(center.X, center.Y, 0f);
                var depth = new Vector3(0f, 0f, half * 0.6f);
                rings[i] = [middle + across, middle + depth, middle - across, middle - depth];
            }

            b.Loft(rings, _ => hair);
        }

        b.Crease = crease;
        b.AtOrigin();
    }

    /// <summary>髪のドームの表面から生えて厚くふくらみ、毛先へ向かって細く尖る前髪の束。断面はかまぼこ形で、縁は頭の表面まで折り返す。</summary>
    /// <param name="topY">付け根の高さ。</param>
    /// <param name="volume">付け根をなじませる、髪のドームのふくらみ。</param>
    private static void AddBang(LowPolyMeshBuilder b, in Bang bang, float topY, float volume, Color color)
    {
        // Edge と Ridge は、ドームの表面から束の両脇と中央の峰までの浮き。付け根はドームの中に沈める。
        ReadOnlySpan<(float Drop, float Width, float Edge, float Ridge, float Lift)> sections =
            [(0f, 0.7f, -0.05f, -0.032f, 0f), (0.24f, 0.92f, -0.016f, 0.016f, 0.5f), (0.52f, 1f, 0.004f, 0.05f, 1f), (0.77f, 0.68f, 0f, 0.044f, 1f), (1f, 0f, -0.012f, 0.012f, 0.8f)];
        const int RowDetail = 3;
        const int Across = 8;
        var rings = new Vector3[((sections.Length - 1) * RowDetail) + 1][];
        for (var row = 0; row < rings.Length; row++)
        {
            var band = Mathf.Min(row / RowDetail, sections.Length - 2);
            var t = (row / (float)RowDetail) - band;
            var (from, to) = (sections[band], sections[band + 1]);
            var (before, after) = (sections[Math.Max(band - 1, 0)], sections[Math.Min(band + 2, sections.Length - 1)]);
            float Curve(float a, float b, float pre, float post) => Mathf.CubicInterpolate(a, b, pre, post, t);
            var drop = Mathf.Lerp(from.Drop, to.Drop, t);
            var half = bang.Width * Mathf.Max(Curve(from.Width, to.Width, before.Width, after.Width), 0.01f);
            var edge = Curve(from.Edge, to.Edge, before.Edge, after.Edge);
            var ridge = Curve(from.Ridge, to.Ridge, before.Ridge, after.Ridge);
            var surface = volume + (bang.Lift * Curve(from.Lift, to.Lift, before.Lift, after.Lift));

            // 毛先は額へ向けて少し巻き込む。
            surface = Mathf.Lerp(surface, 1.02f, 0.45f * Mathf.SmoothStep(0.7f, 1f, drop));
            var azimuth = Mathf.Lerp(bang.Azimuth, bang.TipAzimuth, drop * drop);
            var y = Mathf.Lerp(topY, bang.TipY, drop);
            rings[row] = new Vector3[Across + 3];
            for (var i = 0; i <= Across; i++)
            {
                var x = (i * 2f / Across) - 1f;
                rings[row][i + 1] = HeadPoint(azimuth + (half * x), y, surface + Mathf.Lerp(edge, ridge, Mathf.Sqrt(1f - (x * x * 0.999f))));
            }

            rings[row][0] = HeadPoint(azimuth - (half * 0.94f), y, 1.01f);
            rings[row][^1] = HeadPoint(azimuth + (half * 0.94f), y, 1.01f);
        }

        b.Loft(rings, _ => color, closed: false);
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
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 121 : 122, PartKind.Hair);
        var hair = look.HairColor;
        switch (look.Hair)
        {
            case HairStyle.TwinTails:
                // 髪留めの玉と、外へ広がりながら落ちる長い房。先は3つに割れる。
                b.Part = PartKind.Gloss;
                b.Icosphere(new Vector3(side * 0.018f, 0.008f, 0f), Vector3.One * 0.04f, look.ShoeColor);
                b.Part = PartKind.Hair;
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

                b.Part = PartKind.Felt;
                b.At(new Vector3(side * 0.064f, y + 0.004f, 0f));
                b.Loft(7, look.ShoeColor, [new(0.014f, 0.028f, 0.03f), new(-0.014f, 0.028f, 0.03f)]);
                foreach (var wing in (ReadOnlySpan<int>)[-1, 1])
                {
                    b.At(new Vector3(side * 0.064f, y + 0.004f, -0.026f), new Vector3(0f, 0f, wing * 14f));
                    b.Plate([new(0f, -0.006f), new(wing * 0.042f, -0.022f), new(wing * 0.042f, 0.022f), new(0f, 0.006f)], 0.014f, look.ShoeColor);
                }

                b.Part = PartKind.Hair;
                b.At(new Vector3(side * 0.064f, y, 0f));
                b.Loft(6, hair, [new(-0.008f, 0.018f, 0.02f), new(-0.05f, 0.036f, 0.034f), new(-0.092f, 0.001f, 0.001f, side * 0.014f)]);
                b.AtOrigin();
                break;
            case HairStyle.TwinBuns:
                // 魔女帽の下がったツバを、下から突き抜けない高さに収める。
                b.Icosphere(new Vector3(side * 0.07f, look.Hat == HatStyle.Witch ? -0.014f : 0.006f, 0f), new Vector3(0.094f, 0.096f, 0.092f), hair);
                b.Part = PartKind.Felt;
                b.Loft(8, look.ShoeColor, [new(-0.02f, 0.02f, 0.05f, side * -0.018f), new(0.04f, 0.02f, 0.05f, side * -0.018f)]);
                break;
            case HairStyle.Bob:
                // 頬にかかり、毛先を内へ巻く横髪。上端は髪のドームに沈める。
                b.Loft(6, hair,
                [
                    new(0.03f, 0.006f, 0.02f, side * -0.012f), new(-0.02f, 0.019f, 0.05f, side * 0.003f, -0.004f), new(-0.095f, 0.027f, 0.062f, side * 0.012f, -0.012f),
                    new(-0.16f, 0.025f, 0.056f, side * 0.002f, -0.02f), new(-0.2f, 0.004f, 0.012f, side * -0.022f, -0.042f),
                ]);
                break;
            default:
                b.Loft(5, hair, [new(0.025f, 0.006f, 0.018f, side * -0.012f), new(-0.04f, 0.02f, 0.042f, side * 0.006f), new(-0.112f, 0.001f, 0.001f, side * 0.018f, 0.024f)]);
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
        var b = LowPolyMeshBuilder.CreateSoft(141, PartKind.Felt);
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
    /// <param name="Power">上から見た角ばり。2 で円、大きくすると角丸の四角に近づく。</param>
    private readonly record struct Dome(float Base, float Width, float Height, float Droop, float Taper = 0.66f, float Power = 2.05f)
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

    private const int HatSides = 36;

    /// <summary>ドームに合わせて縁を曲げながら、断面を積む。</summary>
    private static void AddHatRings(LowPolyMeshBuilder b, in Dome dome, Color color, ReadOnlySpan<Ring> rings)
    {
        rings = b.Refine(rings);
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
    /// <param name="stripe">ドームへ1段おきに入れる縞の色。null なら無地。</param>
    private static void AddDome(LowPolyMeshBuilder b, in Dome dome, Color color, Color rim, float rimHeight, Color? stripe = null)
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
            rings[i + 4] = new(dome.Base + (dome.Height * Mathf.Sin(elevation)), radius, radius, Color: i % 2 == 1 ? stripe : null);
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
        b.Part = PartKind.Knit;
        var dome = new Dome(0.045f, 0.238f, 0.31f, 0.032f);
        var dark = Shade(look.HatColor);
        var wool = look.HatColor.Lerp(look.HatAccentColor, 0.25f);
        AddDome(b, dome, wool, dark, 0.115f, look.HatColor.Lerp(look.HatAccentColor, 0.62f));
        AddCuff(b, dome, look.HatAccentColor.Lerp(look.HatColor, 0.3f), look.HatAccentColor.Lerp(Cream, 0.6f), dark, 0.257f, 0.012f, 0.112f);

        // ふっくらした三角の大きな耳。内側に濃い色のフェルトを重ねる。
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.122f, 0.235f, 0.01f), new Vector3(2f, side * -12f, side * -17f));
            b.Part = PartKind.Knit;
            b.Loft(8, wool,
            [
                new(0f, 0.116f, 0.076f), new(0.08f, 0.09f, 0.058f, side * 0.002f), new(0.16f, 0.053f, 0.036f, side * 0.007f), new(0.215f, 0.024f, 0.018f, side * 0.012f), new(0.234f, 0.003f, 0.003f, side * 0.014f),
            ], 0.9f);
            b.Part = PartKind.Felt;
            b.Loft(8, dark,
            [
                new(0.03f, 0.004f, 0.004f, 0f, -0.066f), new(0.04f, 0.05f, 0.012f, 0f, -0.064f), new(0.09f, 0.046f, 0.012f, side * 0.003f, -0.049f),
                new(0.15f, 0.025f, 0.01f, side * 0.007f, -0.032f), new(0.186f, 0.003f, 0.003f, side * 0.01f, -0.022f),
            ]);
        }
    }

    private static void BuildBeret(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // 額を締めるバンドから横へ大きく張り出し、どんぐりの傘のようにふっくら盛り上がる。
        var dome = new Dome(0.03f, 0.3f, 0.4f, 0.03f);
        var band = look.HatAccentColor;
        AddHatRings(b, dome, look.HatColor,
        [
            new(0.05f, 0.2f, 0.2f, Color: band), new(0.03f, 0.214f, 0.212f, Color: band), new(0.034f, 0.232f, 0.23f, Color: band),
            new(0.1f, 0.262f, 0.258f, Color: band.Lerp(look.HatColor, 0.15f)), new(0.162f, 0.302f, 0.296f), new(0.225f, 0.306f, 0.3f), new(0.3f, 0.272f, 0.266f),
            new(0.365f, 0.196f, 0.192f), new(0.408f, 0.11f, 0.108f), new(0.424f, 0.01f, 0.01f),
        ]);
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
            b.Part = PartKind.Gloss;
            b.Icosphere(Vector3.Zero, new Vector3(0.024f, 0.03f, 0.018f), DarkBrown);
            b.Part = PartKind.Felt;
        }

        // 前へ突き出た、もっちり大きな鼻先。
        b.Transform = dome.At(0f, 21f);
        b.Ellipsoid(Vector3.Zero, new Vector3(0.098f, 0.068f, 0.058f), look.HatAccentColor, 12, 6);
        b.Part = PartKind.Gloss;
        b.Icosphere(new Vector3(0f, 0.034f, -0.046f), new Vector3(0.034f, 0.024f, 0.02f), DarkBrown);
    }

    private static void BuildPomBeanie(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        b.Part = PartKind.Knit;
        var dome = new Dome(0.045f, 0.268f, 0.318f, 0.034f);
        AddDome(b, dome, look.HatColor, look.HatAccentColor, 0.112f);
        AddCuff(b, dome, look.HatAccentColor, look.HatColor.Lightened(0.4f), look.HatAccentColor, 0.28f, 0.004f, 0.116f);

        // 大小の球を重ねた、もこもこのポンポン。
        b.At(new Vector3(0f, 0.435f, 0.006f));
        b.Part = PartKind.Felt;
        b.Wobble = 0.004f;
        b.Icosphere(Vector3.Zero, Vector3.One * 0.108f, look.HatColor);
        b.Wobble = 0f;
    }

    /// <summary>宝石をはめた黄金の帯から、先に真珠の付いた山が立つ王冠。中には帽子の色のふっくらした布を入れる。</summary>
    private static void BuildCrown(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        const int Peaks = 6;
        const float Base = 0.12f;
        var gold = new Color("ffcb45");
        var shade = new Color("dd8f2a");
        b.Part = PartKind.Metal;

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
        b.Part = PartKind.Felt;
        b.Ellipsoid(new Vector3(0f, Base + 0.05f, 0f), new Vector3(0.18f, 0.085f, 0.17f), look.HatColor, 10, 6);
        b.Part = PartKind.Gloss;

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
        Vector3[] Edge(float offset, float r) => GetCrownRing(36, _ => y + offset, _ => r);
        b.Loft([Edge(-height * 0.5f, radius - 0.012f), Edge(-height * 0.35f, radius + 0.004f), Edge(height * 0.35f, radius + 0.004f), Edge(height * 0.5f, radius - 0.012f)], _ => color);
    }

    /// <summary>波打つ大きなツバと、途中でくたっと折れ曲がった先端の魔女帽。リボンに星のバックルを付ける。</summary>
    private static void BuildWitchHat(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        var cloth = Shade(look.HatColor, 0.3f);
        var lining = Shade(look.HatColor, 0.48f);
        var ribbon = look.HatAccentColor.Lerp(look.LaceColor, 0.45f);

        // ツバ。前後は少し上へ反らせて顔を見せ、左右は下げる。
        const int Sides = 40;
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
        b.Loft(12, cloth,
        [
            new(0.085f, 0.232f, 0.224f, Color: ribbon), new(0.15f, 0.226f, 0.216f), new(0.156f, 0.216f, 0.207f), new(0.24f, 0.18f, 0.172f, 0.006f, 0.012f),
            new(0.262f, 0.184f, 0.176f, 0.01f, 0.016f), new(0.35f, 0.126f, 0.12f, 0.024f, 0.034f), new(0.37f, 0.128f, 0.122f, 0.03f, 0.038f),
            new(0.45f, 0.08f, 0.078f, 0.07f, 0.056f),
        ]);

        // 折れた先端は、横倒しにして継ぐ。
        b.At(new Vector3(0.066f, 0.44f, 0.054f), new Vector3(8f, 0f, -62f));
        b.Loft(8, cloth, [new(-0.02f, 0.074f, 0.074f), new(0.05f, 0.064f, 0.062f), new(0.115f, 0.042f, 0.042f, 0.012f), new(0.2f, 0.004f, 0.004f, 0.05f)]);
        b.AtOrigin();
        b.Glowing = true;
        var star = new Color("ffd95a");
        b.Icosphere(new Vector3(0.262f, 0.496f, 0.076f), Vector3.One * 0.027f, star, 0);
        b.Glowing = false;

        // 正面の星のバックルと、ツバの上に散らした小さな星。
        b.Part = PartKind.Metal;
        b.At(new Vector3(0f, 0.17f, -0.21f), new Vector3(20f, 0f, 0f));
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
        const int Segments = 40;
        const int Sides = 12;
        const float Y = 0.3f;
        const float Radius = 0.17f;
        const float Thickness = 0.026f;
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

        b.Loft(rings, band => band % 10 < 2 ? new Color("ffd768") : new Color("f2b02e"));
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
