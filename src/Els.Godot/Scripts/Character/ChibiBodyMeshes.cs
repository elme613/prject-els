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
    public const float UpperLegLength = 0.2f;
    public const float LowerLegLength = 0.205f;

    /// <summary>靴の原点（靴底）から足首までの高さ。</summary>
    public const float AnkleY = 0.16f;

    /// <summary>胴体と服を、3頭身の体格に合わせて伸ばす拡大率。縦に伸ばし、幅は華奢なままにする。</summary>
    public static readonly Vector3 TorsoScale = new(1.07f, 1.17f, 1.07f);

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

    /// <summary>胴体と上着。原点は股関節の中央、首の付け根は y≒0.31。</summary>
    public static ArrayMesh BuildTorso(ChibiAppearance look)
    {
        var b = new LowPolyMeshBuilder(11) { OutputScale = TorsoScale };
        b.Loft(8, look.SkinColor,
        [
            new(0f, 0.062f, 0.048f), new(0.08f, 0.052f, 0.042f), new(0.15f, 0.06f, 0.046f), new(0.215f, 0.066f, 0.042f),
            new(0.242f, 0.036f, 0.032f), new(0.32f, 0.032f, 0.03f),
        ]);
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
            default:
                BuildCardigan(b, look);
                break;
        }

        return b.Build();
    }

    private static void BuildFlareDress(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildSpats(b, look);
        b.Loft(10, look.TopColor,
        [
            new(0.07f, 0.064f, 0.054f), new(0.1f, 0.067f, 0.057f), new(0.16f, 0.068f, 0.055f), new(0.215f, 0.075f, 0.05f), new(0.242f, 0.042f, 0.038f),
        ], capped: false);

        // 丸襟は左右2枚。胸元で少し開く。
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.012f, 0.236f, -0.042f), new Vector3(38f, side * -24f, side * 10f));
            b.Plate([new(side * 0.002f, 0.018f), new(side * 0.052f, 0.018f), new(side * 0.056f, -0.012f), new(side * 0.03f, -0.028f), new(side * 0.004f, -0.018f)],
                0.01f, Buckle);
        }

        b.AtOrigin();
        b.Icosphere(new Vector3(0f, 0.185f, -0.058f), Vector3.One * 0.009f, Buckle, 0);
        b.Icosphere(new Vector3(0f, 0.15f, -0.058f), Vector3.One * 0.009f, Buckle, 0);
    }

    private static void BuildHoodie(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildShortsPelvis(b, look);
        var top = look.TopColor;
        var shade = Darker(top, 0.1f);
        b.Loft(10, top,
        [
            new(0.022f, 0.08f, 0.066f, Color: shade), new(0.05f, 0.082f, 0.068f), new(0.058f, 0.094f, 0.078f), new(0.12f, 0.09f, 0.074f),
            new(0.19f, 0.082f, 0.062f), new(0.222f, 0.068f, 0.05f), new(0.248f, 0.044f, 0.042f),
        ]);

        // 首の後ろに垂れたフードと、前をぐるりと囲む襟ぐり。
        b.Loft(10, shade, [new(0.212f, 0.07f, 0.064f, Z: 0.012f), new(0.238f, 0.086f, 0.08f, Z: 0.018f), new(0.264f, 0.062f, 0.056f, Z: 0.012f)], capped: false);
        b.At(new Vector3(0f, 0.2f, 0.078f), new Vector3(24f, 0f, 0f));
        b.Ellipsoid(Vector3.Zero, new Vector3(0.066f, 0.062f, 0.032f), top, 8, 4);

        // カンガルーポケットと紐。
        b.At(new Vector3(0f, 0.09f, -0.07f), new Vector3(4f, 0f, 0f));
        b.Plate([new(-0.05f, -0.026f), new(0.05f, -0.026f), new(0.05f, -0.004f), new(0.032f, 0.026f), new(-0.032f, 0.026f), new(-0.05f, -0.004f)], 0.014f, shade);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(side * 0.018f, 0.192f, -0.072f), new Vector3(-14f, 0f, side * 5f));
            b.Box(Vector3.Zero, new Vector3(0.007f, 0.06f, 0.007f), Buckle);
        }

        b.AtOrigin();
    }

    private static void BuildPleatedSkirt(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // おへその見える短い丈のトップス。
        b.Loft(8, look.TopColor,
        [
            new(0.122f, 0.066f, 0.053f, Color: Darker(look.TopColor)), new(0.138f, 0.066f, 0.053f), new(0.18f, 0.071f, 0.054f),
            new(0.218f, 0.072f, 0.048f), new(0.262f, 0.039f, 0.037f),
        ], capped: false);

        // 胸のリボンタイ。
        var ribbon = look.BottomColor;
        b.At(new Vector3(0f, 0.2f, -0.056f));
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Plate([new(0f, -0.006f), new(side * 0.034f, -0.02f), new(side * 0.034f, 0.02f), new(0f, 0.008f)], 0.012f, ribbon);
            b.Plate([new(0f, 0f), new(side * 0.022f, -0.05f), new(side * 0.004f, -0.044f)], 0.008f, Darker(ribbon, 0.08f));
        }

        b.Box(new Vector3(0f, 0f, -0.008f), new Vector3(0.016f, 0.02f, 0.014f), Darker(ribbon));
        b.AtOrigin();

        BuildSpats(b, look);
        BuildBelt(b, 0.07f, 0.059f, 0.051f, Darker(look.BottomColor, 0.42f));
    }

    /// <summary>脚の動きに合わせて揺れるスカート。原点は胴体と同じ。スカートのない服では空のメッシュを返す。</summary>
    public static ArrayMesh BuildSkirt(ChibiAppearance look)
    {
        var b = new LowPolyMeshBuilder(12) { OutputScale = TorsoScale };
        switch (look.Outfit)
        {
            case OutfitStyle.FlareDress:
                b.Loft(10, look.TopColor,
                [
                    new(-0.078f, 0.142f, 0.124f, Color: look.BottomColor), new(-0.054f, 0.135f, 0.117f), new(0.025f, 0.1f, 0.086f), new(0.1f, 0.066f, 0.056f),
                ], capped: false);
                break;
            case OutfitStyle.PleatedSkirt:
                BuildPleats(b, look);
                break;
        }

        return b.Build();
    }

    private static void BuildPleats(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        // 山と谷を交互に並べたひだ。山の面と谷の面で明るさが変わる。
        const int Points = 28;
        ReadOnlySpan<Ring> profile = [new(0.068f, 0.06f, 0.052f), new(0.02f, 0.094f, 0.082f), new(-0.056f, 0.134f, 0.12f), new(-0.074f, 0.141f, 0.127f)];
        var rings = new Vector3[profile.Length][];
        for (var i = 0; i < profile.Length; i++)
        {
            rings[i] = LowPolyMeshBuilder.CreateRing(Points, profile[i]);
            for (var p = 0; p < Points; p += 2)
            {
                var valley = 1f - (0.14f * Mathf.Min(i, 2) / 2f);
                rings[i][p] = new Vector3(rings[i][p].X * valley, rings[i][p].Y, rings[i][p].Z * valley);
            }
        }

        var hem = Darker(look.BottomColor, 0.12f);
        b.Loft(rings, band => band == 2 ? hem : look.BottomColor);
    }

    private static void BuildCardigan(LowPolyMeshBuilder b, ChibiAppearance look)
    {
        BuildShortsPelvis(b, look);
        BuildBelt(b, 0.052f, 0.07f, 0.058f, look.ShoeColor);

        // 生成りのインナー。
        b.Loft(8, Lighter(look.HatAccentColor, 0.65f),
            [new(0.105f, 0.062f, 0.05f), new(0.17f, 0.068f, 0.052f), new(0.214f, 0.068f, 0.045f), new(0.246f, 0.04f, 0.036f)], capped: false);

        // 前を開けたカーディガン。正面に隙間を残した断面をつなぐ。
        const int Points = 11;
        ReadOnlySpan<(float Y, float Rx, float Rz, float Gap)> profile =
            [(0.046f, 0.09f, 0.078f, 46f), (0.07f, 0.092f, 0.079f, 42f), (0.14f, 0.081f, 0.066f, 32f), (0.205f, 0.08f, 0.057f, 26f), (0.25f, 0.046f, 0.043f, 40f)];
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

        var trim = Darker(look.TopColor);
        b.Loft(rings, band => band == 0 ? trim : look.TopColor, closed: false);

        // 前立てと、大きめのボタン。
        foreach (var side in (ReadOnlySpan<int>)[1, -1])
        {
            for (var i = 0; i + 1 < profile.Length; i++)
            {
                var edge = side > 0 ? 0 : Points - 1;
                var from = rings[i][edge];
                var to = rings[i + 1][edge];
                var outward = new Vector3(side * 0.004f, 0f, -0.009f);
                var across = new Vector3(side * 0.02f, 0f, 0.002f);
                b.Quad(from + outward - (across * 0.4f), to + outward - (across * 0.4f), to + outward + across, from + outward + across, trim);
            }

            var button = rings[2][side > 0 ? 0 : Points - 1];
            b.Icosphere(button + new Vector3(side * 0.008f, -0.02f, -0.012f), new Vector3(0.011f, 0.011f, 0.006f), look.ShoeColor, 0);
            b.Icosphere(button + new Vector3(side * 0.008f, 0.024f, -0.008f), new Vector3(0.011f, 0.011f, 0.006f), look.ShoeColor, 0);
        }
    }

    private static void BuildShortsPelvis(LowPolyMeshBuilder b, ChibiAppearance look) =>
        b.Loft(10, look.BottomColor, [new(-0.045f, 0.05f, 0.048f), new(-0.012f, 0.084f, 0.066f), new(0.03f, 0.078f, 0.063f), new(0.066f, 0.066f, 0.055f)]);

    /// <summary>脚を高く上げても安心な、スカートの下の短いスパッツ。</summary>
    private static void BuildSpats(LowPolyMeshBuilder b, ChibiAppearance look) =>
        b.Loft(10, SpatsColor(look), [new(-0.045f, 0.046f, 0.044f), new(-0.012f, 0.074f, 0.058f), new(0.03f, 0.068f, 0.055f), new(0.066f, 0.056f, 0.048f)]);

    private static Color SpatsColor(ChibiAppearance look) => Darker(look.BottomColor, 0.45f);

    private static void BuildBelt(LowPolyMeshBuilder b, float y, float rx, float rz, Color color)
    {
        b.Loft(10, color, [new(y - 0.012f, rx + 0.005f, rz + 0.005f), new(y + 0.012f, rx + 0.004f, rz + 0.004f)]);
        BuildBuckleFrame(b, new Vector3(0f, y, -rz - 0.007f), 0.04f, 0.034f, 0.009f, 0.01f);
    }

    /// <summary>参考キャラの目印になっている、白い四角のバックル。</summary>
    private static void BuildBuckleFrame(LowPolyMeshBuilder b, Vector3 center, float width, float height, float bar, float depth)
    {
        var x = (width - bar) * 0.5f;
        var y = (height - bar) * 0.5f;
        b.Box(center + new Vector3(0f, y, 0f), new Vector3(width, bar, depth), Buckle);
        b.Box(center - new Vector3(0f, y, 0f), new Vector3(width, bar, depth), Buckle);
        b.Box(center + new Vector3(x, 0f, 0f), new Vector3(bar, height, depth), Buckle);
        b.Box(center - new Vector3(x, 0f, 0f), new Vector3(bar, height, depth), Buckle);
    }

    /// <summary>肩を原点に -Y へ伸びる二の腕と袖。</summary>
    public static ArrayMesh BuildUpperArm(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 21 : 22);
        b.Loft(6, look.SkinColor, [new(0.01f, 0.022f, 0.022f), new(-0.02f, 0.028f, 0.028f), new(-UpperArmLength, 0.0235f, 0.0235f)]);
        var top = look.TopColor;
        switch (look.Outfit)
        {
            case OutfitStyle.FlareDress:
                b.Loft(7, top, [new(0.026f, 0.014f, 0.016f), new(0.014f, 0.039f, 0.041f), new(-0.028f, 0.051f, 0.051f), new(-0.066f, 0.038f, 0.038f)]);
                break;
            case OutfitStyle.PleatedSkirt:
                b.Loft(7, top, [new(0.022f, 0.014f, 0.016f), new(0.012f, 0.034f, 0.036f), new(-0.048f, 0.038f, 0.038f), new(-0.062f, 0.038f, 0.038f)]);
                break;
            default:
                b.Loft(7, top, [new(0.024f, 0.014f, 0.016f), new(0.012f, 0.036f, 0.038f), new(-0.07f, 0.038f, 0.038f), new(-UpperArmLength, SleeveElbow, SleeveElbow)]);
                break;
        }

        return b.Build();
    }

    /// <summary>肘を通る長袖の太さ。</summary>
    private const float SleeveElbow = 0.037f;

    private static bool HasLongSleeve(ChibiAppearance look) => look.Outfit is OutfitStyle.HoodieShorts or OutfitStyle.CardiganShorts;

    /// <summary>曲げたときに二の腕と前腕の隙間を埋める、丸い肘。</summary>
    public static ArrayMesh BuildElbow(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 23 : 24);
        if (HasLongSleeve(look))
        {
            b.Icosphere(Vector3.Zero, Vector3.One * (SleeveElbow * 1.05f), look.TopColor);
        }
        else
        {
            b.Icosphere(Vector3.Zero, Vector3.One * 0.0255f, look.SkinColor);
        }

        return b.Build();
    }

    /// <summary>肘を原点に -Y へ伸びる前腕と袖口。</summary>
    public static ArrayMesh BuildLowerArm(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 25 : 26);
        b.Loft(6, look.SkinColor, [new(0f, 0.0235f, 0.0235f), new(-0.05f, 0.025f, 0.025f), new(-LowerArmLength, 0.02f, 0.02f)]);
        var top = look.TopColor;
        if (look.Outfit == OutfitStyle.HoodieShorts)
        {
            b.Loft(7, top,
            [
                new(0f, SleeveElbow, SleeveElbow), new(-0.06f, 0.047f, 0.047f), new(-0.092f, 0.043f, 0.043f, Color: Darker(top, 0.1f)), new(-0.115f, 0.032f, 0.032f),
            ]);
        }
        else if (look.Outfit == OutfitStyle.CardiganShorts)
        {
            b.Loft(7, top,
                [new(0f, SleeveElbow, SleeveElbow), new(-0.042f, 0.043f, 0.043f, Color: Darker(top)), new(-0.045f, 0.047f, 0.047f, Color: Darker(top)), new(-0.072f, 0.046f, 0.046f)]);
        }

        return b.Build();
    }

    /// <summary>手首から、物を握る手のひらの中心までの距離。</summary>
    public static float GetPalmDistance(GloveStyle glove) => glove switch
    {
        GloveStyle.BigMittens => 0.08f,
        GloveStyle.CompactGloves => 0.048f,
        _ => 0.034f,
    };

    /// <summary>手首を原点に -Y へ伸びる手・手袋。親指は正面(-Z)側に付く。</summary>
    public static ArrayMesh BuildHand(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 31 : 32);
        var glove = look.GloveColor;
        switch (look.Glove)
        {
            case GloveStyle.BigMittens:
                b.ValueJitter = 0.11f;
                b.Wobble = 0.006f;
                b.Loft(8, Lighter(glove, 0.3f), [new(0.034f, 0.042f, 0.042f), new(0.018f, 0.055f, 0.055f), new(-0.006f, 0.05f, 0.05f)]);
                b.Icosphere(new Vector3(0f, -0.078f, 0f), new Vector3(0.08f, 0.092f, 0.092f), glove);
                b.Icosphere(new Vector3(-side * 0.014f, -0.056f, -0.09f), new Vector3(0.036f, 0.05f, 0.038f), glove);

                // 指の丸みが並んだ先端。
                b.Icosphere(new Vector3(0f, -0.142f, -0.042f), Vector3.One * 0.045f, glove);
                b.Icosphere(new Vector3(0f, -0.146f, 0.038f), Vector3.One * 0.045f, glove);
                break;
            case GloveStyle.CompactGloves:
                b.Loft(8, Lighter(look.HatAccentColor, 0.5f), [new(0.018f, 0.03f, 0.03f), new(0.012f, 0.036f, 0.036f), new(-0.008f, 0.036f, 0.036f), new(-0.014f, 0.03f, 0.03f)]);
                b.Loft(7, glove, [new(-0.006f, 0.022f, 0.026f), new(-0.035f, 0.032f, 0.04f), new(-0.065f, 0.03f, 0.038f), new(-0.09f, 0.014f, 0.02f)]);
                b.Icosphere(new Vector3(0f, -0.036f, -0.038f), new Vector3(0.014f, 0.022f, 0.015f), glove, 0);
                break;
            default:
                b.Loft(6, look.SkinColor, [new(0.012f, 0.018f, 0.018f), new(-0.02f, 0.02f, 0.027f), new(-0.05f, 0.018f, 0.025f), new(-0.068f, 0.009f, 0.013f)]);
                b.Icosphere(new Vector3(0f, -0.022f, -0.028f), new Vector3(0.008f, 0.017f, 0.009f), look.SkinColor, 0);
                break;
        }

        return b.Build();
    }

    /// <summary>股関節を原点に -Y へ伸びる太ももと、ショートパンツの裾。左の太ももにはハートのワンポイントを付ける。</summary>
    public static ArrayMesh BuildUpperLeg(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 41 : 42);
        b.Loft(7, look.SkinColor, [new(0.02f, 0.034f, 0.036f), new(-0.035f, 0.047f, 0.049f), new(-0.12f, 0.042f, 0.044f), new(-UpperLegLength, KneeRadius, KneeRadius)]);
        if (side < 0)
        {
            b.At(new Vector3(-0.004f, -0.142f, -0.0385f), new Vector3(-5f, 0f, 0f));
            b.Plate([new(0f, -0.018f), new(0.017f, 0.002f), new(0.015f, 0.012f), new(0.007f, 0.014f), new(0f, 0.007f), new(-0.007f, 0.014f), new(-0.015f, 0.012f), new(-0.017f, 0.002f)],
                0.005f, new Color("ff9fa6"));
            b.AtOrigin();
        }

        if (look.Outfit is OutfitStyle.HoodieShorts or OutfitStyle.CardiganShorts)
        {
            var cuff = Lighter(look.BottomColor, 0.3f);
            b.Loft(8, look.BottomColor,
            [
                new(0.026f, 0.036f, 0.046f), new(-0.01f, 0.056f, 0.062f), new(-0.062f, 0.061f, 0.065f, Color: cuff),
                new(-0.064f, 0.067f, 0.071f, Color: cuff), new(-0.094f, 0.068f, 0.072f, Color: cuff), new(-0.092f, 0.05f, 0.052f),
            ], capped: false);
        }
        else
        {
            b.Loft(8, SpatsColor(look), [new(0.024f, 0.036f, 0.044f), new(-0.02f, 0.052f, 0.054f), new(-0.062f, 0.05f, 0.052f), new(-0.06f, 0.042f, 0.044f)], capped: false);
        }

        return b.Build();
    }

    private const float KneeRadius = 0.0355f;

    /// <summary>丸い膝。正面にほんのり色づいた膝小僧を付ける。</summary>
    public static ArrayMesh BuildKnee(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 43 : 44);
        b.Icosphere(Vector3.Zero, Vector3.One * (KneeRadius * 1.05f), look.SkinColor);
        b.Icosphere(new Vector3(0f, -0.002f, -0.0215f), new Vector3(0.024f, 0.024f, 0.019f), look.SkinColor.Lerp(new Color("f2787a"), 0.34f));
        return b.Build();
    }

    /// <summary>膝を原点に -Y へ伸びるすねと、足首のくしゅくしゅソックス。</summary>
    public static ArrayMesh BuildLowerLeg(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 51 : 52);
        b.Loft(7, look.SkinColor, [new(0f, KneeRadius, KneeRadius), new(-0.05f, 0.037f, 0.039f), new(-LowerLegLength, 0.03f, 0.031f)]);

        // 蛇腹のように太さを交互に変え、上端を大きく折り返す。
        const float Ankle = -LowerLegLength;
        var accent = look.ShoeAccentColor;
        b.Loft(8, accent,
        [
            new(Ankle - 0.012f, 0.046f, 0.05f), new(Ankle + 0.012f, 0.052f, 0.054f), new(Ankle + 0.03f, 0.065f, 0.067f),
            new(Ankle + 0.05f, 0.049f, 0.051f), new(Ankle + 0.066f, 0.06f, 0.062f), new(Ankle + 0.082f, 0.048f, 0.05f),
        ]);
        var cuff = Lighter(accent, 0.42f);
        b.Loft(8, cuff,
        [
            new(Ankle + 0.076f, 0.052f, 0.054f), new(Ankle + 0.074f, 0.061f, 0.063f), new(Ankle + 0.118f, 0.071f, 0.073f),
            new(Ankle + 0.122f, 0.062f, 0.064f, Color: Darker(cuff, 0.25f)), new(Ankle + 0.09f, 0.034f, 0.036f),
        ], capped: false);
        return b.Build();
    }

    /// <summary>靴底を原点とする、厚底の大きな靴。足首は y=<see cref="AnkleY"/>。</summary>
    public static ArrayMesh BuildShoe(ChibiAppearance look, int side)
    {
        var b = new LowPolyMeshBuilder(side < 0 ? 61 : 62);
        var shoe = look.ShoeColor;
        var accent = look.ShoeAccentColor;

        // 靴底との境のラインと靴紐は、本体から少し色相をずらした濃い色。
        shoe.ToHsv(out var h, out var s, out var v);
        var stripe = Color.FromHsv(Mathf.PosMod(h - 0.045f, 1f), Mathf.Min(s * 1.2f, 1f), v * 0.88f);

        // 足首を曲げても、すねのソックスとの間に隙間を見せない丸い芯。
        b.Icosphere(new Vector3(0f, AnkleY + 0.006f, 0.004f), new Vector3(0.052f, 0.05f, 0.055f), accent);

        // 厚い靴底 → 境のライン → 丸いつま先の甲。-Z がつま先。
        b.Loft(12, accent, [new(0f, 0.088f, 0.126f, Z: -0.036f), new(0.012f, 0.097f, 0.136f, Z: -0.036f), new(0.05f, 0.097f, 0.136f, Z: -0.036f)], 0.82f);
        b.Loft(12, stripe, [new(0.048f, 0.091f, 0.13f, Z: -0.036f), new(0.066f, 0.091f, 0.13f, Z: -0.036f)], 0.82f);
        b.Loft(12, shoe,
        [
            new(0.064f, 0.087f, 0.125f, Z: -0.035f), new(0.1f, 0.089f, 0.122f, Z: -0.033f), new(0.134f, 0.079f, 0.1f, Z: -0.018f),
            new(0.16f, 0.068f, 0.078f, Z: 0f), new(0.182f, 0.06f, 0.064f, Z: 0.01f),
        ], 0.86f);

        // かかとの当て布。
        b.Box(new Vector3(0f, 0.115f, 0.084f), new Vector3(0.05f, 0.075f, 0.014f), stripe, 0.004f);

        // 大きなベロと白いバックル。
        b.At(new Vector3(0f, 0.176f, -0.076f), new Vector3(26f, 0f, 0f));
        b.Plate([new(-0.046f, -0.05f), new(0.046f, -0.05f), new(0.05f, 0.036f), new(0.034f, 0.056f), new(-0.034f, 0.056f), new(-0.05f, 0.036f)], 0.02f, Lighter(shoe, 0.18f));
        b.Plate([new(-0.034f, -0.042f), new(0.034f, -0.042f), new(0.037f, 0.031f), new(0.025f, 0.044f), new(-0.025f, 0.044f), new(-0.037f, 0.031f)], 0.024f, Darker(shoe, 0.12f));
        BuildBuckleFrame(b, new Vector3(0f, 0.002f, -0.028f), 0.06f, 0.052f, 0.013f, 0.014f);

        // 交差した靴紐と、白い玉。
        foreach (var x in (ReadOnlySpan<int>)[-1, 1])
        {
            b.At(new Vector3(0f, 0.126f, -0.134f), new Vector3(48f, 0f, x * 16f));
            b.Box(Vector3.Zero, new Vector3(0.1f, 0.012f, 0.014f), stripe);
            b.AtOrigin();
            b.Icosphere(new Vector3(x * 0.054f, 0.112f, -0.132f), Vector3.One * 0.011f, Buckle, 0);
        }

        return b.Build();
    }

    /// <summary>大剣のモデル座標での、握りの中心・鍔・切っ先の高さ。刃は -Y、柄は +Y へ伸びる。</summary>
    public const float SwordGripY = 0.46f;
    public const float SwordGuardY = 0.31f;
    public const float SwordTipY = -0.54f;

    /// <summary>体格に対して大きめの大剣の刃。原点は鍔の中心。</summary>
    public static ArrayMesh BuildSwordBlade()
    {
        var b = new LowPolyMeshBuilder(71) { ValueJitter = 0.04f };
        b.At(Vector3.Down * SwordGuardY);
        var steel = new Color("cfd9e8");
        var edge = new Color("eef4fa");

        // 中央が厚く、両側へ薄くなる刃。中央の面と刃先の面で色を変える。
        ReadOnlySpan<(float Y, float Half)> profile = [(SwordGuardY - 0.02f, 0.105f), (0.2f, 0.125f), (-0.39f, 0.125f), (SwordTipY, 0.004f)];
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

        return b.Build();
    }

    /// <summary>大剣の鍔・握り・柄頭。原点は握りの中心。</summary>
    public static ArrayMesh BuildSwordHilt()
    {
        var b = new LowPolyMeshBuilder(72) { ValueJitter = 0.04f };
        var gold = new Color("f3bf4c");
        b.At(Vector3.Down * SwordGripY);
        b.Box(new Vector3(0f, SwordGuardY, 0f), new Vector3(0.4f, 0.085f, 0.11f), gold, 0.022f);
        b.Icosphere(new Vector3(0f, SwordGuardY, 0f), new Vector3(0.05f, 0.05f, 0.075f), new Color("ef6a5a"));
        b.Loft(6, Leather, [new(0.35f, 0.034f, 0.034f), new(0.4f, 0.038f, 0.038f), new(0.46f, 0.033f, 0.033f), new(0.52f, 0.038f, 0.038f), new(0.57f, 0.033f, 0.033f)]);
        b.Icosphere(new Vector3(0f, 0.585f, 0f), Vector3.One * 0.04f, gold);
        return b.Build();
    }
}
