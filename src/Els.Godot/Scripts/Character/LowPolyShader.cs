using Godot;

namespace Els.Game.Character;

/// <summary>
/// キャラクター・敵・飛び道具用の、ジオラマ模型風のシェーダー。頂点カラーに塗りムラと細かな手触りを重ね、影は黒ではなく青紫〜深緑へ寄せる。
/// 背景には <see cref="View.SceneryShader"/> を使う。
/// 影の側の色は環境光（IRRADIANCE）として渡すので、SSAO の隙間影がそのまま乗る。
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
        render_mode cull_disabled, specular_disabled;

        // 暗転の明るさ（1で通常、0で真っ暗）。背景だけに効かせ、キャラクターは dim_exempt で除く。
        global uniform float freeze_dim;
        uniform float dim_exempt : hint_range(0.0, 1.0) = 0.0;

        // 影の側の色（リニア）。上を向いた面は空の淡い青、下を向いた面は日なたの地面から回る暖かい照り返し。
        uniform vec3 sky_shade = vec3(0.325, 0.35, 0.42);
        uniform vec3 ground_shade = vec3(0.30, 0.245, 0.175);

        // 隙間影（SSAO）の中にも必ず残す、回り込んだ光の割合。
        const float GAP_FILL = 0.3;

        // 肌は沈ませず、赤みを残した暖かい影にする。
        uniform vec3 skin_shade = vec3(0.50, 0.385, 0.385);
        uniform float light_strength = 1.0;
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

        // x に値（0〜1）、yzw にその勾配。勾配は表面の細かな凹凸に使う。
        vec4 noise(vec3 p) {
            vec3 i = floor(p);
            vec3 f = fract(p);
            vec3 u = f * f * (3.0 - 2.0 * f);
            vec3 du = 6.0 * f * (1.0 - f);
            float a = hash(i);
            float b = hash(i + vec3(1, 0, 0));
            float c = hash(i + vec3(0, 1, 0));
            float d = hash(i + vec3(1, 1, 0));
            float e = hash(i + vec3(0, 0, 1));
            float g = hash(i + vec3(1, 0, 1));
            float h = hash(i + vec3(0, 1, 1));
            float j = hash(i + vec3(1, 1, 1));
            float k1 = b - a;
            float k2 = c - a;
            float k3 = e - a;
            float k4 = a - b - c + d;
            float k5 = a - c - e + h;
            float k6 = a - b - e + g;
            float k7 = -a + b + c - d + e - g - h + j;
            return vec4(
                a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z,
                du * vec3(
                    k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z,
                    k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x,
                    k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y));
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
            // MSAA では、面の縁の頂点カラーがわずかに負へ外挿される。pow が NaN になり、グローで白い玉に広がるのを防ぐ。
            vec3 base = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));

            if (face_mask > 0.5) {
                // 肌はつるんとした無地にし、顔の面だけ、絵の色をそのまま重ねる。
                vec4 face = texture(face_texture, UV);
                base = mix(base, face.rgb, face.a * step(0.85, face_mask));
            } else {
                // 絵の具の溜まりのような面をまたぐ塗りムラと、模型の地肌の細かな粒。遠くではちらつく前に消す。
                vec3 p = local_position * paint_scale;
                float texel = length(fwidth(p));
                vec4 broad = noise(p * 26.0 + 40.0);
                vec4 fine = noise(p * 61.0 + 90.0);
                vec4 grit = noise(p * 190.0 + 17.0);
                float fine_fade = 1.0 - smoothstep(0.35, 1.1, texel * 61.0);
                float grit_fade = 1.0 - smoothstep(0.3, 0.9, texel * 190.0);
                float paint = (broad.x - 0.5) * 0.24 + (fine.x - 0.5) * 0.15 * fine_fade + (grit.x - 0.5) * 0.13 * grit_fade;
                vec3 bump = broad.yzw * 0.05 + fine.yzw * 0.075 * fine_fade + grit.yzw * 0.06 * grit_fade;

                base *= 1.0 + paint;

                vec3 tilt = mat3(VIEW_MATRIX) * normalize(mat3(MODEL_MATRIX) * (bump + vec3(1e-5))) * length(bump);
                NORMAL = normalize(NORMAL - (tilt - NORMAL * dot(tilt, NORMAL)));
            }

            // 被弾フラッシュは、急降下の発色より優先する。
            vec3 glow_color = mix(heat_color, flash_color, flash_amount);
            float glow = max(heat_amount, flash_amount);
            ALBEDO = mix(base, glow_color, glow * 0.48);
            ROUGHNESS = 1.0;

            SPECULAR = 0.0;

            // 影の側の色。環境光として渡し、SSAO で隙間と接地面を沈ませる。肌は隙間影で汚れないよう自前の明るさで出す。
            float dim = mix(freeze_dim, 1.0, dim_exempt);
            float skin = step(0.5, face_mask);
            float up = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y;
            vec3 ambient = mix(ground_shade, sky_shade, smoothstep(-0.9, 0.9, up));

            // キャラクターは、帽子や笠の影に入った顔まで読めるよう、影をわずかに浅くする。
            ambient *= 1.0 + 0.22 * dim_exempt;

            // 暗転中は太陽も落ちるので、その分だけキャラクターの環境光を補い、闇の中でも形と色を読ませる。
            ambient = mix(ambient, vec3(0.62, 0.58, 0.68) * mix(0.75, 1.1, up * 0.5 + 0.5), (1.0 - freeze_dim) * dim_exempt);
            float fill = GAP_FILL * (1.0 - dim_exempt);
            IRRADIANCE = vec4(ambient * (1.0 - skin) * (1.0 - fill) * dim, 1.0);
            EMISSION = (ALBEDO * (skin_shade * skin + ambient * (1.0 - skin) * fill) + glow_color * glow * 0.2) * dim;

            // ほのかなリムライト。輪郭線の代わりに、キャラクターを背景から浮き立たせる。地面が一面に白むのを避け、上面では弱める。
            float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0) * (0.45 + 0.55 * clamp(up + 0.4, 0.0, 1.0));
            rim *= mix(0.10 * (1.0 - smoothstep(0.5, 0.9, up)), 0.34, dim_exempt) * (1.0 - skin * 0.6);
            EMISSION += (ALBEDO * 0.7 + 0.12) * vec3(1.0, 0.95, 0.84) * rim * dim;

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
            float facing = dot(NORMAL, LIGHT);
            float dim = mix(freeze_dim, 1.0, dim_exempt);
            if (!LIGHT_IS_DIRECTIONAL) {
                // 結晶や爆発の照り返し。届かない所には何も足さず、光源のすぐそばでも白く飛ばさない。
                float reach = ATTENUATION / (1.0 + ATTENUATION * 1.2);
                DIFFUSE_LIGHT += clamp(facing * 0.7 + 0.3, 0.0, 1.0) * reach * LIGHT_COLOR / PI * dim;
            } else {
                // 面ごとの傾きの差を残しつつ、明暗の境目をはっきりさせる。
                float ramp = mix(smoothstep(-0.05, mix(0.55, 0.4, dim_exempt), facing), max(facing, 0.0), 0.5);
                float shade = 0.0;
                if (face_mask > 0.5) {
                    // 頬の丸みと、帽子や前髪の落ち影をほんのり見せる。目元が沈まないよう、ほかの面より影を浅くする。
                    ramp = mix(0.26, 0.74, smoothstep(0.45, 0.88, facing * 0.5 + 0.5));
                    shade = 0.3;
                }
                DIFFUSE_LIGHT += ramp * mix(shade, 1.0, ATTENUATION) * LIGHT_COLOR / PI * light_strength * dim;
            }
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
