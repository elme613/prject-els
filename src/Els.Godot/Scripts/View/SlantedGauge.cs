using Godot;

namespace Els.Game.View;

/// <summary>両端を斜めに切った、細いゲージの絵。プレイヤーのゲージとボスのHPバーで共有し、文字は親が上に描く。</summary>
internal sealed partial class SlantedGauge : ColorRect
{
    private const float Padding = 8f;

    private const string Code = """
        shader_type canvas_item;

        uniform vec2 rect_size = vec2(100.0, 20.0);
        uniform float padding = 8.0;
        uniform float slant = 8.0;
        uniform float ratio = 1.0;
        uniform float trail = 0.0;
        uniform float tick = 0.0;
        uniform vec4 fill_left : source_color;
        uniform vec4 fill_right : source_color;
        uniform vec4 trail_color : source_color = vec4(1.0, 0.93, 0.74, 0.9);
        uniform vec4 border : source_color;
        uniform float border_width = 1.2;
        uniform vec4 glow : source_color = vec4(0.0);

        const vec3 GROOVE = vec3(0.063, 0.176, 0.208);

        void fragment() {
            vec2 p = UV * (rect_size + padding * 2.0) - padding;
            float width = rect_size.x - slant;
            float v = p.y / rect_size.y;
            // 斜辺に沿った横の位置。左端が 0、右端が width。
            float u = p.x - slant * (1.0 - v);
            float steep = rect_size.y / length(vec2(rect_size.y, slant));
            float d = max(max(-u, u - width) * steep, max(-p.y, p.y - rect_size.y));
            float pixel = max(fwidth(p.y), 0.0001);
            float inside = clamp(0.5 - d / pixel, 0.0, 1.0);

            vec3 color = mix(GROOVE * 0.75, GROOVE * 1.25, clamp(v, 0.0, 1.0));
            float alpha = 0.66;

            // 中身は、枠との間に細い隙間を残す。
            float gap = border_width + 1.0;
            float inner = clamp(0.5 - (d + gap) / pixel, 0.0, 1.0);
            float span = width - gap * 2.0;
            float along = (u - gap) / span;
            float trail_mask = inner * clamp(0.5 + (trail - along) * span * steep / pixel, 0.0, 1.0) * step(0.0001, trail);
            color = mix(color, trail_color.rgb, trail_mask * trail_color.a);
            alpha = mix(alpha, 1.0, trail_mask * trail_color.a);

            float fill_mask = inner * clamp(0.5 + (ratio - along) * span * steep / pixel, 0.0, 1.0) * step(0.0001, ratio);
            vec3 fill = mix(fill_left.rgb, fill_right.rgb, smoothstep(0.0, 1.0, along));
            fill *= mix(1.1, 0.84, smoothstep(0.15, 1.0, v));
            float gloss = 1.0 - smoothstep(0.0, pixel * 1.5, abs(p.y - gap - 1.2) - 0.5);
            fill = mix(fill, vec3(1.0), gloss * 0.5 + (1.0 - smoothstep(0.1, 0.5, v)) * 0.12);
            // 減っているときは、先端を光らせて残量を読み取りやすくする。
            fill = mix(fill, vec3(1.0), 0.55 * exp(-max(ratio - along, 0.0) * span * 0.35) * step(ratio, 0.999));
            color = mix(color, fill, fill_mask);
            alpha = mix(alpha, 0.96, fill_mask);

            if (tick > 0.0) {
                float nearest = round(along / tick) * tick;
                float line = clamp(0.5 + (0.6 - abs(along - nearest) * span * steep) / pixel, 0.0, 1.0);
                line *= step(0.001, nearest) * step(nearest, 0.999) * inner;
                color = mix(color, GROOVE * 0.8, line * 0.7);
                alpha = mix(alpha, 1.0, line * 0.7);
            }

            float edge = clamp(0.5 + (border_width * 0.5 - abs(d + border_width * 0.5)) / pixel, 0.0, 1.0);
            color = mix(color, border.rgb, edge * border.a);
            alpha = mix(alpha, 1.0, edge * border.a);

            float outside = max(d, 0.0);
            float fade = 1.0 - smoothstep(padding * 0.4, padding, outside);
            float shadow = 0.26 * exp(-outside * 0.6) * fade;
            float light = glow.a * exp(-outside * 0.35) * fade;
            float halo = shadow + light * (1.0 - shadow);
            COLOR = vec4(mix(glow.rgb * light / max(halo, 0.0001), color, inside), mix(halo, alpha, inside) * COLOR.a);
        }
        """;

    private static Shader? _shader;

    private readonly ShaderMaterial _material = new() { Shader = _shader ??= new Shader { Code = Code } };

    public SlantedGauge()
    {
        Name = "Gauge";
        ShowBehindParent = true;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = _material;
        _material.SetShaderParameter("padding", Padding);
        SetBorder(HudStyle.Champagne, 1.2f);
        Resized += () =>
        {
            var size = Size - (Vector2.One * (Padding * 2f));
            _material.SetShaderParameter("rect_size", size);
            _material.SetShaderParameter("slant", GetSlant(size.Y));
        };
    }

    /// <summary>親の上端からゲージまでの高さ。上に名前などを置くときに空ける。</summary>
    public float Top { get; init; }

    /// <summary>斜めに切った端が、高さに対して横へずれる量。</summary>
    public static float GetSlant(float height) => height * 0.45f;

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        (OffsetLeft, OffsetTop, OffsetRight, OffsetBottom) = (-Padding, Top - Padding, Padding, Padding);
    }

    public void SetFill(Color left, Color right)
    {
        _material.SetShaderParameter("fill_left", left);
        _material.SetShaderParameter("fill_right", right);
    }

    /// <param name="trail">削れた分が遅れて縮む跡の位置。0 なら出さない。</param>
    public void SetRatio(float ratio, float trail = 0f)
    {
        _material.SetShaderParameter("ratio", ratio);
        _material.SetShaderParameter("trail", trail);
    }

    /// <summary>全体に対するこの割合ごとに、目盛り線を引く。0 なら引かない。</summary>
    public void SetTick(float interval) => _material.SetShaderParameter("tick", interval);

    public void SetBorder(Color color, float width)
    {
        _material.SetShaderParameter("border", color);
        _material.SetShaderParameter("border_width", width);
    }

    /// <summary>外側へにじむ光。アルファが強さ。</summary>
    public void SetGlow(Color color) => _material.SetShaderParameter("glow", color);
}
