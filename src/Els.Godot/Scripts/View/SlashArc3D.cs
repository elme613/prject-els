using Godot;

namespace Els.Game.View;

/// <summary>
/// 刃の軌道に沿って光るアニメ調エネルギー斬撃トレイル。
/// UVに沿って流れるスピード線ノイズ、尻尾のシャープな千切れ（ディゾルブ）、
/// 刃先の白熱コア→主色→内側の濃色シフトの3段階グラデーションをシェーダーで描画する。
/// </summary>
public partial class SlashArc3D : MeshInstance3D
{
    private const int Segments = 42;

    private static readonly StringName ParamColor = "slash_color";
    private static readonly StringName ParamDeepColor = "deep_color";
    private static readonly StringName ParamAlpha = "slash_alpha";
    private static readonly StringName ParamHalo = "halo_amount";
    private static readonly StringName ParamTime = "local_time";

    private const string SlashShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never;

        uniform vec3 slash_color : source_color = vec3(0.45, 0.85, 1.0);
        uniform vec3 deep_color : source_color = vec3(0.12, 0.28, 0.85);
        uniform float slash_alpha : hint_range(0.0, 1.0) = 1.0;
        uniform float halo_amount : hint_range(0.0, 0.5) = 0.0;
        uniform float local_time = 0.0;

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        float vnoise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(
                mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x),
                mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x),
                f.y
            );
        }

        void fragment() {
            // UV.x = 0 が刃先（ヘッド）、1 が尻尾（テイル）
            // UV.y = 0 が内周、1 が外周（刃先側）
            float u = UV.x;
            float v = UV.y;

            // 斬撃方向に高速に流れるアニメ調スピード線ノイズ
            float n_main = vnoise(vec2(u * 4.2 - local_time * 4.2, v * 15.0));
            float n_fine = vnoise(vec2(u * 9.5 - local_time * 7.0 + 3.1, v * 28.0));
            float streaks = n_main * 0.62 + n_fine * 0.38;

            // 刃先の位置。haloがある技は外周に滲み余白を残す
            float edge_pos = mix(0.92, 0.78, clamp(halo_amount * 2.5, 0.0, 1.0));
            float blade_core = exp(-pow((v - edge_pos) / 0.065, 2.0));
            float outer_halo = smoothstep(1.0, edge_pos, v) * smoothstep(edge_pos - 0.05, edge_pos + 0.04, v);
            float body_grad = smoothstep(0.0, edge_pos, v);

            // 内周と尻尾をノイズでシャープに千切る（アニメVFX調ディゾルブ）
            float tail_decay = pow(clamp(1.0 - u, 0.0, 1.0), 0.75);
            float dissolve_val = body_grad * tail_decay * (0.55 + 0.75 * streaks);
            float cut_threshold = mix(0.68, 0.14, clamp(slash_alpha, 0.0, 1.0)) + u * 0.28;
            float body_mask = smoothstep(cut_threshold, cut_threshold + 0.08, dissolve_val);

            // 外周ハローと先端の滑らかな入り
            float head_in = smoothstep(0.0, 0.035, u);
            float halo_mask = outer_halo * tail_decay * (0.45 + 0.55 * streaks) * clamp(halo_amount * 3.2, 0.0, 1.0);
            float edge_mask = blade_core * pow(clamp(1.0 - u, 0.0, 1.0), 1.15);

            float alpha = clamp((body_mask * 0.88 + edge_mask * 0.95 + halo_mask * 0.55) * head_in * slash_alpha, 0.0, 1.0);
            if (alpha < 0.01) {
                discard;
            }

            // 3段階カラー：内側の濃い色 → 主色（筋の明暗付き） → 刃先の白熱コア
            vec3 base_col = mix(deep_color, slash_color, clamp(body_grad * 1.15 + streaks * 0.28, 0.0, 1.0));
            vec3 streak_col = base_col * (0.88 + 0.52 * smoothstep(0.35, 0.82, streaks));
            vec3 hot_col = mix(slash_color, vec3(1.0, 0.99, 0.97), 0.78);

            // 刃先コアだけHDR輝度を上げてWorldEnvironmentのGlowに乗せる
            vec3 final_col = streak_col * 1.18 + hot_col * edge_mask * 2.15 + slash_color * halo_mask * 1.25;
            ALBEDO = final_col;
            ALPHA = alpha;
        }
        """;

    private static Shader? _shader;

    private readonly ImmediateMesh _mesh = new();
    private ShaderMaterial _material = null!;
    private float _time;

    public override void _Ready()
    {
        Mesh = _mesh;
        _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = SlashShaderCode } };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _time += (float)delta;
        }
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

        _material.SetShaderParameter(ParamColor, color);
        _material.SetShaderParameter(ParamDeepColor, ComputeDeepColor(color));
        _material.SetShaderParameter(ParamAlpha, Mathf.Clamp(alpha, 0f, 1f));
        _material.SetShaderParameter(ParamHalo, Mathf.Clamp(halo, 0f, 0.5f));
        _material.SetShaderParameter(ParamTime, _time);

        var outerWithHalo = outerRadius * (1f + (halo * 0.45f));
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i <= Segments; i++)
        {
            var u = (float)i / Segments;
            var angle = Mathf.Lerp(headAngle, tailAngle, u);
            var direction = new Vector3(0f, Mathf.Sin(angle), -Mathf.Cos(angle));
            var inner = Mathf.Lerp(innerRadius, outerRadius * 0.92f, u * u);

            _mesh.SurfaceSetUV(new Vector2(u, 1f));
            _mesh.SurfaceAddVertex(direction * outerWithHalo);
            _mesh.SurfaceSetUV(new Vector2(u, 0f));
            _mesh.SurfaceAddVertex(direction * inner);
        }

        _mesh.SurfaceEnd();
    }

    /// <summary>主色から色相をわずかにズラして暗くし、アニメ調の奥行きを作る。</summary>
    private static Color ComputeDeepColor(Color color)
    {
        color.ToHsv(out var h, out var s, out var v);
        // 暖色系は赤紫寄り、寒色系は深い青紫寄りへ寄せる
        var shift = h < 0.25f || h > 0.85f ? -0.06f : 0.07f;
        return Color.FromHsv(Mathf.PosMod(h + shift, 1f), Mathf.Clamp(s * 1.15f, 0.55f, 1f), v * 0.38f, 1f);
    }
}