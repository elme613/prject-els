using System;
using Godot;

namespace Els.Game.Character;

/// <summary>首から下の部品（胴体・服・腕・手・脚・靴）のメッシュ。各メッシュは対応する関節を原点とし、-Z が正面。</summary>
internal static class ChibiBodyMeshes
{
    /// <summary>肩から肘、肘から手首までの長さ。</summary>
    public const float UpperArmLength = 0.135f;
    public const float LowerArmLength = 0.13f;

    /// <summary>股関節から膝、膝から足首までの長さ。</summary>
    public const float UpperLegLength = 0.215f;
    public const float LowerLegLength = 0.26f;

    /// <summary>靴の原点（靴底）から足首までの高さ。</summary>
    public const float AnkleY = 0.18f;

    /// <summary>胴体と服に掛ける拡大率。前後を薄くして、大きな頭と靴に対して華奢に見せる。</summary>
    public static readonly Vector3 TorsoScale = new(1f, 0.99f, 0.92f);

    /// <summary>スカートが揺れる支点（ウエスト）の高さ。</summary>
    public const float WaistY = 0.1f;

    private static readonly Color Buckle = new("fffaf0");
    private static readonly Color Leather = new("6d4a3a");

    private static Color Darker(Color color, float amount = 0.16f)
    {
        color.ToHsv(out var h, out var s, out var v);
        return Color.FromHsv(h, Mathf.Min(s * 1.12f, 1f), v * (1f - amount));
    }

    private static Color Lighter(Color color, float amount) => color.Lerp(new Color("fff8ec"), amount);

    /// <summary>胴体と上着。原点は股関節の中央、首の付け根は y≒0.26。</summary>
    public static ArrayMesh BuildTorso(ChibiAppearance look)
    {
        var b = LowPolyMeshBuilder.CreateSoft(11, PartKind.Felt, TorsoScale);
        b.Part = PartKind.Skin;
        b.Loft(8, look.SkinColor,
        [
            new(0f, 0.062f, 0.05f), new(0.08f, 0.051f, 0.043f), new(0.13f, 0.052f, 0.044f), new(0.18f, 0.06f, 0.048f), new(0.222f, 0.064f, 0.042f),
            new(0.246f, 0.034f, 0.032f), new(0.32f, 0.03f, 0.03f),
        ]);
        b.Part = PartKind.Felt;
        switch (look.Outfit)
        {
            case OutfitStyle.FlareDress:
                BuildFlareDress(b, look);
                break;
            case OutfitStyle.HoodieShorts:
                BuildHoodie(b, look);
                break;
            case OutfitStyle.PleatedSkirt:
                BuildPleatedSkirt(b, look);
                break;
            case OutfitStyle.MageCloak:
                BuildMageCloak(b, look);
                break;
            default:
                BuildCardigan(b, look);
                break;
        }

        return b.Build();
    }

    private static void BuildFlareDress(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildSpats(b, look);
        b.Loft(8, look.TopColor,
            [new(0.09f, 0.062f, 0.054f), new(0.15f, 0.061f, 0.053f), new(0.215f, 0.07f, 0.05f), new(0.245f, 0.042f, 0.039f)], capped: false);

        // 小さな白い丸襟は左右2枚。胸元で少し開く。
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.006f, 0.24f, -0.041f), new Vector3(34f, side * -26f, side * 8f));
            b.Plate(
                [new(side * 0.001f, 0.014f), new(side * 0.044f, 0.016f), new(side * 0.051f, -0.008f), new(side * 0.036f, -0.026f), new(side * 0.014f, -0.026f), new(side * 0.002f, -0.01f)],
                0.011f, Buckle);
        }

        b.AtOrigin();
    }

    private static void BuildHoodie(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildShortsPelvis(b, look);
        var top = look.TopColor;
        var shade = Darker(top, 0.1f);

        // 裾のリブですぼまり、その上がふんわりふくらむクロップド丈。
        b.Loft(8, top,
        [
            new(0.054f, 0.08f, 0.069f), new(0.062f, 0.097f, 0.083f), new(0.11f, 0.091f, 0.078f),
            new(0.18f, 0.076f, 0.064f), new(0.222f, 0.064f, 0.05f), new(0.25f, 0.043f, 0.042f),
        ]);
        b.Part = PartKind.Knit;
        b.Loft(8, shade, [new(0.028f, 0.076f, 0.065f), new(0.031f, 0.084f, 0.073f), new(0.045f, 0.088f, 0.077f), new(0.06f, 0.088f, 0.076f)]);
        b.Part = PartKind.Felt;

        // 首の後ろに垂れたフードと、前をぐるりと囲む襟ぐり。
        b.Loft(8, shade, [new(0.214f, 0.064f, 0.062f, Z: 0.01f), new(0.238f, 0.078f, 0.076f, Z: 0.014f), new(0.264f, 0.056f, 0.054f, Z: 0.01f)], capped: false);
        b.At(new Vector3(0f, 0.2f, 0.07f), new Vector3(24f, 0f, 0f));
        b.Ellipsoid(Vector3.Zero, new Vector3(0.06f, 0.06f, 0.034f), top, 8, 4);

        // 大きめのカンガルーポケットと、白い紐。
        b.At(new Vector3(0f, 0.094f, -0.068f), new Vector3(6f, 0f, 0f));
        b.Plate([new(-0.054f, -0.03f), new(0.054f, -0.03f), new(0.054f, -0.004f), new(0.032f, 0.03f), new(-0.032f, 0.03f), new(-0.054f, -0.004f)], 0.017f, shade);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.017f, 0.198f, -0.07f), new Vector3(-16f, 0f, side * 5f));
            b.Box(Vector3.Zero, new Vector3(0.008f, 0.062f, 0.008f), Buckle);
        }

        b.AtOrigin();
    }

    private static void BuildPleatedSkirt(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildCropTop(b, look.TopColor);
        BuildTag(b, look.BottomColor.Lerp(new Color("f0b429"), 0.6f));
        BuildSpats(b, look);
        BuildBelt(b, 0.082f, 0.066f, 0.058f, look.BottomColor.Lerp(new Color("c07f1c"), 0.62f));
    }

    /// <summary>おへその見える短い丈のトップス。肩を出し、首の後ろで吊る。</summary>
    private static void BuildCropTop(LowPolyMeshBuilder b, Color color) =>
        b.Loft(8, color,
        [
            new(0.142f, 0.059f, 0.05f, Color: Darker(color)), new(0.155f, 0.062f, 0.052f), new(0.196f, 0.067f, 0.054f),
            new(0.222f, 0.056f, 0.047f), new(0.252f, 0.036f, 0.035f),
        ], capped: false);

    /// <summary>胸元に下げた、差し色のタグ。</summary>
    private static void BuildTag(LowPolyMeshBuilder b, Color color)
    {
        b.Part = PartKind.Gloss;
        b.At(new Vector3(0.006f, 0.182f, -0.052f), new Vector3(-6f, 0f, -5f));
        b.Box(Vector3.Zero, new Vector3(0.03f, 0.046f, 0.014f), color, 0.003f);
        b.Box(new Vector3(0.008f, 0.022f, 0f), new Vector3(0.036f, 0.014f, 0.017f), Darker(color, 0.1f));
        b.Box(new Vector3(0f, 0.002f, -0.006f), new Vector3(0.013f, 0.013f, 0.006f), Darker(color, 0.5f));
        b.Part = PartKind.Felt;
        b.AtOrigin();
    }

    /// <summary>脚の動きに合わせて揺れるスカート。原点は胴体と同じ。スカートのない服では空のメッシュを返す。</summary>
    public static ArrayMesh BuildSkirt(ChibiAppearance look)
    {
        var b = LowPolyMeshBuilder.CreateSoft(12, PartKind.Felt, TorsoScale);
        switch (look.Outfit)
        {
            case OutfitStyle.FlareDress:
                // 胸下から裾まで、折れ目なくまっすぐ広がる台形。
                b.Loft(9, look.TopColor,
                    [new(-0.062f, 0.141f, 0.132f, Color: look.BottomColor), new(-0.044f, 0.133f, 0.124f), new(0.03f, 0.1f, 0.09f), new(0.112f, 0.0625f, 0.0545f)],
                    capped: false);
                break;
            case OutfitStyle.PleatedSkirt:
                BuildPleats(b, look);
                break;
            case OutfitStyle.MageCloak:
                // 裾を金で縁取り、星をちりばめたワンピースのスカート。
                b.Loft(10, GetRobeColor(look),
                [
                    new(-0.072f, 0.152f, 0.136f, Color: StarGold), new(-0.056f, 0.148f, 0.132f), new(0.02f, 0.108f, 0.096f), new(0.112f, 0.0625f, 0.0545f),
                ], capped: false);
                foreach (var (x, y, size) in (ReadOnlySpan<(float, float, float)>)[(0.045f, 0.008f, 0.021f), (-0.05f, -0.02f, 0.025f), (0f, 0.046f, 0.016f)])
                {
                    b.At(new Vector3(x, y, -0.103f + (y * 0.45f) + (Mathf.Abs(x) * 0.42f)), new Vector3(26f, x * -420f, x * 200f));
                    ChibiHeadMeshes.AddStar(b, size, 0.008f, StarGold);
                }

                b.AtOrigin();
                break;
        }

        return b.Build();
    }

    private static void BuildPleats(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // 山と谷を交互に並べた、幅の広いひだ。
        const int Points = 22;
        ReadOnlySpan<Ring> profile = [new(0.072f, 0.068f, 0.06f), new(0.03f, 0.102f, 0.094f), new(-0.048f, 0.146f, 0.138f), new(-0.062f, 0.151f, 0.143f)];
        var rings = new Vector3[profile.Length][];
        for (var i = 0; i < profile.Length; i++)
        {
            rings[i] = LowPolyMeshBuilder.CreateRing(Points, profile[i]);
            for (var p = 0; p < Points; p += 2)
            {
                var valley = 1f - (0.11f * Mathf.Min(i, 2) / 2f);
                rings[i][p] = new Vector3(rings[i][p].X * valley, rings[i][p].Y, rings[i][p].Z * valley);
            }
        }

        var hem = Darker(look.BottomColor, 0.1f);
        b.Crease = 40f;
        b.Loft(rings, band => band == 2 ? hem : look.BottomColor);
    }

    private static void BuildCardigan(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildShortsPelvis(b, look);
        BuildBelt(b, 0.068f, 0.066f, 0.058f, look.LaceColor);
        BuildCropTop(b, Darker(look.TopColor, 0.22f));
        BuildTag(b, look.LaceColor);

        // 前を大きく開けた、おへその上までの短いカーディガン。正面に隙間を残した断面をつなぐ。
        const int Points = 9;
        ReadOnlySpan<(float Y, float Rx, float Rz, float Gap)> profile =
            [(0.118f, 0.078f, 0.07f, 58f), (0.136f, 0.08f, 0.071f, 54f), (0.19f, 0.074f, 0.063f, 46f), (0.222f, 0.068f, 0.053f, 44f), (0.252f, 0.042f, 0.041f, 52f)];
        var rings = new Vector3[profile.Length][];
        for (var i = 0; i < profile.Length; i++)
        {
            var (y, rx, rz, gap) = profile[i];
            rings[i] = new Vector3[Points];
            for (var p = 0; p < Points; p++)
            {
                var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(Mathf.Lerp(gap, 360f - gap, p / (Points - 1f))));
                rings[i][p] = new Vector3(rx * sin, y, -rz * cos);
            }
        }

        var trim = Lighter(look.TopColor, 0.16f);
        b.Loft(rings, band => band == 0 ? trim : look.TopColor, closed: false);

        // 前立て。
        foreach (var side in (ReadOnlySpan<int>)[1, -1])
        {
            var edge = side > 0 ? 0 : Points - 1;
            for (var i = 0; i + 1 < profile.Length; i++)
            {
                var from = rings[i][edge];
                var to = rings[i + 1][edge];
                var outward = new Vector3(side * 0.004f, 0f, -0.007f);
                var across = new Vector3(side * 0.013f, 0f, 0.004f);
                b.Quad(from + outward - (across * 0.4f), to + outward - (across * 0.4f), to + outward + across, from + outward + across, trim);
            }
        }
    }

    private static readonly Color StarGold = new("ffd465");

    /// <summary>マントの中に着るワンピースの色。マントが映えるよう、明るく寄せる。</summary>
    private static Color GetRobeColor(ChibiAppearance look) => Lighter(look.BottomColor, 0.42f);

    /// <summary>金の縁取りと星の付いた長いマントと、その下のワンピース。スカートは <see cref="BuildSkirt"/> が作る。</summary>
    private static void BuildMageCloak(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildSpats(b, look);
        var robe = GetRobeColor(look);
        b.Loft(8, robe, [new(0.09f, 0.062f, 0.054f), new(0.15f, 0.061f, 0.053f), new(0.215f, 0.07f, 0.05f), new(0.245f, 0.042f, 0.039f)], capped: false);
        BuildBelt(b, 0.105f, 0.064f, 0.056f, look.LaceColor);

        // 背中から裾へ大きく広がるマント。腕を通すため、下へ行くほど前を大きく開ける。外側の布と裏地の2枚を重ねる。
        var cloak = Darker(look.TopColor, 0.12f);
        var lining = Lighter(look.LaceColor, 0.3f);
        ReadOnlySpan<(float Y, float Rx, float Rz, float Gap)> profile =
        [
            (-0.235f, 0.205f, 0.235f, 98f), (-0.212f, 0.2f, 0.228f, 98f), (-0.09f, 0.168f, 0.178f, 97f), (0.05f, 0.132f, 0.125f, 95f),
            (0.15f, 0.108f, 0.09f, 88f), (0.21f, 0.094f, 0.07f, 62f), (0.246f, 0.06f, 0.056f, 42f), (0.262f, 0.05f, 0.05f, 40f),
        ];
        const int Points = 13;
        foreach (var isLining in (ReadOnlySpan<bool>)[false, true])
        {
            var rings = new Vector3[profile.Length][];
            for (var i = 0; i < profile.Length; i++)
            {
                var (y, rx, rz, gap) = profile[i];
                rings[i] = new Vector3[Points];
                for (var p = 0; p < Points; p++)
                {
                    // 裾ほど深く波打つ、縦のひだ。
                    var fold = (p % 2 == 0 ? 1f : 0.93f) - (isLining ? 0.045f : 0f);
                    var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(Mathf.Lerp(gap, 360f - gap, p / (Points - 1f))));
                    var depth = Mathf.Lerp(1f, fold, y < 0.1f ? 1f : 0.4f);
                    rings[i][p] = new Vector3(rx * sin * depth, y, (-rz * cos * depth) + 0.004f);
                }
            }

            b.Loft(rings, band => isLining ? lining : band is 0 or 6 ? StarGold : cloak, closed: false);
            if (isLining)
            {
                continue;
            }

            // 前の縁を、肩から裾まで金の細い帯で縁取る。
            foreach (var edge in (ReadOnlySpan<int>)[0, Points - 1])
            {
                for (var i = 0; i + 1 < profile.Length; i++)
                {
                    var (from, to) = (rings[i][edge], rings[i + 1][edge]);
                    var (fromIn, toIn) = (rings[i][edge == 0 ? 1 : Points - 2], rings[i + 1][edge == 0 ? 1 : Points - 2]);
                    var lift = new Vector3(Mathf.Sign(from.X) * 0.004f, 0f, -0.004f);
                    b.Quad(from + lift, to + lift, to.Lerp(toIn, 0.3f) + lift, from.Lerp(fromIn, 0.3f) + lift, StarGold);
                }
            }
        }

        // 背中の大きな星と、まわりの小さな星。+Z を向けて貼る。
        foreach (var (x, y, z, size) in (ReadOnlySpan<(float, float, float, float)>)[(0f, 0.02f, 0.146f, 0.05f), (0.075f, -0.09f, 0.178f, 0.026f), (-0.07f, -0.13f, 0.196f, 0.031f), (0.055f, 0.105f, 0.104f, 0.02f), (0.01f, -0.165f, 0.218f, 0.021f)])
        {
            b.At(new Vector3(x, y, z), new Vector3(20f, 180f + (x * 260f), x * 160f));
            ChibiHeadMeshes.AddStar(b, size, 0.012f, StarGold);
        }

        // 胸元で留める、宝石をはめた星のブローチ。
        b.At(new Vector3(0f, 0.214f, -0.056f), new Vector3(-14f, 0f, 0f));
        ChibiHeadMeshes.AddStar(b, 0.033f, 0.012f, StarGold);
        b.Glowing = true;
        b.Icosphere(new Vector3(0f, 0f, -0.013f), new Vector3(0.012f, 0.012f, 0.008f), new Color("6fd8ff"), 0);
        b.Glowing = false;
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.03f, 0.226f, -0.05f), new Vector3(0f, side * -20f, side * 24f));
            b.Box(Vector3.Zero, new Vector3(0.05f, 0.012f, 0.01f), StarGold);
        }

        b.AtOrigin();
    }

    private static void BuildShortsPelvis(LowPolyMeshBuilder b, ChibiAppearance look) =>
        b.Loft(8, look.BottomColor, [new(-0.072f, 0.018f, 0.038f), new(-0.046f, 0.052f, 0.054f), new(-0.014f, 0.08f, 0.07f), new(0.03f, 0.074f, 0.066f), new(0.076f, 0.062f, 0.056f)]);

    /// <summary>脚を高く上げても安心な、スカートの下の短いスパッツ。</summary>
    private static void BuildSpats(LowPolyMeshBuilder b, ChibiAppearance look) =>
        b.Loft(8, SpatsColor(look), [new(-0.04f, 0.044f, 0.046f), new(-0.012f, 0.072f, 0.06f), new(0.03f, 0.064f, 0.056f), new(0.076f, 0.053f, 0.048f)]);

    private static Color SpatsColor(ChibiAppearance look) => Darker(look.BottomColor, 0.45f);

    /// <summary>太めのベルトと、白い四角のバックル。両脇にベルト通しを付ける。</summary>
    private static void BuildBelt(LowPolyMeshBuilder b, float y, float rx, float rz, Color color)
    {
        b.Part = PartKind.Leather;
        b.Loft(8, color, [new(y - 0.016f, rx + 0.006f, rz + 0.006f), new(y + 0.016f, rx + 0.003f, rz + 0.003f)]);
        BuildBuckleFrame(b, new Vector3(0f, y, -rz - 0.007f), 0.05f, 0.042f, 0.011f, 0.012f);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * (rx * 0.68f), y, -rz * 0.8f), new Vector3(0f, side * -36f, 0f));
            b.Box(Vector3.Zero, new Vector3(0.011f, 0.04f, 0.012f), Darker(color, 0.25f));
        }

        b.Part = PartKind.Felt;
        b.AtOrigin();
    }

    /// <summary>参考キャラの目印になっている、白い四角のバックル。</summary>
    private static void BuildBuckleFrame(LowPolyMeshBuilder b, Vector3 center, float width, float height, float bar, float depth)
    {
        var x = (width - bar) * 0.5f;
        var y = (height - bar) * 0.5f;
        var part = b.Part;
        b.Part = PartKind.Metal;
        b.Box(center + new Vector3(0f, y, 0f), new Vector3(width, bar, depth), Buckle);
        b.Box(center - new Vector3(0f, y, 0f), new Vector3(width, bar, depth), Buckle);
        b.Box(center + new Vector3(x, 0f, 0f), new Vector3(bar, height, depth), Buckle);
        b.Box(center - new Vector3(x, 0f, 0f), new Vector3(bar, height, depth), Buckle);
        b.Part = part;
    }

    /// <summary>肩を原点に -Y へ伸びる二の腕と袖。</summary>
    public static ArrayMesh BuildUpperArm(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 21 : 22, PartKind.Felt);
        b.Part = PartKind.Skin;
        b.Loft(8, look.SkinColor, [new(0.022f, 0.008f, 0.009f), new(0.015f, 0.0175f, 0.019f), new(0.001f, 0.0245f, 0.0255f), new(-0.02f, 0.0265f, 0.0265f), new(-UpperArmLength, ElbowRadius, ElbowRadius)]);
        b.Part = PartKind.Felt;
        var top = look.TopColor;
        switch (look.Outfit)
        {
            case OutfitStyle.FlareDress:
                // ちょうちん袖。
                b.Loft(7, top, [new(0.026f, 0.014f, 0.016f), new(0.014f, 0.036f, 0.038f), new(-0.026f, 0.047f, 0.047f), new(-0.056f, 0.034f, 0.034f)]);
                break;
            case OutfitStyle.MageCloak:
                b.Loft(7, GetRobeColor(look),
                [
                    new(0.026f, 0.014f, 0.016f), new(0.014f, 0.034f, 0.036f), new(-0.03f, 0.042f, 0.042f), new(-0.062f, 0.048f, 0.048f, Color: StarGold),
                    new(-0.076f, 0.049f, 0.049f),
                ]);
                break;
            case OutfitStyle.CardiganShorts:
                b.Loft(7, top,
                [
                    new(0.024f, 0.014f, 0.016f), new(0.012f, 0.032f, 0.034f), new(-0.05f, 0.037f, 0.037f, Color: Lighter(top, 0.16f)),
                    new(-0.053f, 0.041f, 0.041f, Color: Lighter(top, 0.16f)), new(-0.072f, 0.04f, 0.04f),
                ]);
                break;
            case OutfitStyle.HoodieShorts:
                b.Loft(6, top, [new(0.024f, 0.014f, 0.016f), new(0.01f, 0.033f, 0.035f), new(-0.07f, 0.034f, 0.034f), new(-UpperArmLength, SleeveElbow, SleeveElbow)]);
                break;
        }

        return b.Build();
    }

    private const float ElbowRadius = 0.021f;

    /// <summary>肘を通る長袖の太さ。</summary>
    private const float SleeveElbow = 0.034f;

    /// <summary>曲げたときに二の腕と前腕の隙間を埋める、丸い肘。</summary>
    public static ArrayMesh BuildElbow(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 23 : 24, PartKind.Felt);
        if (look.Outfit == OutfitStyle.HoodieShorts)
        {
            b.Icosphere(Vector3.Zero, Vector3.One * (SleeveElbow * 1.04f), look.TopColor);
        }
        else
        {
            b.Part = PartKind.Skin;
            b.Icosphere(Vector3.Zero, Vector3.One * (ElbowRadius * 1.02f), look.SkinColor, 2);
        }

        return b.Build();
    }

    /// <summary>肘を原点に -Y へ伸びる前腕と袖口。</summary>
    public static ArrayMesh BuildLowerArm(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 25 : 26, PartKind.Felt);
        b.Part = PartKind.Skin;
        b.Loft(8, look.SkinColor, [new(0f, ElbowRadius, ElbowRadius), new(-0.045f, 0.0225f, 0.0225f), new(-LowerArmLength, 0.0175f, 0.0175f)]);
        b.Part = PartKind.Felt;
        if (look.Outfit == OutfitStyle.HoodieShorts)
        {
            // 手首へ向けてゆったり広がり、リブですぼまる袖。
            var top = look.TopColor;
            b.Loft(6, top, [new(0f, SleeveElbow, SleeveElbow), new(-0.05f, 0.041f, 0.041f), new(-0.088f, 0.043f, 0.043f), new(-0.102f, 0.034f, 0.034f)]);
            b.Part = PartKind.Knit;
            b.Loft(6, Darker(top, 0.1f), [new(-0.092f, 0.034f, 0.034f), new(-0.1f, 0.0385f, 0.0385f), new(-0.118f, 0.036f, 0.036f), new(-0.125f, 0.029f, 0.029f)]);
        }

        return b.Build();
    }

    /// <summary>手首から、物を握る手のひらの中心までの距離。</summary>
    public static float GetPalmDistance(GloveStyle glove) => glove switch
    {
        GloveStyle.BigMittens => 0.085f,
        GloveStyle.CompactGloves => 0.072f,
        _ => 0.06f,
    };

    /// <summary>素手の拡大率。大きな頭と靴に釣り合わせる。</summary>
    private static readonly Vector3 BareHandScale = Vector3.One * 1.12f;

    /// <summary>手を下ろしたとき、手が体に重ならないよう外へ離す距離。</summary>
    public static float GetHandClearance(GloveStyle glove) => glove switch
    {
        GloveStyle.BigMittens => 0.038f,
        GloveStyle.CompactGloves => 0.018f,
        _ => 0.018f,
    };

    /// <summary>手首を原点に -Y へ伸びる手・手袋。手のひらが正面(-Z)、親指が体の内側を向く。</summary>
    public static ArrayMesh BuildHand(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 31 : 32, PartKind.Felt, look.Glove == GloveStyle.BareHands ? BareHandScale : null);
        switch (look.Glove)
        {
            case GloveStyle.BigMittens:
                BuildBigMitten(b, look, side);
                break;
            case GloveStyle.CompactGloves:
                BuildPawGlove(b, look, side);
                break;
            default:
                BuildBareHand(b, look, side);
                break;
        }

        return b.Build();
    }

    /// <summary>武器の柄を握った手。柄を丸ごと包める厚い手袋は、開いた手のまま使うので null。</summary>
    public static ArrayMesh? BuildFist(ChibiAppearance look, int side)
    {
        if (look.Glove != GloveStyle.BareHands)
        {
            return null;
        }

        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 33 : 34, PartKind.Skin, BareHandScale);
        BuildBareFist(b, look.SkinColor, side);
        return b.Build();
    }

    /// <summary>毛糸で編んだ、ぷっくり丸い大きなミトン。</summary>
    private static void BuildBigMitten(LowPolyMeshBuilder b, ChibiAppearance look, int side)
    {
        var glove = look.GloveColor;
        b.Part = PartKind.Knit;
        b.Loft(8, Lighter(glove, 0.34f),
            [new(0.03f, 0.032f, 0.032f), new(0.026f, 0.043f, 0.043f), new(0.01f, 0.05f, 0.049f), new(-0.008f, 0.05f, 0.049f), new(-0.018f, 0.041f, 0.041f)]);

        // 手首から丸くふくらみ、指先まで幅を保って丸く閉じる袋。甲と手のひらは平たくして、球に見せない。
        b.Loft(10, glove,
        [
            new(-0.008f, 0.04f, 0.039f), new(-0.022f, 0.054f, 0.046f), new(-0.052f, 0.073f, 0.057f), new(-0.092f, 0.084f, 0.064f), new(-0.132f, 0.087f, 0.065f, side * 0.003f, -0.003f),
            new(-0.168f, 0.08f, 0.06f, side * 0.006f, -0.007f), new(-0.196f, 0.06f, 0.046f, side * 0.008f, -0.011f), new(-0.21f, 0.032f, 0.025f, side * 0.009f, -0.013f),
            new(-0.214f, 0.002f, 0.002f, side * 0.009f, -0.014f),
        ]);

        // 親指。付け根を手のひらに埋めて、指先を斜め下の内側へ向ける。
        b.At(new Vector3(-side * 0.05f, -0.056f, -0.016f), new Vector3(10f, 0f, side * -42f));
        b.Loft(8, glove,
        [
            new(0.02f, 0.02f, 0.02f), new(0f, 0.032f, 0.032f), new(-0.035f, 0.035f, 0.035f), new(-0.062f, 0.031f, 0.031f), new(-0.08f, 0.018f, 0.018f), new(-0.086f, 0.002f, 0.002f),
        ]);
        b.AtOrigin();
    }

    /// <summary>白い折り返しカフと、ピンクの肉球が付いた、もこもこの手袋。</summary>
    private static void BuildPawGlove(LowPolyMeshBuilder b, ChibiAppearance look, int side)
    {
        var glove = look.GloveColor;
        var pad = new Color("f7b3ae");
        b.Loft(8, Lighter(look.HatAccentColor, 0.55f), [new(0.03f, 0.036f, 0.036f), new(0.026f, 0.045f, 0.045f), new(-0.01f, 0.05f, 0.049f), new(-0.014f, 0.04f, 0.04f)]);
        b.Loft(8, glove,
        [
            new(-0.008f, 0.042f, 0.039f), new(-0.034f, 0.064f, 0.05f), new(-0.08f, 0.074f, 0.055f), new(-0.112f, 0.07f, 0.047f), new(-0.136f, 0.054f, 0.03f),
        ]);

        // 親指。付け根を手のひらに埋めて、指先を斜め下の内側へ向ける。
        b.At(new Vector3(-side * 0.05f, -0.042f, -0.014f), new Vector3(8f, 0f, side * -40f));
        b.Loft(8, glove, [new(0.014f, 0.014f, 0.014f), new(0f, 0.023f, 0.024f), new(-0.028f, 0.025f, 0.026f), new(-0.046f, 0.021f, 0.022f), new(-0.058f, 0.012f, 0.012f), new(-0.062f, 0.001f, 0.001f)]);
        b.AtOrigin();
        b.Part = PartKind.Gloss;
        b.Icosphere(new Vector3(side * 0.006f, -0.074f, -0.05f), new Vector3(0.035f, 0.027f, 0.013f), pad);

        // 隣と重なる太い4本指。中の2本をわずかに長くする。
        for (var i = 0; i < 4; i++)
        {
            var x = (i - 1.5f) * 0.0355f;
            var y = -0.128f - (i is 1 or 2 ? 0.009f : 0f);
            b.Part = PartKind.Felt;
            b.Icosphere(new Vector3(x, y, -0.01f), new Vector3(0.0225f, 0.034f, 0.035f), glove, 2);
            b.Part = PartKind.Gloss;
            b.Icosphere(new Vector3(x, y - 0.003f, -0.041f), new Vector3(0.013f, 0.0155f, 0.0085f), pad);
        }
    }

    /// <summary>丸い手のひらに、太く短い指を自然にそろえた素手。</summary>
    private static void BuildBareHand(LowPolyMeshBuilder b, ChibiAppearance look, int side)
    {
        var skin = look.SkinColor;
        b.Part = PartKind.Skin;
        b.Loft(8, skin,
        [
            new(0.014f, 0.0162f, 0.016f), new(-0.004f, 0.0205f, 0.0185f), new(-0.028f, 0.035f, 0.0235f), new(-0.054f, 0.0445f, 0.0255f), new(-0.076f, 0.0435f, 0.0215f),
            new(-0.09f, 0.032f, 0.013f),
        ]);

        // 人差し指から小指。隣とわずかに重ねてひとまとまりに見せ、指先は手のひら側へ軽く曲げる。
        ReadOnlySpan<float> lengths = [0.05f, 0.057f, 0.053f, 0.042f];
        for (var i = 0; i < lengths.Length; i++)
        {
            var across = (i - 1.5f) * side;
            AddFinger(b, skin, new Vector3(across * 0.0222f, -0.07f - (i is 1 or 2 ? 0.003f : 0f), 0.001f), new Vector3(6f, 0f, across * 3.5f), lengths[i], i == 3 ? 0.0118f : 0.0128f, 0.014f);
        }

        AddFinger(b, skin, new Vector3(-side * 0.027f, -0.03f, -0.007f), new Vector3(14f, 0f, side * -40f), 0.053f, 0.0145f, 0.004f);
        b.AtOrigin();
    }

    /// <summary>柄を握った素手。どの角度の柄でも包んで見えるよう、手のひらの中心を囲む丸いこぶしにする。</summary>
    private static void BuildBareFist(LowPolyMeshBuilder b, Color skin, int side)
    {
        b.Loft(8, skin,
        [
            new(0.014f, 0.0162f, 0.016f), new(-0.002f, 0.0215f, 0.0205f), new(-0.02f, 0.0375f, 0.035f), new(-0.046f, 0.047f, 0.0425f), new(-0.074f, 0.0465f, 0.041f),
            new(-0.094f, 0.036f, 0.03f), new(-0.103f, 0.018f, 0.014f), new(-0.105f, 0.002f, 0.002f),
        ]);

        // こぶしの先から手のひら側へ巻き込んだ4本指。
        for (var i = 0; i < 4; i++)
        {
            var across = (i - 1.5f) * side;
            b.At(new Vector3(across * 0.0225f, -0.072f + (i == 3 ? 0.003f : 0f), -0.026f), new Vector3(-24f, 0f, 0f));
            b.Ellipsoid(Vector3.Zero, new Vector3(0.0132f, 0.0315f, 0.0245f), skin, 6, 5);
        }

        // 人差し指の上へ添える親指。
        AddFinger(b, skin, new Vector3(-side * 0.04f, -0.026f, -0.022f), new Vector3(24f, 0f, side * 34f), 0.05f, 0.0142f, 0.006f);
        b.AtOrigin();
    }

    /// <summary>付け根から -Y へ伸び、先が丸く閉じた指。</summary>
    /// <param name="curl">指先を手のひら側(-Z)へ寄せる距離。</param>
    private static void AddFinger(LowPolyMeshBuilder b, Color skin, Vector3 root, Vector3 rotationDegrees, float length, float radius, float curl)
    {
        b.At(root, rotationDegrees);
        b.Loft(6, skin,
        [
            new(0.006f, radius * 0.8f, radius * 0.85f), new(-length * 0.35f, radius, radius * 1.05f, Z: -curl * 0.15f), new(-length * 0.7f, radius * 0.98f, radius, Z: -curl * 0.55f),
            new(-length * 0.88f, radius * 0.78f, radius * 0.8f, Z: -curl * 0.82f), new(-length * 0.97f, radius * 0.42f, radius * 0.44f, Z: -curl * 0.95f), new(-length, radius * 0.06f, radius * 0.06f, Z: -curl),
        ]);
    }

    /// <summary>股関節を原点に -Y へ伸びる太ももと、ショートパンツの裾。左の太ももにはハートのワンポイントを付ける。</summary>
    public static ArrayMesh BuildUpperLeg(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 41 : 42, PartKind.Felt);
        b.Part = PartKind.Skin;
        b.Loft(8, look.SkinColor, [new(0.02f, 0.029f, 0.033f), new(-0.03f, 0.0425f, 0.044f), new(-0.11f, 0.04f, 0.04f), new(-UpperLegLength, KneeRadius, KneeRadius)]);
        if (side < 0)
        {
            AddThighHeart(b);
        }

        b.Part = PartKind.Felt;
        if (look.Outfit is OutfitStyle.HoodieShorts or OutfitStyle.CardiganShorts)
        {
            // 太い折り返しのカフ。脚との間に隙間を残して、細い脚を引き立てる。
            var cuff = Lighter(look.BottomColor, 0.3f);
            b.Loft(8, look.BottomColor,
            [
                new(0.036f, 0.008f, 0.012f), new(0.026f, 0.034f, 0.046f), new(-0.008f, 0.054f, 0.062f), new(-0.042f, 0.06f, 0.066f, Color: cuff),
                new(-0.043f, 0.068f, 0.073f, Color: cuff), new(-0.079f, 0.07f, 0.075f, Color: Darker(cuff, 0.2f)), new(-0.076f, 0.05f, 0.054f),
            ], capped: false);
        }
        else
        {
            b.Loft(8, SpatsColor(look), [new(0.03f, 0.008f, 0.01f), new(0.02f, 0.03f, 0.036f), new(-0.02f, 0.0445f, 0.0465f), new(-0.052f, 0.0455f, 0.0465f), new(-0.05f, 0.04f, 0.041f)], capped: false);
        }

        return b.Build();
    }

    /// <summary>太ももの丸みに沿わせて貼る、ぷっくりしたハート。</summary>
    private static void AddThighHeart(LowPolyMeshBuilder b)
    {
        Vector2[] outline =
        [
            new(0f, -0.033f), new(0.011f, -0.022f), new(0.022f, -0.01f), new(0.0305f, 0.003f), new(0.0315f, 0.014f), new(0.025f, 0.0235f), new(0.015f, 0.0255f), new(0.006f, 0.021f),
            new(0f, 0.013f), new(-0.006f, 0.021f), new(-0.015f, 0.0255f), new(-0.025f, 0.0235f), new(-0.0315f, 0.014f), new(-0.0305f, 0.003f), new(-0.022f, -0.01f), new(-0.011f, -0.022f),
        ];

        // 中央から縁へ広げた輪郭を、膝へ向けて細くなる脚に巻き付ける。最後の1周は脚の中へ沈めて、縁の浮きを隠す。
        ReadOnlySpan<(float Scale, float Lift)> steps = [(0.06f, 0.005f), (0.55f, 0.0048f), (0.92f, 0.0036f), (1f, 0.0016f), (1f, -0.008f)];
        var rings = new Vector3[steps.Length][];
        for (var i = 0; i < steps.Length; i++)
        {
            var (scale, lift) = steps[i];
            rings[i] = Array.ConvertAll(outline, point =>
            {
                var leg = 0.0393f + (point.Y * scale * 0.057f);
                var (sin, cos) = Mathf.SinCos(point.X * scale / leg);
                return new Vector3(sin * (leg + lift), point.Y * scale, -cos * (leg + lift));
            });
        }

        b.At(new Vector3(0f, -0.134f, 0f), new Vector3(0f, 0f, 6f));
        b.Loft(rings, _ => new Color("ffa8b4"), capStart: true);
        b.AtOrigin();
    }

    private const float KneeRadius = 0.034f;

    /// <summary>丸い膝。正面に、縁へ向けて肌になじむ、ほんのり色づいた膝小僧を付ける。</summary>
    public static ArrayMesh BuildKnee(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 43 : 44, PartKind.Felt);
        b.Part = PartKind.Skin;
        b.Icosphere(Vector3.Zero, Vector3.One * (KneeRadius * 1.02f), look.SkinColor, 2);
        b.Icosphere(new Vector3(0f, 0.004f, -0.007f), new Vector3(0.029f, 0.038f, 0.0295f), look.SkinColor, 2);
        b.Blush(new Vector3(0f, 0.005f, -0.036f), 0.022f, look.SkinColor.Lerp(new Color("f2787a"), 0.34f));
        return b.Build();
    }

    /// <summary>膝を原点に -Y へ伸びるすねと、膝下までを覆う特大のくしゅくしゅソックス。</summary>
    public static ArrayMesh BuildLowerLeg(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 51 : 52, PartKind.Felt);
        b.Part = PartKind.Skin;
        b.Loft(8, look.SkinColor, [new(0f, KneeRadius, KneeRadius), new(-0.09f, 0.034f, 0.035f)]);
        b.Part = PartKind.Felt;

        // たるんで重なった、ぶ厚い段。前はベロに当たらないよう控えめにし、後ろと左右へふくらませる。
        var sock = look.ShoeAccentColor;
        b.Part = PartKind.Knit;
        b.Loft(8, sock,
        [
            new(-0.066f, 0.056f, 0.058f, Z: 0.006f), new(-0.082f, 0.09f, 0.086f, Z: 0.01f), new(-0.118f, 0.097f, 0.09f, Z: 0.014f), new(-0.134f, 0.074f, 0.072f, Z: 0.012f),
            new(-0.15f, 0.088f, 0.082f, X: side * 0.004f, Z: 0.018f), new(-0.178f, 0.092f, 0.084f, X: side * 0.004f, Z: 0.02f), new(-0.194f, 0.071f, 0.068f, Z: 0.014f),
            new(-0.21f, 0.086f, 0.08f, X: side * -0.003f, Z: 0.018f), new(-0.238f, 0.086f, 0.08f, X: side * -0.003f, Z: 0.016f), new(-0.26f, 0.06f, 0.062f),
        ]);

        // ラッパ状に大きく開いた折り返し。中は暗く落として、細い脚との隙間を見せる。後ろを低くして、膝を深く曲げる余裕を取る。
        var cuff = GetSockCuffColor(look);
        var inside = Darker(cuff, 0.42f);
        b.At(new Vector3(0f, -0.048f, 0f), new Vector3(5f, 0f, 0f));
        b.Loft(8, cuff,
        [
            new(-0.032f, 0.064f, 0.066f), new(-0.028f, 0.075f, 0.077f), new(0.028f, 0.1f, 0.102f), new(0.035f, 0.097f, 0.099f),
            new(0.033f, 0.086f, 0.088f, Color: inside), new(-0.024f, 0.04f, 0.042f),
        ], capped: false);
        b.AtOrigin();
        return b.Build();
    }

    /// <summary>折り返しの色。短パンの服ではその布の色とそろえ、それ以外は生成りに寄せる。</summary>
    private static Color GetSockCuffColor(ChibiAppearance look) => look.Outfit is OutfitStyle.HoodieShorts or OutfitStyle.CardiganShorts
        ? Lighter(look.BottomColor, 0.22f)
        : Lighter(look.ShoeAccentColor, 0.6f);

    /// <summary>靴底を原点とする、頭に負けない大きさの厚底靴。足首は y=<see cref="AnkleY"/>。</summary>
    public static ArrayMesh BuildShoe(ChibiAppearance look, int side)
    {
        var b = LowPolyMeshBuilder.CreateSoft(side < 0 ? 61 : 62, PartKind.Felt);
        var shoe = look.ShoeColor;
        var sock = look.ShoeAccentColor;
        var lace = look.LaceColor;

        // 足首を曲げても、すねのソックスとの間に隙間を見せない、かかとまで続くたるみ。
        b.Part = PartKind.Knit;
        b.Loft(8, sock,
        [
            new(0.09f, 0.056f, 0.06f), new(0.148f, 0.074f, 0.07f, Z: 0.006f), new(0.164f, 0.09f, 0.086f, Z: 0.016f), new(0.184f, 0.09f, 0.086f, Z: 0.016f),
            new(0.205f, 0.066f, 0.066f, Z: 0.006f),
        ]);

        // 接地面の広い厚底 → 差し色のライン → 丸くふくらんだつま先。-Z がつま先。後ろは開けてソックスを見せる。
        b.Part = PartKind.Gloss;
        b.Loft(12, Lighter(sock, 0.26f),
        [
            new(0f, 0.122f, 0.16f, Z: SoleZ), new(0.006f, 0.132f, 0.17f, Z: SoleZ), new(0.022f, 0.139f, 0.177f, Z: SoleZ), new(0.062f, 0.139f, 0.177f, Z: SoleZ),
            new(0.077f, 0.135f, 0.173f, Z: SoleZ), new(0.083f, 0.126f, 0.164f, Z: SoleZ),
        ], 0.84f);
        b.Loft(12, lace, [new(0.078f, 0.126f, 0.164f, Z: SoleZ), new(0.083f, 0.131f, 0.169f, Z: SoleZ), new(0.104f, 0.13f, 0.168f, Z: SoleZ), new(0.11f, 0.124f, 0.162f, Z: SoleZ)], 0.84f);
        b.Loft(12, shoe,
        [
            new(0.107f, 0.124f, 0.161f, Z: SoleZ), new(0.15f, 0.123f, 0.153f, Z: -0.066f), new(0.192f, 0.112f, 0.128f, Z: -0.064f),
            new(0.23f, 0.096f, 0.092f, Z: -0.06f), new(0.258f, 0.078f, 0.062f, Z: -0.058f),
        ], 0.88f);

        // かかとの当て布。
        b.At(new Vector3(0f, 0.138f, 0.087f), new Vector3(-10f, 0f, 0f));
        b.Box(Vector3.Zero, new Vector3(0.056f, 0.064f, 0.018f), Darker(shoe), 0.004f);

        // 明るい縁取りの大きなベロが立ち上がり、その根元に白いバックルが載る。
        b.At(new Vector3(0f, 0.276f, -0.118f), new Vector3(20f, 0f, 0f));
        b.Plate([new(-0.06f, -0.08f), new(0.06f, -0.08f), new(0.069f, 0.052f), new(0.05f, 0.08f), new(-0.05f, 0.08f), new(-0.069f, 0.052f)], 0.024f, Lighter(shoe, 0.16f));
        b.Plate([new(-0.046f, -0.07f), new(0.046f, -0.07f), new(0.054f, 0.044f), new(0.039f, 0.065f), new(-0.039f, 0.065f), new(-0.054f, 0.044f)], 0.027f, Darker(shoe, 0.24f));
        BuildBuckleFrame(b, new Vector3(0f, -0.022f, -0.036f), 0.096f, 0.08f, 0.018f, 0.018f);

        // 甲で交差した太い靴紐と、白い玉。
        foreach (var x in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Part = PartKind.Felt;
            b.At(new Vector3(0f, 0.198f, -0.19f), new Vector3(38f, 0f, x * 11f));
            b.Box(Vector3.Zero, new Vector3(0.134f, 0.018f, 0.02f), lace, 0.003f);
            b.At(new Vector3(x * 0.031f, 0.213f, -0.184f), new Vector3(38f, 0f, x * -16f));
            b.Box(Vector3.Zero, new Vector3(0.064f, 0.015f, 0.016f), Darker(lace, 0.1f), 0.003f);
            b.AtOrigin();
            b.Part = PartKind.Gloss;
            b.Icosphere(new Vector3(x * 0.071f, 0.18f, -0.19f), Vector3.One * 0.0155f, Buckle);
        }

        return b.Build();
    }

    /// <summary>靴底の前後の中心。つま先側へ長く張り出す。</summary>
    private const float SoleZ = -0.064f;

    /// <summary>大剣のモデル座標での、握りの中心・鍔・切っ先の高さ。刃は -Y、柄は +Y へ伸びる。</summary>
    public const float SwordGripY = 0.46f;
    public const float SwordGuardY = 0.31f;
    public const float SwordTipY = -0.54f;

    /// <summary>体格に対して大きめの大剣の刃。原点は鍔の中心。</summary>
    public static ArrayMesh BuildSwordBlade(WeaponSkin skin = WeaponSkin.Default)
    {
        var palette = WeaponPalette.For(skin);

        // 刃は平らな面の境目を見せる。根元から切っ先への色の移り変わりは、頂点ごとに塗って継ぎ目なくつなぐ。
        var b = LowPolyMeshBuilder.CreateSoft(71, PartKind.Metal);
        b.Crease = 20f;
        b.At(Vector3.Down * SwordGuardY);
        b.Glowing = palette is { BodyGlows: true };
        if (palette is not null)
        {
            b.Tint = (point, color) =>
            {
                var body = palette.GetBody(Mathf.Clamp((-point.Y - 0.02f) / (SwordGuardY - SwordTipY - 0.17f), 0f, 1f));
                return color.R > 0.99f ? body : body.Lerp(palette.Edge, 0.75f);
            };
        }

        if (skin == WeaponSkin.Flame)
        {
            BuildFlameBlade(b, palette!);
        }
        else
        {
            BuildFacetedBlade(b, palette is null ? new Color("cfd9e8") : Colors.White, new Color("eef4fa"));
        }

        b.Tint = null;
        b.Glowing = false;
        if (palette is not null)
        {
            DecorateBlade(b, palette, skin);
        }

        return b.Build();
    }

    /// <summary>中央が厚く、両側へ薄くなる刃。中央の面と刃先の面で色を変える。</summary>
    private static void BuildFacetedBlade(LowPolyMeshBuilder b, Color steel, Color edge)
    {
        ReadOnlySpan<(float Y, float Half)> profile =
            [(SwordGuardY - 0.02f, 0.105f), (0.2f, 0.125f), (0f, 0.125f), (-0.2f, 0.125f), (-0.39f, 0.125f), (SwordTipY, 0.004f)];
        for (var i = 0; i + 1 < profile.Length; i++)
        {
            var (y0, w0) = profile[i];
            var (y1, w1) = profile[i + 1];
            foreach (var z in (ReadOnlySpan<int>)[-1, 1])
            {
                Vector3 Core(float x, float y, float w) => new(x * w * 0.6f, y, z * (w > 0.01f ? 0.03f : 0.002f));
                b.Quad(Core(-1, y0, w0), Core(1, y0, w0), Core(1, y1, w1), Core(-1, y1, w1), steel);
                b.Quad(Core(1, y0, w0), new(w0, y0, 0f), new(w1, y1, 0f), Core(1, y1, w1), edge);
                b.Quad(Core(-1, y0, w0), new(-w0, y0, 0f), new(-w1, y1, 0f), Core(-1, y1, w1), edge);
            }
        }
    }

    /// <summary>両側へ炎の舌が逆立つ刃。切っ先へ向けて少しずつ張り出しては急に引っ込む輪郭を、左右で互い違いに並べる。</summary>
    private static void BuildFlameBlade(LowPolyMeshBuilder b, WeaponPalette palette)
    {
        const int Rows = 72;
        const int Across = 10;
        const float Tongues = 6.5f;
        const float Top = SwordGuardY - 0.02f;
        var rings = new Vector3[Rows + 1][];
        for (var row = 0; row <= Rows; row++)
        {
            var t = row / (float)Rows;

            // 切っ先は丸くすぼめる。
            var taper = Mathf.Sqrt(Mathf.Clamp((1f - t) / 0.24f, 0f, 1f));
            float GetHalf(float shift)
            {
                var phase = (t * Tongues) + shift;
                phase -= Mathf.Floor(phase);
                var tongue = phase < 0.78f ? Mathf.Pow(phase / 0.78f, 1.7f) : 0.5f + (0.5f * Mathf.Cos((phase - 0.78f) / 0.22f * Mathf.Pi));
                return (0.088f + (0.052f * tongue * Mathf.Min(t * 9f, 1f))) * taper;
            }

            var (left, right) = (GetHalf(0.5f), GetHalf(0f));
            var thickness = 0.036f * Mathf.Lerp(0.35f, 1f, taper);

            // 表と裏をひと回りする、レンズ形の断面。
            var ring = new Vector3[Across * 2];
            for (var i = 0; i < ring.Length; i++)
            {
                var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / ring.Length);
                ring[i] = new Vector3(cos * (cos < 0f ? left : right), Mathf.Lerp(Top, SwordTipY, t), sin * thickness);
            }

            rings[row] = ring;
        }

        // 芯は濃く、縁ほど明るい黄色になる。
        b.Crease = 70f;
        b.Tint = (point, _) =>
        {
            var t = Mathf.Clamp(-point.Y / (Top - SwordTipY), 0f, 1f);
            var rim = Mathf.SmoothStep(0.045f, 0.115f, Mathf.Abs(point.X) + (0.05f * t * t));
            return palette.GetBody(t * 0.95f).Lerp(palette.Edge, rim * 0.85f);
        };
        b.Loft(rings, _ => palette.Body);
    }

    /// <summary>刃の両側に結晶を生やす。黄金では、刃の中央に宝石を並べる。</summary>
    private static void DecorateBlade(LowPolyMeshBuilder b, WeaponPalette palette, WeaponSkin skin)
    {
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 炎の刃は、輪郭そのものが燃え立っている。
            for (var i = 0; skin == WeaponSkin.Crystal && i < 4; i++)
            {
                var y = 0.16f - (i * 0.155f) - (side > 0 ? 0.05f : 0f);
                palette.AddSpike(b, new Vector3(side * 0.108f, y, 0f), new Vector3(side * 0.55f, -1f, 0f), 0.13f + (i % 2 * 0.05f), 0.027f, (i + 1) / 5f);
            }

            if (skin != WeaponSkin.Gold)
            {
                continue;
            }

            b.Glowing = true;
            for (var i = 0; i < 3; i++)
            {
                b.Icosphere(new Vector3(0f, 0.19f - (i * 0.12f), side * 0.03f), new Vector3(0.03f, 0.04f, 0.014f) * (1f - (i * 0.17f)), palette.Gem, 0);
            }

            b.Glowing = false;
            b.Box(new Vector3(0f, -0.21f, side * 0.031f), new Vector3(0.018f, 0.22f, 0.008f), palette.Trim);
        }
    }

    /// <summary>大剣の鍔・握り・柄頭。原点は握りの中心。</summary>
    public static ArrayMesh BuildSwordHilt(WeaponSkin skin = WeaponSkin.Default)
    {
        var palette = WeaponPalette.For(skin);

        // 炎の大剣だけは、焦がした木の鍔に橙の石をはめる。
        var b = LowPolyMeshBuilder.CreateSoft(72, skin == WeaponSkin.Flame ? PartKind.Wood : PartKind.Metal);
        var gold = palette?.Trim ?? new Color("f3bf4c");
        b.At(Vector3.Down * SwordGripY);
        b.Box(new Vector3(0f, SwordGuardY, 0f), new Vector3(0.4f, 0.085f, 0.11f), gold, 0.022f);
        b.Part = PartKind.Gloss;
        b.Icosphere(new Vector3(0f, SwordGuardY, 0f), new Vector3(0.05f, 0.05f, 0.075f), palette?.Gem ?? new Color("ef6a5a"));
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            palette?.AddSpike(b, new Vector3(side * 0.18f, SwordGuardY, 0f), new Vector3(side, 0.45f, 0f), 0.14f, 0.036f, 0.4f);
        }

        b.Part = PartKind.Leather;
        b.Loft(6, palette?.Grip ?? Leather, [new(0.35f, 0.034f, 0.034f), new(0.4f, 0.038f, 0.038f), new(0.46f, 0.033f, 0.033f), new(0.52f, 0.038f, 0.038f), new(0.57f, 0.033f, 0.033f)]);
        b.Part = PartKind.Metal;
        b.Icosphere(new Vector3(0f, 0.585f, 0f), Vector3.One * 0.04f, gold);
        return b.Build();
    }
}
