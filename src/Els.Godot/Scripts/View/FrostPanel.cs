using Godot;

namespace Els.Game.View;

/// <summary>
/// 背景をぼかして透かす、すりガラス風の角丸の板。親の大きさに合わせて広がり、親の描く文字の後ろに敷かれる。
/// 外側の淡い光も描くので、親より <see cref="Padding"/> だけ大きい。
/// </summary>
internal sealed partial class FrostPanel : ColorRect
{
    private const float Padding = 18f;

    private const string Code = """
        shader_type canvas_item;

        uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear_mipmap;
        uniform vec2 rect_size = vec2(100.0, 40.0);
        uniform float padding = 18.0;
        uniform float radius = 6.0;
        uniform vec4 fill_left : source_color;
        uniform vec4 fill_right : source_color;
        uniform vec4 border : source_color;
        uniform float border_width = 1.2;
        uniform vec4 inner_line : source_color = vec4(0.0);
        uniform float inner_gap = 4.0;
        uniform vec4 glow : source_color = vec4(0.0);

        float box(vec2 p, vec2 extent, float r) {
            vec2 q = abs(p) - extent + r;
            return length(max(q, vec2(0.0))) + min(max(q.x, q.y), 0.0) - r;
        }

        float band(float d, float width, float pixel) {
            return clamp(0.5 + (width * 0.5 - abs(d)) / pixel, 0.0, 1.0);
        }

        vec3 blurred(vec2 uv, vec2 pixel) {
            vec3 sum = textureLod(screen_texture, uv, 3.0).rgb * 2.0;
            sum += textureLod(screen_texture, uv + pixel * vec2(7.0, 3.0), 3.0).rgb;
            sum += textureLod(screen_texture, uv + pixel * vec2(-7.0, -3.0), 3.0).rgb;
            sum += textureLod(screen_texture, uv + pixel * vec2(-3.0, 7.0), 3.0).rgb;
            sum += textureLod(screen_texture, uv + pixel * vec2(3.0, -7.0), 3.0).rgb;
            return sum / 6.0;
        }

        void fragment() {
            vec2 p = UV * (rect_size + padding * 2.0) - padding - rect_size * 0.5;
            float r = min(radius, min(rect_size.x, rect_size.y) * 0.5);
            float d = box(p, rect_size * 0.5, r);
            float pixel = max(fwidth(d), 0.0001);
            float inside = clamp(0.5 - d / pixel, 0.0, 1.0);

            float x = clamp(p.x / rect_size.x + 0.5, 0.0, 1.0);
            float y = clamp(p.y / rect_size.y + 0.5, 0.0, 1.0);
            vec4 fill = mix(fill_left, fill_right, smoothstep(0.05, 0.95, x));
            vec3 color = mix(blurred(SCREEN_UV, SCREEN_PIXEL_SIZE), fill.rgb, fill.a);
            color += (1.0 - smoothstep(0.0, 0.55, y)) * 0.07;
            color = mix(color, inner_line.rgb, inner_line.a * band(d + inner_gap, 1.0, pixel));
            color = mix(color, border.rgb, border.a * band(d + border_width * 0.5, border_width, pixel));

            // 外側は、落ち影と光をなだらかに消す。
            float outside = max(d, 0.0);
            float fade = 1.0 - smoothstep(padding * 0.4, padding, outside);
            float shadow = 0.2 * exp(-outside * 0.45) * fade;
            float light = glow.a * exp(-outside * 0.22) * fade;
            float halo = shadow + light * (1.0 - shadow);
            vec3 halo_color = glow.rgb * light / max(halo, 0.0001);
            COLOR = vec4(mix(halo_color, color, inside), mix(halo, 1.0, inside) * COLOR.a);
        }
        """;

    private static Shader? _shader;

    private readonly ShaderMaterial _material = new() { Shader = _shader ??= new Shader { Code = Code } };

    /// <param name="radius">角の丸み。高さの半分より大きければ、ピル型になる。</param>
    public FrostPanel(float radius)
    {
        Name = "Frost";
        ShowBehindParent = true;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = _material;
        _material.SetShaderParameter("radius", radius);
        _material.SetShaderParameter("padding", Padding);
        Resized += () => _material.SetShaderParameter("rect_size", Size - (Vector2.One * (Padding * 2f)));
    }

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        (OffsetLeft, OffsetTop, OffsetRight, OffsetBottom) = (-Padding, -Padding, Padding, Padding);
    }

    /// <summary>左から右へ移る地の色。透けるほど、ぼかした背景が見える。</summary>
    public void SetFill(Color left, Color right)
    {
        _material.SetShaderParameter("fill_left", left);
        _material.SetShaderParameter("fill_right", right);
    }

    public void SetBorder(Color color, float width)
    {
        _material.SetShaderParameter("border", color);
        _material.SetShaderParameter("border_width", width);
    }

    /// <summary>縁の少し内側に回す、細い線。</summary>
    public void SetInnerLine(Color color) => _material.SetShaderParameter("inner_line", color);

    /// <summary>外側へにじむ光。アルファが強さ。</summary>
    public void SetGlow(Color color) => _material.SetShaderParameter("glow", color);
}
