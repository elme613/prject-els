using Godot;

namespace Els.Game.View;

/// <summary>刃の軌道に沿って光る三日月形の斬撃。刃先側が濃く、後ろへ行くほど細く薄くなる。</summary>
public partial class SlashArc3D : MeshInstance3D
{
    private const int Segments = 40;

    private readonly ImmediateMesh _mesh = new();

    public override void _Ready()
    {
        Mesh = _mesh;
        MaterialOverride = ViewParts.CreateGlowMaterial();
        CastShadow = ShadowCastingSetting.Off;
        Visible = false;
    }

    /// <summary>ローカルのYZ平面（-Z が 0°、+Y が 90°）に弧を描く。</summary>
    /// <param name="halo">刃先の外へにじむ光の幅（<paramref name="outerRadius"/> に対する割合）。0 なら付けない。</param>
    public void Draw(float headAngle, float tailAngle, float innerRadius, float outerRadius, Color color, float alpha, float halo = 0f)
    {
        Visible = alpha > 0.01f && Mathf.Abs(headAngle - tailAngle) > 0.02f;
        if (!Visible)
        {
            return;
        }

        _mesh.ClearSurfaces();
        AddRibbon(headAngle, tailAngle, innerRadius, outerRadius, color with { A = alpha * 0.85f }, color with { A = alpha * 0.1f });

        // 刃先に沿う白い芯で、鋭さを出す。
        var core = Colors.White.Lerp(color, 0.2f);
        AddRibbon(
            headAngle, tailAngle, outerRadius - 0.12f, outerRadius + 0.02f, core with { A = alpha }, core with { A = alpha * 0.3f });
        if (halo > 0f)
        {
            AddRibbon(
                headAngle, tailAngle, outerRadius, outerRadius * (1f + halo), color with { A = 0f }, color with { A = alpha * 0.8f });
        }
    }

    private void AddRibbon(float head, float tail, float inner, float outer, Color outerColor, Color innerColor)
    {
        _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i <= Segments; i++)
        {
            var t = (float)i / Segments;
            var angle = Mathf.Lerp(head, tail, t);
            var direction = new Vector3(0f, Mathf.Sin(angle), -Mathf.Cos(angle));
            var fade = Mathf.Pow(1f - t, 1.4f);

            _mesh.SurfaceSetColor(outerColor with { A = outerColor.A * fade });
            _mesh.SurfaceAddVertex(direction * outer);
            _mesh.SurfaceSetColor(innerColor with { A = innerColor.A * fade });
            _mesh.SurfaceAddVertex(direction * Mathf.Lerp(inner, outer, t * t));
        }

        _mesh.SurfaceEnd();
    }
}
