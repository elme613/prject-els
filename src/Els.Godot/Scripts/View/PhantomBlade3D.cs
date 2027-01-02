using Godot;

namespace Els.Game.View;

/// <summary>大剣に重ねて見せる、半透明の巨大な光の剣。刃の形は大剣と同じで、根元から切っ先へ向けて現れ、内側を光の筋が流れる。</summary>
public partial class PhantomBlade3D : MeshInstance3D
{
    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;

        uniform vec3 tint : source_color = vec3(1.0, 0.75, 0.3);
        uniform float power : hint_range(0.0, 1.0) = 0.0;
        uniform float time = 0.0;
        uniform float root_y = 0.0;
        uniform float tip_y = -0.85;
        uniform float half_width = 0.13;

        varying vec3 local;

        void vertex() {
            local = VERTEX;
        }

        void fragment() {
            // along: 0 が鍔、1 が切っ先。across: 0 が刃の中央、1 が刃先。
            float along = clamp((local.y - root_y) / (tip_y - root_y), 0.0, 1.0);
            float width = half_width * (1.0 - smoothstep(0.82, 1.0, along));
            float across = clamp(abs(local.x) / max(width, 0.004), 0.0, 1.0);

            // 現れるときは、根元から切っ先へ向けて光が走る。
            float reveal = 1.0 - smoothstep(power * 1.15 - 0.15, power * 1.15, along);
            float front = exp(-pow((along - power * 1.15 + 0.08) / 0.05, 2.0)) * (1.0 - power);

            float edge = smoothstep(0.5, 1.0, across);
            float ridge = exp(-pow(across / 0.16, 2.0));
            float flow = 0.5 + 0.5 * sin(along * 26.0 - time * 9.0 + sin(local.x * 40.0 + time * 3.0) * 1.3);
            float shimmer = 0.9 + 0.1 * sin(time * 17.0);

            // 明るい昼の背景でも埋もれないよう、加算ではなく半透明で重ね、刃先だけを白熱させてグローに乗せる。
            vec3 hot = mix(tint, vec3(1.0, 0.98, 0.9), 0.72);
            vec3 body = tint * (0.8 + 0.5 * flow);
            ALBEDO = (mix(body, hot * 1.7, clamp(edge + ridge * 0.5, 0.0, 1.0)) + hot * front * 2.0) * shimmer;
            ALPHA = clamp(0.4 + 0.14 * flow + edge * 0.5 + ridge * 0.22 + front, 0.0, 0.96) * reveal * smoothstep(0.0, 0.25, power);
        }
        """;

    private static readonly StringName TintParameter = "tint";
    private static readonly StringName PowerParameter = "power";
    private static readonly StringName TimeParameter = "time";

    private static Shader? _shader;

    private ShaderMaterial _material = null!;
    private float _power;

    /// <summary>現れている度合い（0〜1）。0 なら見えない。</summary>
    public float Power => _power;

    public override void _Ready()
    {
        Mesh = SkillMeshes.BuildPhantomBlade();
        _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = ShaderCode } };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Visible = false;
    }

    /// <param name="shown">出すか。false なら滑らかに消える。</param>
    /// <param name="strength">光の強さ（0〜1）。切れる間際の明滅に使う。</param>
    public void Render(bool shown, float strength, Color color, float delta)
    {
        _power = Mathf.MoveToward(_power, shown ? 1f : 0f, delta * (shown ? 5f : 7f));
        Visible = _power > 0.01f;
        if (!Visible)
        {
            return;
        }

        _material.SetShaderParameter(TintParameter, color * strength);
        _material.SetShaderParameter(PowerParameter, _power);
        _material.SetShaderParameter(TimeParameter, Time.GetTicksMsec() * 0.001f % 1000f);
    }

    public void Clear()
    {
        _power = 0f;
        Visible = false;
    }
}
