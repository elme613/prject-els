using Godot;

namespace Els.Game.View;

/// <summary>体を包む、縁の光る球。スーパーアーマーや無敵を示す。</summary>
public partial class Aura3D : MeshInstance3D
{
    private const string ShaderCode = """
        shader_type spatial;
        render_mode blend_add, unshaded, cull_back, depth_draw_never, shadows_disabled;
        uniform vec4 tint : source_color = vec4(1.0);
        void fragment() {
            float rim = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            ALBEDO = tint.rgb;
            ALPHA = tint.a * (0.08 + pow(rim, 1.8) * smoothstep(1.0, 0.55, rim) * 2.0);
        }
        """;

    private static readonly StringName TintParameter = "tint";

    private readonly ShaderMaterial _material = new() { Shader = new Shader { Code = ShaderCode } };
    private Color _color = Colors.White;
    private float _strength;

    /// <summary>球の直径と、足元から中心までの高さ。</summary>
    public Vector3 Size { get; init; } = new(1.25f, 1.65f, 1.25f);
    public float CenterY { get; init; } = 0.66f;

    public override void _Ready()
    {
        Mesh = new SphereMesh { Radius = 0.5f, Height = 1f };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Position = Vector3.Up * CenterY;
        Visible = false;
    }

    /// <param name="strength">光の強さ（0〜1）。0 へは滑らかに消える。</param>
    public void Render(Color color, float strength, float delta)
    {
        _strength = Mathf.Lerp(_strength, strength, ViewParts.Damp(strength > _strength ? 30f : 12f, delta));
        Visible = _strength > 0.01f;
        if (!Visible)
        {
            return;
        }

        var pulse = Mathf.Sin(Time.GetTicksMsec() * 0.018f);
        Scale = Size * (1f + (pulse * 0.04f));
        if (strength > 0f)
        {
            _color = color;
        }

        // 加算で描くので、弱さは GeometryInstance3D.Transparency ではなくシェーダーの濃さで渡す。
        _material.SetShaderParameter(TintParameter, _color with { A = _strength * (0.85f + (pulse * 0.15f)) });
    }
}
