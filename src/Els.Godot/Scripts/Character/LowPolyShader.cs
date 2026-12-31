using Godot;

namespace Els.Game.Character;

/// <summary>
/// 手塗りフィギュア風のシェーダー。頂点カラーに淡い塗りムラを重ね、影は黒ではなく青紫へ寄せる。
/// 頂点カラーのアルファが0.3の面は、暗い所でも自分で光る（天使の輪や水晶）。
/// 頂点カラーのアルファが0.7の面は首や手足の肌、1の面は顔。どちらも塗りムラを付けず、影も浅くしてつるんと見せる。
/// 顔テクスチャを重ねるのは顔の面だけ。
/// </summary>
internal static class LowPolyShader
{
    private static readonly StringName HeatColor = "heat_color";
    private static readonly StringName HeatAmount = "heat_amount";
    private static readonly StringName FlashColor = "flash_color";
    private static readonly StringName FlashAmount = "flash_amount";
    private static readonly StringName FaceTexture = "face_texture";
    private static readonly StringName PaintScale = "paint_scale";
    private static readonly StringName OutlineAmount = "outline_amount";
    private static readonly StringName OutlineColor = "outline_color";
    private static readonly StringName OutlineWidth = "outline_width";
    private static readonly StringName DimExempt = "dim_exempt";
    private static readonly StringName GlitchAmount = "glitch_amount";
    private static readonly StringName GlitchTime = "glitch_time";
    private static readonly StringName GlitchOrigin = "glitch_origin";

    private const string Code = """
        shader_type spatial;
        render_mode cull_disabled, ambient_light_disabled, specular_disabled;

        // 暗転の明るさ（1で通常、0で真っ暗）。背景だけに効かせ、キャラクターは dim_exempt で除く。
        global uniform float freeze_dim;
        uniform float dim_exempt : hint_range(0.0, 1.0) = 0.0;

        uniform vec3 shadow_tint : source_color = vec3(0.70, 0.64, 0.80);
        uniform vec3 light_tint : source_color = vec3(1.0, 0.93, 0.79);
        uniform float light_strength = 0.60;
        uniform float paint_scale = 1.0;
        uniform sampler2D face_texture : source_color, hint_default_transparent, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec3 heat_color : source_color = vec3(1.0, 0.35, 0.24);
        uniform float heat_amount : hint_range(0.0, 1.0) = 0.0;
        uniform vec3 flash_color : source_color = vec3(1.0, 0.16, 0.1);
        uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;

        // デジタル転送の乱れ（0で通常、1で完全に消える）と、その時刻(秒)・足元のワールド座標。
        uniform float glitch_amount : hint_range(0.0, 1.0) = 0.0;
        uniform float glitch_time = 0.0;
        uniform vec3 glitch_origin = vec3(0.0);

        varying vec3 local_position;

        // 面の種類。0 = 通常、0.3 = 光る面、0.7 = 体の肌、1 = 顔。
        varying float face_mask;

        float hash(vec3 p) {
            p = fract(p * 0.3183099 + 0.1);
            p *= 17.0;
            return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float noise(vec3 p) {
            vec3 i = floor(p);
            vec3 f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(
                mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
                mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y),
                f.z);
        }

        void vertex() {
            local_position = VERTEX;
            face_mask = COLOR.a;
            if (glitch_amount > 0.001) {
                // 部品ごとに原点が違うので、足元から測ったワールドの高さで、体全体を同じ帯に切り分ける。
                vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                vec3 body = world - glitch_origin;
                vec3 band = vec3(floor(body.y * 13.0) + 0.37, floor(glitch_time * 22.0) + 0.61, 3.7);
                float torn = step(1.0 - glitch_amount * 0.85, hash(band));
                vec2 slide = vec2(hash(band + 11.3), hash(band + 23.9)) - 0.5;

                // 縦に伸びながら、体の軸へ向かって細る。
                float warp = glitch_amount * glitch_amount;
                body.xz *= 1.0 - warp * 0.78;
                body.y *= 1.0 + warp * 1.35;
                body.xz += slide * torn * mix(0.22, 0.95, glitch_amount);
                VERTEX += inverse(mat3(MODEL_MATRIX)) * (glitch_origin + body - world);
            }
        }

        void fragment() {
            vec3 base = pow(COLOR.rgb, vec3(2.2));

            if (face_mask > 0.5) {
                // 肌はつるんとした無地にし、顔の面だけ、絵の色をそのまま重ねる。
                vec4 face = texture(face_texture, UV);
                base = mix(base, face.rgb, face.a * step(0.85, face_mask));
            } else {
                // 彩度をわずかに落とし、絵の具らしいレトロな発色にする。
                base = mix(vec3(dot(base, vec3(0.3, 0.55, 0.15))), base, 0.86);

                // 絵の具の溜まりのような、面をまたぐ淡い塗りムラ。
                float paint = noise(local_position * 26.0 * paint_scale + 40.0) * 0.6
                    + noise(local_position * 61.0 * paint_scale + 90.0) * 0.4 - 0.5;
                base *= 1.0 + paint * 0.28;
            }

            // 被弾フラッシュは、急降下の発色より優先する。
            vec3 glow_color = mix(heat_color, flash_color, flash_amount);
            float glow = max(heat_amount, flash_amount);
            ALBEDO = mix(base, glow_color, glow * 0.48);
            ROUGHNESS = 1.0;

            // 影の側の色。上を向いた面ほど空の光でわずかに明るい。
            float sky = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y * 0.5 + 0.5;
            vec3 ambient = shadow_tint * mix(0.54, 0.74, sky);

            // 肌の影は、赤みを残した暖かい色にする。
            ambient = mix(ambient, vec3(0.53, 0.43, 0.465), step(0.5, face_mask));
            float dim = mix(freeze_dim, 1.0, dim_exempt);
            EMISSION = (ALBEDO * ambient + glow_color * glow * 0.2) * dim;

            // 光る面。白く飛ばさず、色を保ったまま少しだけグローに掛ける。
            float glowing = step(0.15, face_mask) * step(face_mask, 0.5);
            EMISSION += base * glowing * 0.75 * dim;

            if (glitch_amount > 0.001) {
                vec3 body = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - glitch_origin;
                float line = hash(vec3(floor(body.y * 46.0) + 0.37, floor(glitch_time * 28.0) + 0.61, 5.1));

                // 左の縁をシアン、右の縁をマゼンタへずらし、走査線ごとに色を入れ替える。
                float side = smoothstep(-0.35, 0.35, NORMAL.x + (line - 0.5) * 1.1);
                vec3 split = mix(vec3(0.25, 0.95, 1.0), vec3(1.0, 0.25, 0.85), side);
                float strength = clamp(glitch_amount * 1.5, 0.0, 1.0) * mix(0.3, 1.0, step(0.52, line));
                ALBEDO = mix(ALBEDO, split, strength * 0.7);
                EMISSION = mix(EMISSION, split * 1.7, strength * 0.85);

                if (glitch_amount > 0.35) {
                    // 細かな走査線の粒から欠けていき、1で跡形もなく消える。
                    float dissolve = (glitch_amount - 0.35) / 0.65;
                    vec3 cell = vec3(floor(body.y * 88.0), floor((body.x + body.z) * 30.0), floor(glitch_time * 16.0)) + 0.43;
                    if (mix(hash(cell), line, 0.35) < dissolve * 1.01) {
                        discard;
                    }
                }
            }
        }

        void light() {
            float half_lambert = dot(NORMAL, LIGHT) * 0.5 + 0.5;
            float ramp = smoothstep(0.38, 0.68, half_lambert) * 0.72 + half_lambert * 0.28;
            float shade = 0.12;
            if (face_mask > 0.5) {
                // 頬の丸みと、帽子や前髪の落ち影をほんのり見せる。目元が沈まないよう、ほかの面より影を浅くする。
                ramp = mix(0.26, 0.84, smoothstep(0.45, 0.88, half_lambert));
                shade = 0.22;
            }
            DIFFUSE_LIGHT += ramp * mix(shade, 1.0, ATTENUATION) * light_tint * LIGHT_COLOR / PI * light_strength
                * mix(freeze_dim, 1.0, dim_exempt);
        }
        """;

    /// <summary>スーパーアーマーの赤い輪郭線。外へ膨らませた面の裏側だけを描く。</summary>
    private const string OutlineCode = """
        shader_type spatial;
        render_mode cull_front, unshaded, shadows_disabled;

        uniform float outline_amount : hint_range(0.0, 1.0) = 0.0;
        uniform float outline_width = 0.026;
        uniform vec3 outline_color : source_color = vec3(1.0, 0.14, 0.08);
        uniform float glitch_amount : hint_range(0.0, 1.0) = 0.0;

        void vertex() {
            // 体が乱れている間は、輪郭だけが元の形で残らないよう消す。
            if (outline_amount <= 0.01 || glitch_amount > 0.001) {
                // 面を潰して、何も塗らないようにする。
                VERTEX = vec3(0.0);
            } else {
                // 面ごとに分かれた頂点が角で離れないよう、位置ごとにならした法線へ押し出す。
                vec3 direction = dot(CUSTOM0.xyz, CUSTOM0.xyz) > 0.01 ? normalize(CUSTOM0.xyz) : NORMAL;
                VERTEX += direction * outline_width * outline_amount;
            }
        }

        void fragment() {
            ALBEDO = outline_color;
        }
        """;

    private static Shader? _shader;
    private static Shader? _outlineShader;

    /// <param name="paintScale">塗りムラの細かさ。遠くに置く大きな物ほど下げて、ちらつかない大きな筆致にする。</param>
    /// <param name="dimExempt">暗転で暗くしないか。キャラクターと飛び道具は true、背景は false。</param>
    public static ShaderMaterial CreateMaterial(float paintScale = 1f, bool dimExempt = false)
    {
        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        material.SetShaderParameter(PaintScale, paintScale);
        material.SetShaderParameter(DimExempt, dimExempt ? 1f : 0f);
        material.NextPass = new ShaderMaterial { Shader = _outlineShader ??= new Shader { Code = OutlineCode } };
        return material;
    }

    /// <param name="material"><see cref="CreateMaterial"/> で作ったマテリアル。</param>
    /// <param name="amount">輪郭線の強さ（0で非表示）。</param>
    /// <param name="width">輪郭線の太さ(m)。</param>
    public static void SetOutline(ShaderMaterial material, float amount, float width = 0.026f, Color? color = null)
    {
        var outline = (ShaderMaterial)material.NextPass;
        outline.SetShaderParameter(OutlineAmount, amount);
        outline.SetShaderParameter(OutlineWidth, width);
        outline.SetShaderParameter(OutlineColor, color ?? new Color(1f, 0.14f, 0.08f));
    }

    /// <param name="heat">急降下の発色の強さ（0〜1）。</param>
    /// <param name="flash">被弾フラッシュの強さ（0〜1）。</param>
    public static void SetGlow(ShaderMaterial material, Color heatColor, float heat, Color flashColor, float flash)
    {
        material.SetShaderParameter(HeatColor, heatColor);
        material.SetShaderParameter(HeatAmount, heat);
        material.SetShaderParameter(FlashColor, flashColor);
        material.SetShaderParameter(FlashAmount, flash);
    }

    /// <summary>デジタル転送の乱れを設定する。シアンとマゼンタに割れながら縦に伸び、1 で完全に消える。</summary>
    /// <param name="amount">乱れの強さ（0〜1）。0 なら通常の見た目になる。</param>
    /// <param name="time">乱れを動かす時刻(秒)。</param>
    /// <param name="origin">足元のワールド座標。体のすべての部品へ同じ値を渡す。</param>
    public static void SetGlitch(ShaderMaterial material, float amount, float time, Vector3 origin = default)
    {
        material.SetShaderParameter(GlitchAmount, amount);
        material.SetShaderParameter(GlitchTime, time);
        material.SetShaderParameter(GlitchOrigin, origin);
        ((ShaderMaterial)material.NextPass).SetShaderParameter(GlitchAmount, amount);
    }

    public static void SetFace(ShaderMaterial material, Texture2D face) => material.SetShaderParameter(FaceTexture, face);
}
