using Godot;

namespace Els.Game.View;

/// <summary>光の演出に使う、単位サイズの形。頂点カラーのアルファで縁を透明に溶かし、UVも各形状に合わせて付与する。</summary>
internal static class GlowMeshes
{
    private const int Segments = 48;

    /// <summary>XZ平面の半径1の輪。外周ほど濃く、innerRadius で透明になる。UV.x=円周(0..1), UV.y=内(0)→外(1)。</summary>
    public static ArrayMesh CreateRing(float innerRadius)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i <= Segments; i++)
        {
            var u = (float)i / Segments;
            var angle = Mathf.Tau * u;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Add(tool, direction, 1f, new Vector2(u, 1f));
            Add(tool, direction * innerRadius, 0f, new Vector2(u, 0f));
        }

        return tool.Commit();
    }

    /// <summary>XY平面の半径1の円。中心が最も明るい。UV.x=角度(0..1), UV.y=中心(0)→外周(1)。</summary>
    public static ArrayMesh CreateDisc()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < Segments; i++)
        {
            var u0 = (float)i / Segments;
            var u1 = (float)(i + 1) / Segments;
            Add(tool, Vector3.Zero, 1f, new Vector2((u0 + u1) * 0.5f, 0f));
            Add(tool, OnCircle(Mathf.Tau * u0), 0f, new Vector2(u0, 1f));
            Add(tool, OnCircle(Mathf.Tau * u1), 0f, new Vector2(u1, 1f));
        }

        return tool.Commit();
    }

    /// <summary>XY平面の、両端が尖った光の筋。長さ・太さとも中心から1。UV=(0..1, 0..1)。</summary>
    public static ArrayMesh CreateStreak()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var x in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            foreach (var y in (System.ReadOnlySpan<float>)[-1f, 1f])
            {
                Add(tool, Vector3.Zero, 1f, new Vector2(0.5f, 0.5f));
                Add(tool, Vector3.Right * x, 0f, new Vector2(x < 0f ? 0f : 1f, 0.5f));
                Add(tool, Vector3.Up * y, 0f, new Vector2(0.5f, y < 0f ? 0f : 1f));
            }
        }

        return tool.Commit();
    }

    /// <summary>XY平面の、足元(Y=0)から高さ1まで立つ光の柱。UV.x=横(0..1), UV.y=足元(0)→上端(1)。</summary>
    public static ArrayMesh CreateBeam()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var x in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            Add(tool, Vector3.Zero, 1f, new Vector2(0.5f, 0f));
            Add(tool, Vector3.Right * x, 0f, new Vector2(x < 0f ? 0f : 1f, 0f));
            Add(tool, Vector3.Up, 0f, new Vector2(0.5f, 1f));
        }

        return tool.Commit();
    }

    /// <summary>XY平面の、上へふくらむ三日月。外側の縁が最も明るい。UV.x=弧(0..1), UV.y=内(0)→外(1)。</summary>
    public static ArrayMesh CreateCrescent()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i <= Segments; i++)
        {
            var t = (float)i / Segments;
            var thickness = Mathf.Sin(t * Mathf.Pi);
            var direction = OnCircle(Mathf.Lerp(0.08f, 0.92f, t) * Mathf.Pi);
            Add(tool, direction, thickness, new Vector2(t, 1f));
            Add(tool, direction * (1f - (0.5f * thickness)), 0f, new Vector2(t, 0f));
        }

        return tool.Commit();
    }

    /// <summary>根元が半径0.35の円に並び、外へ傾いて突き出す光の棘。UV.x=円周(0..1), UV.y=根元(0)→先端(1)。</summary>
    public static ArrayMesh CreateSpikes()
    {
        const int count = 14;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < count; i++)
        {
            var u = (float)i / count;
            var angle = Mathf.Tau * u;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var side = new Vector3(-direction.Z, 0f, direction.X) * 0.075f;
            var length = i % 2 == 0 ? 1f : 0.62f;
            Add(tool, (direction * 0.35f) + side, 0.9f, new Vector2(u, 0f));
            Add(tool, (direction * 0.35f) - side, 0.9f, new Vector2(u + (0.5f / count), 0f));
            Add(tool, (direction * Mathf.Lerp(0.35f, 1f, length)) + (Vector3.Up * length), 0f, new Vector2(u + (0.25f / count), 1f));
        }

        return tool.Commit();
    }

    /// <summary>XZ平面の、長さが不揃いな放射状の地割れ。</summary>
    public static ArrayMesh CreateCracks()
    {
        const int count = 11;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < count; i++)
        {
            var angle = Mathf.Tau * (i + (0.3f * Mathf.Sin(i * 2.4f))) / count;
            var length = 0.72f + (0.28f * Mathf.Sin(i * 4.1f));
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var side = new Vector3(-direction.Z, 0f, direction.X);
            var bend = (direction * (length * 0.5f)) + (side * (0.07f * (i % 2 == 0 ? 1f : -1f)));
            var u = (float)i / count;
            Add(tool, side * 0.05f, 1f, new Vector2(u, 0f));
            Add(tool, side * -0.05f, 1f, new Vector2(u, 0f));
            Add(tool, bend + (side * 0.032f), 0.9f, new Vector2(u, 0.5f));
            Add(tool, side * -0.05f, 1f, new Vector2(u, 0f));
            Add(tool, bend - (side * 0.032f), 0.9f, new Vector2(u, 0.5f));
            Add(tool, bend + (side * 0.032f), 0.9f, new Vector2(u, 0.5f));
            Add(tool, bend + (side * 0.032f), 0.9f, new Vector2(u, 0.5f));
            Add(tool, bend - (side * 0.032f), 0.9f, new Vector2(u, 0.5f));
            Add(tool, direction * length, 0f, new Vector2(u, 1f));
        }

        return tool.Commit();
    }

    private static Vector3 OnCircle(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);

    private static void Add(SurfaceTool tool, Vector3 position, float alpha, Vector2 uv)
    {
        tool.SetColor(new Color(1f, 1f, 1f, alpha));
        tool.SetUV(uv);
        tool.AddVertex(position);
    }
}