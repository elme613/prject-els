namespace Els.Game.Character;

/// <summary><see cref="LowPolyShader"/> の GLSL。影と光を2〜3段に分け、髪・金具・輪郭の光もくっきりした形で置くアニメ調のセルルック。</summary>
internal static class LowPolyShaderCode
{
    public const string Surface = """
        shader_type spatial;
        render_mode cull_disabled;

        // 暗転の明るさ（1で通常、0で真っ暗）。背景だけに効かせ、キャラクターは dim_exempt で除く。
        global uniform float freeze_dim;
        uniform float dim_exempt : hint_range(0.0, 1.0) = 0.0;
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

        // PartKind の番号。
        const int PLAIN = 0;
        const int GLOW = 6;
        const int WOOD = 7;
        const int HAIR = 8;
        const int KNIT = 10;
        const int GLOSS = 11;
        const int LEATHER = 12;
        const int METAL = 13;
        const int SKIN = 14;
        const int FACE = 20;

        varying flat int part;
        varying vec3 local_position;

        // 部品の上向き（ビュー空間）。髪の流れの向きに使う。
        varying vec3 strand;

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
            strand = (MODELVIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;

            // 0.15 以下は背景の材質の番号なので、どれも無地として扱う。
            part = int(round(COLOR.a * 20.0));
            part = part < GLOW ? PLAIN : part;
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

        bool is_skin(int kind) {
            return kind == SKIN || kind == FACE;
        }

        // 環境光。上を向いた面と下を向いた面の色を、ビュー空間の法線から混ぜる。
        // 暗転中は太陽も落ちるので、その分だけキャラクターの環境光を補い、闇の中でも形と色を読ませる。
        vec3 get_ambient(vec3 sky, vec3 ground, float up) {
            vec3 ambient = mix(ground, sky, smoothstep(-0.9, 0.9, up));
            return mix(ambient, vec3(0.62, 0.58, 0.68) * mix(0.75, 1.1, up * 0.5 + 0.5), (1.0 - freeze_dim) * dim_exempt);
        }

        // 急降下の発色と被弾フラッシュ。フラッシュを優先する。
        vec4 get_glow() {
            return vec4(mix(heat_color, flash_color, flash_amount), max(heat_amount, flash_amount));
        }

        // デジタル転送の色割れと走査線。戻り値は (混ぜる色, 強さ)。欠けた所は描かない。
        vec4 get_split(vec3 body, vec3 normal, out bool lost) {
            float line = hash(vec3(floor(body.y * 46.0) + 0.37, floor(glitch_time * 28.0) + 0.61, 5.1));

            // 左の縁をシアン、右の縁をマゼンタへずらし、走査線ごとに色を入れ替える。
            float side = smoothstep(-0.35, 0.35, normal.x + (line - 0.5) * 1.1);
            vec3 split = mix(vec3(0.25, 0.95, 1.0), vec3(1.0, 0.25, 0.85), side);
            lost = false;
            if (glitch_amount > 0.35) {
                // 細かな走査線の粒から欠けていき、1で跡形もなく消える。
                float dissolve = (glitch_amount - 0.35) / 0.65;
                vec3 cell = vec3(floor(body.y * 88.0), floor((body.x + body.z) * 30.0), floor(glitch_time * 16.0)) + 0.43;
                lost = mix(hash(cell), line, 0.35) < dissolve * 1.01;
            }
            return vec4(split, clamp(glitch_amount * 1.5, 0.0, 1.0) * mix(0.3, 1.0, step(0.52, line)));
        }

        // 影の色。黒へ沈めず、上は青紫、下は地面の照り返しの暖色へ寄せる。肌は赤みを残す。
        uniform vec3 sky_shade = vec3(0.50, 0.47, 0.66);
        uniform vec3 ground_shade = vec3(0.56, 0.44, 0.46);
        uniform vec3 skin_shade = vec3(0.74, 0.55, 0.55);

        void fragment() {
            // MSAA では、面の縁の頂点カラーがわずかに負へ外挿される。pow が NaN になり、グローで白い玉に広がるのを防ぐ。
            vec3 base = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
            float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            vec4 face = texture(face_texture, UV);
            float stitch = fwidth(UV.x);
            if (part == FACE) {
                base = mix(base, face.rgb, face.a);
            } else if (part == KNIT && UV.x > 4.0) {
                // 編み物は、2目ごとの畝を細い線で描く。遠くでは平らな色に溶かす。
                float rib = smoothstep(0.30, 0.44, abs(fract(UV.x * 0.5) - 0.5));
                base *= 1.0 - 0.13 * rib * (1.0 - smoothstep(0.25, 0.9, stitch));
            } else if (part == PLAIN || part == WOOD) {
                // 石や木は、面をまたぐ大きな塗りむらだけを残す。淡い石が日なたで白く飛ばないよう、全体をわずかに沈める。
                base *= 0.82 + 0.12 * smoothstep(0.35, 0.65, noise(local_position * paint_scale * 17.0 + 40.0));
            }

            vec4 glow = get_glow();
            ALBEDO = mix(base, glow.rgb, glow.a * 0.48);
            ROUGHNESS = 1.0;
            SPECULAR = 0.0;
            float dim = mix(freeze_dim, 1.0, dim_exempt);
            float up = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y;
            bool skin = is_skin(part);

            // 影の側の色。大半は発光で出して澄ませ、残りを環境光にして、体の重なりと接地面だけを SSAO で締める。
            vec3 ambient = skin ? mix(skin_shade, get_ambient(skin_shade, skin_shade, up), 1.0 - freeze_dim) : get_ambient(sky_shade, ground_shade, up);
            float settle = skin ? 0.0 : 0.35;
            IRRADIANCE = vec4(ambient * settle * dim, 1.0);
            EMISSION = (ALBEDO * ambient * (1.0 - settle) + glow.rgb * glow.a * 0.2) * dim;

            if (part == GLOW) {
                // 発光する刃。芯は濃く、縁へ向けて明るい色に切り替える。
                float rim = smoothstep(0.50, 0.44, facing) * 0.5 + smoothstep(0.80, 0.72, facing) * 0.5;
                EMISSION += base * (0.62 + 0.55 * rim) * dim;
            }

            if (glitch_amount > 0.001) {
                bool lost;
                vec4 split = get_split((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - glitch_origin, NORMAL, lost);
                ALBEDO = mix(ALBEDO, split.rgb, split.a * 0.7);
                EMISSION = mix(EMISSION, split.rgb * 1.7, split.a * 0.85);
                if (lost) {
                    discard;
                }
            }
        }

        void light() {
            float facing = dot(NORMAL, LIGHT);
            float view_facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            float dim = mix(freeze_dim, 1.0, dim_exempt);
            vec3 light = LIGHT_COLOR / PI * dim;
            if (!LIGHT_IS_DIRECTIONAL) {
                // 結晶や爆発の照り返し。届かない所には何も足さず、光源のすぐそばでも白く飛ばさない。
                float reach = ATTENUATION / (1.0 + ATTENUATION * 1.2);
                DIFFUSE_LIGHT += mix(0.25, 0.85, smoothstep(0.05, 0.2, facing)) * reach * light;
            } else {
                // 影・光・ハイライト寄りの3段。落ち影の縁も同じ硬さに揃える。
                float cast = smoothstep(0.30, 0.62, ATTENUATION);
                float lit = smoothstep(0.02, 0.10, facing) * cast;
                float bright = smoothstep(0.60, 0.68, facing) * cast;
                float tone = lit * 0.80 + bright * 0.16;
                if (part == FACE || part == SKIN) {
                    // 目元が沈まないよう、面の向きの影はごく浅く、帽子と前髪の落ち影だけを1段で見せる。
                    float round_shade = part == FACE ? mix(0.80, 1.0, smoothstep(0.02, 0.22, facing)) : mix(0.34, 1.0, smoothstep(0.0, 0.12, facing));
                    tone = 0.72 * round_shade * mix(0.48, 1.0, cast);
                }
                DIFFUSE_LIGHT += tone * light;

                vec3 halfway = normalize(LIGHT + VIEW);
                float gleam = clamp(dot(NORMAL, halfway), 0.0, 1.0);
                vec3 tint = mix(ALBEDO, vec3(1.0), 0.72);
                float visible = mix(0.35, 1.0, cast);
                if (part == HAIR) {
                    // 天使の輪。髪の流れに直交する光の帯を、毛束に沿ってぎざぎざに切る。視線と太陽の両方で上下に動く。
                    vec3 flow = normalize(strand - NORMAL * dot(strand, NORMAL));
                    float azimuth = atan(local_position.x, -local_position.z);
                    float tooth = abs(fract(azimuth * 4.2) - 0.5) * 2.0;
                    float fine = abs(fract(azimuth * 11.3 + 0.3) - 0.5) * 2.0;
                    float across = dot(flow, halfway) - 0.10 + tooth * 0.12 + fine * 0.05;
                    float ring = smoothstep(0.125, 0.10, abs(across)) * smoothstep(0.30, 0.45, view_facing);
                    SPECULAR_LIGHT += tint * ring * 0.62 * visible * light;
                } else if (part == GLOSS) {
                    float spot = smoothstep(0.955, 0.965, gleam) + 0.30 * smoothstep(0.86, 0.88, gleam);
                    SPECULAR_LIGHT += tint * spot * 0.75 * visible * light;
                } else if (part == METAL) {
                    // 金具は、面を斜めに横切る太さの違う2本の光で見せる。
                    float sweep = fract(dot(local_position * paint_scale, vec3(2.2, 3.1, 1.2)) + dot(VIEW.xy, vec2(0.9, 1.2)));
                    float band = smoothstep(0.40, 0.415, sweep) * smoothstep(0.56, 0.545, sweep) + smoothstep(0.62, 0.63, sweep) * smoothstep(0.68, 0.67, sweep);
                    SPECULAR_LIGHT += tint * (band * mix(0.5, 0.16, smoothstep(0.25, 0.75, ALBEDO.g)) + smoothstep(0.93, 0.95, gleam) * 0.4) * visible * light;
                } else if (part == GLOW) {
                    SPECULAR_LIGHT += tint * smoothstep(0.95, 0.96, gleam) * 0.6 * light;
                } else if (part == LEATHER || part == WOOD) {
                    SPECULAR_LIGHT += tint * smoothstep(0.90, 0.92, gleam) * 0.16 * visible * light;
                }

                // 太陽側だけに出す、くっきりしたリムライト。
                float rim = smoothstep(0.62, 0.70, 1.0 - view_facing) * smoothstep(0.05, 0.30, facing);
                rim *= mix(0.45, 1.0, cast) * (part == FACE ? 0.35 : 1.0);
                SPECULAR_LIGHT += mix(ALBEDO, vec3(1.0, 0.97, 0.88), 0.45) * rim * 0.62 * light;
            }
        }
        """;

    /// <summary>
    /// 輪郭線。外へ膨らませた面の裏側だけを描く。スーパーアーマーなどの太い線を優先し、それがなければ、部位の色を沈めた極細の線を引く。
    /// </summary>
    public const string Outline = """
        shader_type spatial;
        render_mode cull_front, unshaded, shadows_disabled;

        uniform float outline_amount : hint_range(0.0, 1.0) = 0.0;
        uniform float outline_width = 0.026;
        uniform vec3 outline_color : source_color = vec3(1.0, 0.14, 0.08);
        uniform float glitch_amount : hint_range(0.0, 1.0) = 0.0;

        // 極細の線の太さ。画面の高さに対する割合と、遠くで太りすぎないための上限(m)。
        const float INK_SCREEN = 0.0016;
        const float INK_MAX = 0.0085;
        const int GLOW = 6;

        varying flat int part;

        void vertex() {
            part = int(round(COLOR.a * 20.0));
            float width = outline_width * outline_amount;
            if (outline_amount <= 0.01) {
                float depth = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
                width = min(INK_SCREEN * 2.0 * depth / abs(PROJECTION_MATRIX[1][1]), INK_MAX);
            }
            // 体が乱れている間は、輪郭だけが元の形で残らないよう消す。
            if (width <= 0.0002 || glitch_amount > 0.001) {
                // 面を潰して、何も塗らないようにする。
                VERTEX = vec3(0.0);
            } else {
                // 面ごとに分かれた頂点が角で離れないよう、位置ごとにならした法線へ押し出す。
                vec3 direction = dot(CUSTOM0.xyz, CUSTOM0.xyz) > 0.01 ? normalize(CUSTOM0.xyz) : NORMAL;
                VERTEX += direction * width;
            }
        }

        void fragment() {
            ALBEDO = outline_color;
            if (outline_amount <= 0.01) {
                // 部位の色の彩度を上げて沈める。発光する面は、焦げた縁のような濃い色にする。
                vec3 base = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));
                vec3 deep = base * mix(base, vec3(1.0), 0.25);
                ALBEDO = part == GLOW ? deep * 0.85 : deep * vec3(0.42, 0.30, 0.40) + vec3(0.012, 0.007, 0.014);
            }
        }
        """;
}
