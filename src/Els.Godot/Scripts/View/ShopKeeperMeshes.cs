using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ショップの店員のメッシュ。木の椅子に腰掛け、深いフードとローブですべてを隠した人物で、フードの中には <see cref="BuildVoid"/> の闇だけがある。
/// どれも足元が原点で、+Z が正面。
/// </summary>
internal static class ShopKeeperMeshes
{
    /// <summary>首（フードを揺らす軸）の位置。フードと闇のメッシュは、ここが原点。</summary>
    public static readonly Vector3 Neck = new(0f, 1.34f, -0.02f);

    /// <summary>フードの断面の角の数。先端が真上に来るよう偶数にする。</summary>
    private const int HoodSides = 14;

    private static readonly Color Robe = new("74507c");
    private static readonly Color RobeDark = new("553a60");
    private static readonly Color Mantle = new("825a86");
    private static readonly Color Trim = new("d0a04c");
    private static readonly Color Lining = new("33223c");
    private static readonly Color ChairWood = new("9a6a42");
    private static readonly Color ChairDark = new("7a5132");
    private static readonly Color Cushion = new("a8443c");

    /// <summary>肘掛けと高い背もたれの付いた、木の椅子。座面の高さは約0.5m。</summary>
    public static ArrayMesh BuildChair()
    {
        var b = new LowPolyMeshBuilder(910) { ValueJitter = 0.08f, HueJitter = 0.01f, Surface = SurfaceKind.Wood };
        foreach (var side in (ReadOnlySpan<float>)[-0.48f, 0.48f])
        {
            // 後ろ脚は、そのまま背もたれの柱になって少し後ろへ倒れる。
            AddBar(b, new Vector3(side, -0.1f, -0.36f), new Vector3(side, 0.5f, -0.36f), 0.1f, ChairWood);
            AddBar(b, new Vector3(side, 0.45f, -0.36f), new Vector3(side, 1.78f, -0.52f), 0.1f, ChairWood);
            b.Icosphere(new Vector3(side, 1.83f, -0.53f), Vector3.One * 0.085f, Trim, 1);
            AddBar(b, new Vector3(side, -0.1f, 0.34f), new Vector3(side, 0.84f, 0.34f), 0.1f, ChairWood);
            AddBar(b, new Vector3(side, 0.84f, -0.44f), new Vector3(side, 0.86f, 0.42f), 0.12f, ChairDark);
            AddBar(b, new Vector3(side, 0.2f, -0.36f), new Vector3(side, 0.2f, 0.34f), 0.06f, ChairDark);
        }

        AddBar(b, new Vector3(-0.48f, 0.24f, 0.34f), new Vector3(0.48f, 0.24f, 0.34f), 0.06f, ChairDark);
        SceneryMeshes.AddBlock(b, new Vector3(0f, 0.46f, -0.01f), new Vector3(1.04f, 0.09f, 0.84f), ChairWood, 0.02f);
        foreach (var (y, z) in (ReadOnlySpan<(float, float)>)[(1.68f, -0.505f), (1.2f, -0.45f), (0.72f, -0.395f)])
        {
            AddBar(b, new Vector3(-0.48f, y, z), new Vector3(0.48f, y, z), 0.1f, ChairDark);
        }

        for (var i = -1; i <= 1; i++)
        {
            AddBar(b, new Vector3(i * 0.24f, 0.7f, -0.39f), new Vector3(i * 0.24f, 1.66f, -0.505f), 0.085f, ChairWood);
        }

        b.Surface = SurfaceKind.Leaf;
        SceneryMeshes.AddBlock(b, new Vector3(0f, 0.53f, 0.01f), new Vector3(0.84f, 0.09f, 0.76f), Cushion, 0.04f);
        return b.Build();
    }

    /// <summary>腰掛けたローブの体。裾は地面まで垂れ、両手は重ねた袖の中に隠す。</summary>
    public static ArrayMesh BuildBody()
    {
        var b = CreateClothBuilder(911);

        // 裾から脛・膝・腿を通って、腰で折り返して肩まで続く1本の筒。Bend は軸の傾きで、0 なら真上、90 なら真後ろへ伸びる。
        ReadOnlySpan<(float Y, float Z, float Bend, float HalfWidth, float HalfDepth, Color Color)> sections =
        [
            (-0.02f, 0.6f, 0f, 0.47f, 0.27f, Trim),
            (0.05f, 0.59f, 0f, 0.455f, 0.255f, RobeDark),
            (0.3f, 0.54f, 4f, 0.41f, 0.2f, Robe),
            (0.53f, 0.48f, 28f, 0.4f, 0.19f, Robe),
            (0.68f, 0.33f, 72f, 0.4f, 0.19f, Robe),
            (0.71f, 0.14f, 80f, 0.4f, 0.2f, RobeDark),
            (0.76f, -0.05f, 48f, 0.38f, 0.25f, RobeDark),
            (0.94f, -0.13f, 8f, 0.34f, 0.24f, Robe),
            (1.18f, -0.13f, 0f, 0.35f, 0.22f, Robe),
            (1.34f, -0.08f, 0f, 0.2f, 0.17f, Robe),
        ];
        var (rings, colors) = (new Vector3[sections.Length][], new Color[sections.Length]);
        for (var i = 0; i < sections.Length; i++)
        {
            var (y, z, bend, halfWidth, halfDepth, color) = sections[i];
            var (sin, cos) = Mathf.SinCos(Mathf.DegToRad(bend));
            var ring = new Vector3[12];
            for (var j = 0; j < ring.Length; j++)
            {
                // 裾に近いほど、布のひだを深くする。
                var (across, front) = Mathf.SinCos((j + 0.5f) * Mathf.Tau / ring.Length);
                var fold = 1f + ((j & 1) == 0 ? 0.07f : -0.05f) * Mathf.Clamp(1f - (i * 0.2f), 0.25f, 1f);
                var depth = front * halfDepth * fold;
                ring[j] = new Vector3(across * halfWidth * fold, y + (depth * sin), z + (depth * cos));
            }

            (rings[i], colors[i]) = (ring, color);
        }

        b.Loft(rings, band => colors[band], capStart: true, capEnd: true);

        // 飾り帯。腰から前へ垂らす。
        b.Box(new Vector3(0f, 0.9f, 0.125f), new Vector3(0.13f, 0.3f, 0.03f), Trim, 0.01f);

        foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            AddSleeve(b, new Vector3(0.33f * side, 1.16f, -0.08f), new Vector3(0.46f * side, 0.93f, 0.1f), 0.13f, 0.15f, Robe);
            AddSleeve(b, new Vector3(0.46f * side, 0.93f, 0.1f), new Vector3(0.1f * side, 0.9f, 0.4f), 0.15f, 0.17f, Robe);
            AddSleeve(b, new Vector3(0.15f * side, 0.9f, 0.36f), new Vector3(0.1f * side, 0.9f, 0.4f), 0.176f, 0.182f, Trim);
            AddSleeve(b, new Vector3(0.11f * side, 0.9f, 0.392f), new Vector3(0.02f * side, 0.9f, 0.45f), 0.145f, 0.1f, Lining);
        }

        // 肩を覆う短い外套。裾を山形に切る。
        ReadOnlySpan<(float Y, float Rx, float Rz, float Z, Color Color)> mantle =
            [(1.47f, 0.19f, 0.18f, -0.03f, Mantle), (1.36f, 0.31f, 0.26f, -0.06f, Mantle), (1.2f, 0.42f, 0.33f, -0.08f, Mantle), (1.07f, 0.47f, 0.37f, -0.08f, Trim), (1.03f, 0.48f, 0.38f, -0.08f, Trim)];
        var layers = new Vector3[mantle.Length][];
        var layerColors = new Color[mantle.Length];
        for (var i = 0; i < mantle.Length; i++)
        {
            var (y, rx, rz, z, color) = mantle[i];
            layers[i] = LowPolyMeshBuilder.CreateRing(16, new Ring(y, rx, rz, 0f, z));
            layerColors[i] = color;
            for (var j = 0; i >= mantle.Length - 2 && j < layers[i].Length; j += 2)
            {
                layers[i][j].Y -= 0.07f;
            }
        }

        b.Loft(layers, band => layerColors[band]);
        return b.Build();
    }

    /// <summary>前へ深くせり出したフード。縁の内側は、闇へつながる暗い裏地にする。</summary>
    public static ArrayMesh BuildHood()
    {
        var b = CreateClothBuilder(912);

        // 後ろに垂れた先端から、開口部の縁を通って、裏地へ折り返す。
        ReadOnlySpan<(float Z, float Y, float Rx, float Ry, Color Color)> sections =
        [
            (-0.44f, 0.16f, 0.03f, 0.04f, RobeDark),
            (-0.33f, 0.23f, 0.14f, 0.16f, Robe),
            (-0.19f, 0.28f, 0.25f, 0.28f, Mantle),
            (-0.02f, 0.3f, 0.31f, 0.34f, Mantle),
            (0.14f, 0.29f, 0.33f, 0.36f, Mantle),
            (0.25f, 0.28f, 0.325f, 0.36f, Trim),
            (0.29f, 0.28f, 0.31f, 0.345f, Trim),
            (0.28f, 0.28f, 0.275f, 0.31f, Lining),
            (0.1f, 0.28f, 0.25f, 0.285f, Lining),
        ];
        var (rings, colors) = (new Vector3[sections.Length][], new Color[sections.Length]);
        for (var i = 0; i < sections.Length; i++)
        {
            var (z, y, rx, ry, color) = sections[i];
            var ring = new Vector3[HoodSides];
            for (var j = 0; j < HoodSides; j++)
            {
                var (sin, cos) = Mathf.SinCos(j * Mathf.Tau / HoodSides);

                // 先端をとがらせ、前ほど上の縁をせり出させて、顔の位置に深い影を落とす。
                var peak = j == 0 ? 1.16f : 1f;
                ring[j] = new Vector3(rx * sin, y + (ry * cos * peak), z + (Mathf.Max(z, 0f) * 0.45f * cos * peak));
            }

            (rings[i], colors[i]) = (ring, color);
        }

        b.Loft(rings, band => colors[band], capStart: true);
        return b.Build();
    }

    /// <summary>フードの中を満たす闇。<see cref="CreateVoidMaterial"/> で塗り、どこから覗いても顔の代わりにこれだけが見える。</summary>
    public static ArrayMesh BuildVoid()
    {
        var b = new LowPolyMeshBuilder(913) { ValueJitter = 0f, HueJitter = 0f };
        b.Ellipsoid(new Vector3(0f, 0.29f, 0.03f), new Vector3(0.275f, 0.315f, 0.2f), Colors.Black, sides: 16, stacks: 8);
        return b.Build();
    }

    /// <summary>光も霧も影も受けず、常に真っ黒に見える塗り。</summary>
    public static StandardMaterial3D CreateVoidMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = Colors.Black,
        DisableFog = true,
        DisableReceiveShadows = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private static LowPolyMeshBuilder CreateClothBuilder(int seed) => new(seed) { ValueJitter = 0.06f, HueJitter = 0.01f, Surface = SurfaceKind.Smooth };

    /// <summary>2点の間に渡す角材。木目は長手に流す。</summary>
    internal static void AddBar(LowPolyMeshBuilder b, Vector3 from, Vector3 to, float thickness, Color color)
    {
        var axis = (to - from).Normalized();
        b.GrainAxis = axis;
        b.GrainPiece = (b.GrainPiece + 1) % 100;
        b.Transform = GetAlong(from, axis);
        var length = from.DistanceTo(to);
        SceneryMeshes.AddBlock(b, new Vector3(0f, length * 0.5f, 0f), new Vector3(thickness, length, thickness), color, thickness * 0.14f);
        b.AtOrigin();
        b.GrainAxis = Vector3.Zero;
    }

    private static void AddSleeve(LowPolyMeshBuilder b, Vector3 from, Vector3 to, float startRadius, float endRadius, Color color)
    {
        b.Transform = GetAlong(from, (to - from).Normalized());
        b.Loft(9, color, [new(0f, startRadius, startRadius), new(from.DistanceTo(to), endRadius, endRadius)]);
        b.AtOrigin();
    }

    /// <summary>Y 軸を <paramref name="axis"/> へ向けた座標系。</summary>
    private static Transform3D GetAlong(Vector3 origin, Vector3 axis)
    {
        var side = (Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Cross(axis).Normalized();
        return new Transform3D(new Basis(side, axis, side.Cross(axis)), origin);
    }
}
