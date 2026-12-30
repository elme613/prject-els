using Godot;

namespace Els.Game.View;

/// <summary>弓の狙いを示す、細く光る照準ライン。先端に矢じりを付け、角度の変化を見やすくする。</summary>
public partial class AimGuide3D : Node3D
{
    private const float Length = 13f;
    private const float HalfWidth = 0.075f;
    private const float FadeSharpness = 26f;

    private readonly StandardMaterial3D _paint = ViewParts.CreateGlowMaterial();
    private readonly StandardMaterial3D _core = ViewParts.CreateGlowMaterial();
    private float _strength;

    public override void _Ready()
    {
        // 明るい空の前でも見えるよう、色は重ね塗りにして、白い芯だけを加算で光らせる。
        _paint.BlendMode = BaseMaterial3D.BlendModeEnum.Mix;
        _paint.NoDepthTest = _core.NoDepthTest = true;
        _core.RenderPriority = 1;
        var mesh = CreateMesh();
        ViewParts.AddMesh(this, "Line", mesh, _paint, Vector3.Zero).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        var core = ViewParts.AddMesh(this, "Core", mesh, _core, Vector3.Zero);
        core.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        core.Scale = new Vector3(1f, 0.35f, 1f);
        Visible = false;
    }

    /// <param name="origin">矢の出る位置（足元が原点、-Z がラインの +s 向き）。</param>
    /// <param name="aimDegrees">上向きを正とする発射角度。</param>
    public void Render(bool aiming, Vector3 origin, int facing, float aimDegrees, Color color, float delta)
    {
        _strength = Mathf.Lerp(_strength, aiming ? 1f : 0f, ViewParts.Damp(FadeSharpness, delta));
        Visible = _strength > 0.02f;
        if (!Visible)
        {
            return;
        }

        // 放った後は、最後に狙った向きのまま薄れて消える。
        if (aiming)
        {
            Transform = new Transform3D(
                new Basis(Vector3.Up, facing < 0 ? Mathf.Pi : 0f) * new Basis(Vector3.Right, Mathf.DegToRad(aimDegrees)), origin);
        }

        var pulse = 0.85f + (0.15f * Mathf.Sin(Time.GetTicksMsec() * 0.02f));
        _paint.AlbedoColor = color with { A = _strength * pulse };
        _core.AlbedoColor = Colors.White with { A = _strength * pulse * 0.9f };
    }

    public void Clear()
    {
        _strength = 0f;
        Visible = false;
    }

    /// <summary>YZ平面の -Z へ伸びる線と矢じり。中心線が濃く、遠くほど薄れる。</summary>
    private static ArrayMesh CreateMesh()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var side in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            var edge = Vector3.Up * (side * HalfWidth);
            var end = Vector3.Forward * Length;
            Add(Vector3.Zero, 1f);
            Add(edge, 0f);
            Add(end, 0.45f);
            Add(edge, 0f);
            Add(end + edge, 0f);
            Add(end, 0.45f);

            // 画面内に収まる距離に、向きを示す矢じりを並べる。
            foreach (var distance in (System.ReadOnlySpan<float>)[2f, 3.6f, 5.2f])
            {
                var tip = Vector3.Forward * distance;
                Add(tip, 1f);
                Add(tip + new Vector3(0f, side * 0.2f, 0.34f), 0.75f);
                Add(tip + (Vector3.Back * 0.16f), 1f);
            }
        }

        return tool.Commit();

        void Add(Vector3 position, float alpha)
        {
            tool.SetColor(new Color(1f, 1f, 1f, alpha));
            tool.AddVertex(position);
        }
    }
}
