using System;
using Godot;

namespace Els.Game.Character;

/// <summary>弓・杖と、矢のメッシュ。大剣は <see cref="ChibiBodyMeshes"/> が作る。</summary>
internal static class WeaponMeshes
{
    /// <summary>弓の弦を張る、上下の先端の位置（握りが原点、-Z が矢の飛ぶ向き）。</summary>
    public static readonly Vector3 BowTip = new(0f, 0.44f, 0.135f);

    /// <summary>杖の握りの高さ。モデルは大剣と同じく、先端が -Y を向く。</summary>
    public const float StaffGripY = 0.14f;

    private const float StaffHeadY = -0.46f;

    private static readonly Color Gold = new("f5c451");
    private static readonly Color Wood = new("b8743f");

    /// <summary>金の飾りと羽の付いた、先が前へ反る木の弓。</summary>
    public static ArrayMesh BuildBow(WeaponSkin skin = WeaponSkin.Default)
    {
        var palette = WeaponPalette.For(skin);
        var trim = palette?.Trim ?? Gold;
        var b = LowPolyMeshBuilder.CreateSoft(81, PartKind.Wood);
        const int Segments = 32;
        Span<Ring> rings = stackalloc Ring[Segments + 1];
        for (var i = 0; i <= Segments; i++)
        {
            var y = Mathf.Lerp(-0.48f, 0.48f, (float)i / Segments);
            var t = Mathf.Abs(y) / 0.48f;
            var bend = (0.21f * Mathf.Pow(t, 1.5f)) - (0.09f * Mathf.Max(t - 0.7f, 0f) / 0.3f);
            var color = t < 0.2f ? palette?.Grip ?? new Color("8b4a3d")
                : t is > 0.24f and < 0.4f || t > 0.86f ? trim
                : palette?.GetBody((t - 0.4f) / 0.46f) ?? Wood;
            rings[i] = new Ring(y, Mathf.Lerp(0.03f, 0.014f, t), Mathf.Lerp(0.042f, 0.018f, t), 0f, bend, color);
        }

        b.Glowing = palette is { BodyGlows: true };
        b.Loft(6, Wood, rings);
        b.Glowing = false;
        b.Part = PartKind.Gloss;
        b.Icosphere(new Vector3(0f, 0f, -0.045f), new Vector3(0.036f, 0.045f, 0.03f), palette?.Gem ?? new Color("ff7fa8"));
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            b.Part = PartKind.Gloss;
            b.Icosphere(new Vector3(0f, side * 0.485f, 0.115f), Vector3.One * 0.03f, palette?.Gem ?? Gold);
            for (var i = 0; i < 3; i++)
            {
                // 弓の背に沿って前へ伸びる、結晶や炎。
                var y = 0.2f + (i * 0.09f);
                palette?.AddSpike(b, new Vector3(0f, side * y, -0.01f + (i * 0.035f)), new Vector3(0f, side * 0.8f, -1f), 0.13f - (i * 0.015f), 0.022f, (i + 1) / 4f);
            }

            // 握りの上下から前へ跳ねる、小さな白い羽。
            b.Part = PartKind.Felt;
            for (var feather = 0; feather < 3; feather++)
            {
                var root = new Vector3(0f, side * (0.1f + (feather * 0.045f)), 0.01f);
                var tip = root + new Vector3(0f, side * (0.07f + (feather * 0.015f)), -0.13f + (feather * 0.03f));
                b.Quad(root + (Vector3.Right * 0.018f), root + new Vector3(0f, side * 0.05f, 0f), tip, root + (Vector3.Left * 0.018f), palette?.Wing ?? new Color("fff6e6"));
            }
        }

        return b.Build();
    }

    /// <summary>原点から +Y へ長さ1の弦。両端に合わせて伸縮させて使う。</summary>
    public static ArrayMesh BuildBowString(WeaponSkin skin = WeaponSkin.Default)
    {
        var b = LowPolyMeshBuilder.CreateSoft(82, PartKind.Felt);
        b.Box(new Vector3(0f, 0.5f, 0f), new Vector3(0.012f, 1f, 0.012f), WeaponPalette.For(skin)?.Edge ?? new Color("fffbe8"));
        return b.Build();
    }

    /// <summary>-Z へ飛ぶ矢。原点は矢筈で、長さは約0.62m。</summary>
    public static ArrayMesh BuildArrow(Color head, Color fletching)
    {
        // 縦に積んだ部品を前へ倒し、+Y を -Z に向ける。
        var b = new LowPolyMeshBuilder(83) { ValueJitter = 0.04f, Part = PartKind.Wood };
        b.At(Vector3.Zero, new Vector3(-90f, 0f, 0f));
        b.Loft(5, new Color("d9a566"), [new(0f, 0.011f, 0.011f), new(0.5f, 0.011f, 0.011f)]);
        b.Part = PartKind.Metal;
        b.Loft(4, head, [new(0.48f, 0.036f, 0.036f), new(0.62f, 0.001f, 0.001f)]);
        b.Part = PartKind.Felt;
        for (var i = 0; i < 3; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 3f);
            var outward = new Vector3(sin, 0f, cos) * 0.05f;
            b.Quad(Vector3.Up * 0.02f, (Vector3.Up * -0.02f) + outward, (Vector3.Up * 0.09f) + outward, Vector3.Up * 0.14f, fletching);
        }

        return b.Build();
    }

    /// <summary>杖の柄。先端の飾りは <see cref="BuildStaffHead"/>。</summary>
    public static ArrayMesh BuildStaffShaft(WeaponSkin skin = WeaponSkin.Default)
    {
        var palette = WeaponPalette.For(skin);
        var trim = palette?.Trim ?? Gold;
        var b = LowPolyMeshBuilder.CreateSoft(84, PartKind.Wood);
        b.Loft(6, palette?.Body ?? new Color("a9683f"),
        [
            new(-0.33f, 0.026f, 0.026f), new(0.02f, 0.02f, 0.02f), new(0.05f, 0.028f, 0.028f, Color: palette?.Grip ?? new Color("ff9cc0")),
            new(0.23f, 0.028f, 0.028f), new(0.26f, 0.02f, 0.02f), new(0.4f, 0.023f, 0.023f),
        ]);
        b.Part = PartKind.Metal;
        b.Loft(6, trim, [new(-0.375f, 0.055f, 0.055f), new(-0.345f, 0.04f, 0.04f), new(-0.3f, 0.028f, 0.028f)]);
        b.Part = PartKind.Gloss;
        b.Icosphere(new Vector3(0f, 0.425f, 0f), Vector3.One * 0.036f, palette?.Gem ?? Gold);
        return b.Build();
    }

    /// <summary>杖の先に付いた、水晶玉をはめた星と小さな翼。</summary>
    public static ArrayMesh BuildStaffHead(WeaponSkin skin = WeaponSkin.Default)
    {
        var palette = WeaponPalette.For(skin);
        var b = LowPolyMeshBuilder.CreateSoft(85, PartKind.Metal);
        Span<Vector2> star = stackalloc Vector2[10];
        for (var i = 0; i < star.Length; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / star.Length);
            star[i] = new Vector2(sin, -cos) * (i % 2 == 0 ? 0.165f : 0.08f);
        }

        // 振る面は横のカメラから見えるので、星の表と裏を左右へ向ける。
        b.Glowing = palette is { BodyGlows: true };
        foreach (var side in (ReadOnlySpan<float>)[90f, -90f])
        {
            b.At(new Vector3(0f, StaffHeadY, 0f), new Vector3(0f, side, 0f));
            b.Plate(star, 0.034f, palette?.GetBody(0.75f) ?? new Color("ffd95a"));
        }

        b.AtOrigin();
        b.Part = PartKind.Gloss;
        b.Glowing = palette is not null;
        b.Icosphere(new Vector3(0f, StaffHeadY, 0f), Vector3.One * 0.068f, palette?.Gem ?? new Color("7fe4ff"));
        b.Glowing = false;
        for (var i = 0; palette is not null && i < 5; i++)
        {
            // 星の谷間から放射状に伸びる、結晶や炎。
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * (i + 0.5f) / 5f);
            var outward = new Vector3(0f, -cos, sin);
            palette.AddSpike(b, new Vector3(0f, StaffHeadY, 0f) + (outward * 0.07f), outward, i == 2 ? 0.07f : 0.13f, 0.024f, 0.35f + (i % 2 * 0.3f));
        }

        b.Part = PartKind.Felt;
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 0; i < 2; i++)
            {
                var root = new Vector3(0f, -0.34f + (i * 0.025f), side * 0.03f);
                b.Quad(
                    root + (Vector3.Right * 0.014f), root + new Vector3(0f, 0.04f, side * 0.05f),
                    root + new Vector3(0f, -0.045f + (i * 0.035f), side * (0.17f - (i * 0.04f))), root + (Vector3.Left * 0.014f), palette?.Wing ?? new Color("fff4fb"));
            }
        }

        return b.Build();
    }

    /// <summary>-Z へ飛ぶ、翼を広げた炎の鳥。高さ・幅の半分がおよそ1。</summary>
    public static ArrayMesh BuildPhoenix()
    {
        var b = new LowPolyMeshBuilder(86) { ValueJitter = 0.08f, HueJitter = 0.025f, Glowing = true };
        var flame = new Color("ff7a24");
        var bright = new Color("ffd04a");
        b.Ellipsoid(Vector3.Zero, new Vector3(0.2f, 0.22f, 0.55f), flame, 7, 5);
        b.Icosphere(new Vector3(0f, 0.16f, -0.6f), new Vector3(0.15f, 0.16f, 0.19f), bright);
        b.At(new Vector3(0f, 0.14f, -0.76f), new Vector3(-90f, 0f, 0f));
        b.Loft(4, new Color("fff2b8"), [new(0f, 0.06f, 0.06f), new(0.24f, 0.001f, 0.001f)]);
        b.AtOrigin();
        for (var i = 0; i < 3; i++)
        {
            var crest = new Vector3(0f, 0.28f, -0.55f + (i * 0.09f));
            b.Triangle(crest, crest + new Vector3(0f, 0f, 0.1f), crest + new Vector3(0f, 0.26f - (i * 0.05f), 0.24f), bright);
        }

        // 横からも翼が見えるよう、上へ高く反らせる。
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            for (var i = 0; i < 5; i++)
            {
                var root = new Vector3(side * 0.12f, 0.08f, -0.3f + (i * 0.13f));
                var tip = new Vector3(side * (0.95f - (i * 0.12f)), 1f - (i * 0.2f), 0.1f + (i * 0.2f));
                var middle = root.Lerp(tip, 0.55f) + new Vector3(0f, 0.12f, -0.1f);
                b.Quad(root, middle, tip, root + new Vector3(0f, -0.02f, 0.17f), i % 2 == 0 ? flame : bright);
            }
        }

        for (var i = -1; i <= 1; i++)
        {
            var root = new Vector3(i * 0.07f, 0f, 0.42f);
            b.Quad(root, root + new Vector3(0.09f, 0.05f, 0.35f), root + new Vector3(i * 0.2f, i == 0 ? 0.25f : -0.12f, 1f), root + new Vector3(-0.09f, -0.05f, 0.35f), i == 0 ? bright : flame);
        }

        return b.Build();
    }

    /// <summary>後ろへ炎がなびく、半径1の火球。</summary>
    public static ArrayMesh BuildFireball(Color core, Color flame)
    {
        var b = new LowPolyMeshBuilder(87) { ValueJitter = 0.1f, HueJitter = 0.02f, Glowing = true };
        b.Icosphere(Vector3.Zero, Vector3.One * 0.8f, core);
        for (var i = 0; i < 7; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 7f);
            var outward = new Vector3(cos, sin, 0f);
            var side = new Vector3(-sin, cos, 0f) * 0.34f;
            var root = outward * 0.66f;
            b.Triangle(root - side, root + side, (outward * 0.75f) + (Vector3.Back * (i % 2 == 0 ? 1.9f : 1.3f)), flame);
            b.Triangle(root - side + (Vector3.Forward * 0.35f), root + side, (outward * 1.05f) + (Vector3.Back * 0.6f), flame);
        }

        return b.Build();
    }

    /// <summary>赤熱した割れ目のある、半径1の隕石。</summary>
    public static ArrayMesh BuildMeteor()
    {
        var b = new LowPolyMeshBuilder(88) { ValueJitter = 0.16f, HueJitter = 0.03f, Wobble = 0.09f };
        b.Icosphere(Vector3.Zero, Vector3.One * 0.92f, new Color("7a4238"));
        b.Wobble = 0f;
        for (var i = 0; i < 9; i++)
        {
            // 黄金角で散らした、溶岩の塊。
            var y = 1f - ((i + 0.5f) * 2f / 9f);
            var (sin, cos) = Mathf.SinCos(i * 2.39996f);
            var ring = Mathf.Sqrt(1f - (y * y));
            b.Glowing = true;
            b.Icosphere(new Vector3(cos * ring, y, sin * ring) * 0.8f, Vector3.One * 0.26f, new Color("ffae3a"), 0);
        }

        return b.Build();
    }

    /// <summary>とがった星形の魔法弾。長さの半分が1。</summary>
    public static ArrayMesh BuildMissile()
    {
        var b = new LowPolyMeshBuilder(89) { ValueJitter = 0.06f, Glowing = true };
        b.At(Vector3.Zero, new Vector3(-90f, 0f, 0f));
        b.Loft(5, new Color("b48bff"), [new(-1f, 0.01f, 0.01f), new(0.1f, 0.5f, 0.5f, Color: new Color("f0dcff")), new(0.9f, 0.01f, 0.01f)]);
        return b.Build();
    }

    /// <summary>半径1の魔力球。</summary>
    public static ArrayMesh BuildFlare()
    {
        var b = new LowPolyMeshBuilder(90) { ValueJitter = 0.1f, HueJitter = 0.045f, Glowing = true };
        b.Icosphere(Vector3.Zero, Vector3.One * 0.78f, new Color("c77bff"), 2);
        for (var i = 0; i < 6; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Tau * i / 6f);
            b.Icosphere(new Vector3(cos * 0.95f, sin * 0.95f, 0f), Vector3.One * 0.13f, new Color("ffe27a"), 0);
        }

        return b.Build();
    }
}
