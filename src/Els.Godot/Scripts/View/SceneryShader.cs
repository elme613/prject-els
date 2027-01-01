using System;
using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 背景用のPBRシェーダー。太陽・結晶の光・空の映り込みは Godot 標準のライティングに任せ、ここでは色・法線・ラフネスだけを決める。
/// メッシュに UV はないので、<see cref="SurfaceTextures"/> の凹凸を面の向きごとに3方向から投影する（トライプラナー）。
/// 質感は面ごとの <see cref="SurfaceKind"/> で切り替え、色は頂点カラーに <see cref="StageTheme"/> を掛けて決める。
/// </summary>
internal static class SceneryShader
{
    private static readonly StringName SurfaceMaps = "surface_maps";
    private static readonly StringName SurfaceShape = "surface_shape";
    private static readonly StringName SurfaceGloss = "surface_gloss";
    private static readonly StringName SurfaceTone = "surface_tone";
    private static readonly StringName ColorDepth = "color_depth";
    private static readonly StringName MossAmount = "moss_amount";
    private static readonly StringName FoliageA = "foliage_a";
    private static readonly StringName FoliageB = "foliage_b";
    private static readonly StringName FoliageShift = "foliage_shift";
    private static readonly StringName FoliageValue = "foliage_value";
    private static readonly StringName SurfaceTint = "surface_tint";
    private static readonly StringName SkyShade = "sky_shade";
    private static readonly StringName GroundShade = "ground_shade";

    private const string Code = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

        // スキル暗転の明るさ（1で通常、0で真っ暗）。
        global uniform float freeze_dim;

        const int KINDS = 8;
        const int WOOD = 2;
        const int BARK = 3;
        const int LEAF = 5;
        const int MOSS = 6;
        const float MOSS_LAYER = 5.0;

        // 標準の拡散反射は、斜めの面が塗り絵のように明るく出ない。その分を地の色で補う。
        const float ALBEDO_GAIN = 1.15;

        // 隙間影（SSAO）の中にも必ず残す、回り込んだ光の割合。
        const float GAP_FILL = 0.3;

        // 凹凸のテクスチャ。RG = 法線、B = 高さ、A = ラフネスのむら。層が模様の種類。
        uniform sampler2DArray surface_maps : filter_linear_mipmap_anisotropic, repeat_enable;

        // 材質ごとの (層, 1mあたりの枚数, 縦の枚数の比, 法線の強さ)・(ラフネスの下限, 上限, 鏡面反射)・(濃淡, 透ける光)。
        uniform vec4 surface_shape[KINDS];
        uniform vec4 surface_gloss[KINDS];
        uniform vec4 surface_tone[KINDS];

        // 塗りの深さ。上げるほど中間の色が濃く沈み、淡い頂点カラーを模型らしい発色にする。
        uniform float color_depth = 1.0;

        // 上を向いた石の面に、まだらに乗せる苔の量。
        uniform float moss_amount : hint_range(0.0, 1.0) = 0.0;

        // ステージの時間帯に合わせた色替え。葉・草・苔は2色の間へ寄せ、それ以外の面には色を掛ける。
        uniform vec3 foliage_a : source_color = vec3(1.0);
        uniform vec3 foliage_b : source_color = vec3(1.0);
        uniform float foliage_shift : hint_range(0.0, 1.0) = 0.0;
        uniform float foliage_value = 1.0;
        uniform vec3 surface_tint : source_color = vec3(1.0);

        // 影の側の色（リニア）。上を向いた面は空、下を向いた面は地面からの照り返し。
        uniform vec3 sky_shade = vec3(0.325, 0.35, 0.42);
        uniform vec3 ground_shade = vec3(0.30, 0.245, 0.175);

        varying flat int kind;

        // 拡大を織り込んだ物の中の位置(m)と、面の向き・木目の座標軸。面ごとに平らなので補間しない。
        varying vec3 solid;
        varying flat vec3 face;
        varying flat vec3 side_axis;
        varying flat vec3 grain_axis;

        // 同じメッシュや隣の板が同じ模様に見えないよう、置いた場所と材ごとにずらす量。
        varying flat vec3 shift;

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

        // 明暗の差を残したまま、葉の色をテーマの色へ寄せる。
        vec3 tint_foliage(vec3 color, float amount, float pick) {
            float value = dot(color, vec3(0.3, 0.55, 0.15));
            vec3 target = mix(foliage_a, foliage_b, pick);
            return mix(color, target * foliage_value * value / max(dot(target, vec3(0.3, 0.55, 0.15)), 0.02), amount * foliage_shift);
        }

        // 法線マップの xy を、表面の傾きに直す。
        vec2 to_slope(vec2 encoded) {
            vec2 n = encoded * 2.0 - 1.0;
            return n / sqrt(max(1.0 - dot(n, n), 0.1));
        }

        void vertex() {
            vec3 size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
            solid = VERTEX * size;
            face = normalize(NORMAL / size);

            // 頂点カラーのアルファは材質の番号、UV は木目の向き（x, z）と材ごとの番号。
            kind = clamp(int(round(COLOR.a * 50.0)), 0, KINDS - 1);
            vec2 piece = round(UV / 4.0);
            vec2 flow = UV - piece * 4.0;
            grain_axis = vec3(0.0, 1.0, 0.0);
            side_axis = vec3(1.0, 0.0, 0.0);
            if (dot(flow, flow) > 0.0001) {
                grain_axis = normalize(vec3(flow.x, sqrt(max(1.0 - dot(flow, flow), 0.0)), flow.y));
                side_axis = normalize(cross(grain_axis, abs(grain_axis.y) < 0.95 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
            }
            vec3 origin = floor(MODEL_MATRIX[3].xyz * 8.0) + vec3(piece.x, piece.y, 0.0);
            shift = vec3(hash(origin), hash(origin + 5.3), hash(origin + 11.9)) * 7.0;
        }

        void fragment() {
            vec4 shape = surface_shape[kind];
            vec4 gloss = surface_gloss[kind];
            vec4 tone = surface_tone[kind];
            vec3 flat_normal = FRONT_FACING ? face : -face;

            // 木目の座標系（Y が長手）で3方向から投影する。暗黙の微分は分岐の中で使えないので、先に求めておく。
            mat3 grain = mat3(side_axis, grain_axis, cross(side_axis, grain_axis));
            vec3 tiling = vec3(1.0, shape.z, 1.0) * shape.y;
            vec3 p = (solid * grain) * tiling;
            vec3 dx = dFdx(p);
            vec3 dy = dFdy(p);
            p += shift;
            vec3 weight = pow(abs(flat_normal * grain), vec3(6.0));
            weight /= weight.x + weight.y + weight.z;

            // 寄与の小さい向きは読まない。多くの面は、1方向だけで済む。
            weight = max(weight - 0.04, vec3(0.0));
            weight /= weight.x + weight.y + weight.z;
            vec3 slope = vec3(0.0);
            vec2 detail = vec2(0.0);
            if (weight.x > 0.0) {
                vec4 map = textureGrad(surface_maps, vec3(p.zy, shape.x), dx.zy, dy.zy);
                slope.zy += to_slope(map.rg) * weight.x;
                detail += map.ba * weight.x;
            }
            if (weight.y > 0.0) {
                vec4 map = textureGrad(surface_maps, vec3(p.xz, shape.x), dx.xz, dy.xz);
                slope.xz += to_slope(map.rg) * weight.y;
                detail += map.ba * weight.y;
            }
            if (weight.z > 0.0) {
                vec4 map = textureGrad(surface_maps, vec3(p.xy, shape.x), dx.xy, dy.xy);
                slope.xy += to_slope(map.rg) * weight.z;
                detail += map.ba * weight.z;
            }
            slope = (grain * slope) * shape.w;
            float rough = mix(gloss.x, gloss.y, detail.y);
            float specular = gloss.z;

            // MSAA では、面の縁の頂点カラーがわずかに負へ外挿される。pow が NaN になるのを防ぐ。
            vec3 base = pow(max(COLOR.rgb, vec3(0.0)), vec3(2.2));

            // 葉や苔は彩度ごと深くし、木・土・石は赤く焼けないよう明るさだけを沈める。
            float leafy = smoothstep(-0.03, 0.04, base.g - base.r);
            float foliage = kind == WOOD || kind == BARK ? 0.0
                : max(leafy, smoothstep(0.62, 0.78, base.g / max(base.r, 0.001)) * (1.0 - smoothstep(0.32, 0.45, base.b / max(base.r, 0.001))));

            // 木は1本ごとに、地面は場所ごとに色を散らす。
            float pick = smoothstep(0.25, 0.75, noise(MODEL_MATRIX[3].xyz * 0.9 + solid * 0.16 + 23.0));
            float value = max(dot(base, vec3(0.3, 0.55, 0.15)), 0.001);
            base = mix(base * pow(value, color_depth - 1.0), pow(base, vec3(color_depth)), leafy);
            base = mix(tint_foliage(base, foliage, pick), base * surface_tint, 1.0 - foliage);

            // 模様の繰り返しが目立たないよう、面をまたぐ大きなむらを重ねる。
            float mottle = noise(solid * 2.7 + shift + 40.0) - 0.5;
            base *= 1.0 + mottle * 0.16 + (detail.x - 0.5) * tone.x;

            if (moss_amount > 0.0 && kind == 0) {
                // 石の上面へ、ふちのぼけた苔を盛る。凹んだ所から先に生える。
                float top = smoothstep(0.35, 0.8, (MODEL_MATRIX * vec4(flat_normal / vec3(length(MODEL_MATRIX[0].xyz)), 0.0)).y);
                float shape_noise = noise(solid * 1.55 + 61.0) * 0.62 + noise(solid * 7.5 + 5.0) * 0.26 + (1.0 - detail.x) * 0.12;
                float cover = smoothstep(0.60, 0.72, shape_noise) * top * moss_amount;
                vec4 map = textureGrad(surface_maps, vec3(p.xz * 1.4, MOSS_LAYER), dx.xz * 1.4, dy.xz * 1.4);
                vec2 fluff = to_slope(map.rg) * 0.7;
                base = mix(base, tint_foliage(vec3(0.165, 0.205, 0.042), 1.0, pick) * (0.62 + map.b * 0.85), cover * 0.88);
                slope = mix(slope, vec3(fluff.x, 0.0, fluff.y), cover);
                rough = mix(rough, 0.92, cover);
                specular = mix(specular, 0.15, cover);
            }

            // 高さの勾配を面に沿う成分だけにして傾ける。投影の向きや表裏によらず、凹凸の向きが揃う。
            vec3 bent = normalize(flat_normal + slope - flat_normal * dot(slope, flat_normal));
            mat3 to_world = mat3(normalize(MODEL_MATRIX[0].xyz), normalize(MODEL_MATRIX[1].xyz), normalize(MODEL_MATRIX[2].xyz));
            vec3 world_normal = to_world * bent;
            NORMAL = normalize(mat3(VIEW_MATRIX) * world_normal);

            // 太陽と結晶の光は地の色ごと、空の映り込みは鏡面反射ごと暗転させる。
            ALBEDO = base * ALBEDO_GAIN * freeze_dim;
            METALLIC = 0.0;
            ROUGHNESS = clamp(rough, 0.05, 1.0);
            SPECULAR = specular * freeze_dim;
            BACKLIGHT = ALBEDO * tone.y;

            // 影の側の色。環境光として渡し、窪みと SSAO の隙間だけを沈ませる。一部は発光で残し、黒く潰さない。
            vec3 ambient = mix(ground_shade, sky_shade, smoothstep(-0.9, 0.9, world_normal.y)) / ALBEDO_GAIN;
            AO = mix(1.0, smoothstep(-0.1, 0.55, detail.x), 0.3);
            IRRADIANCE = vec4(ambient * (1.0 - GAP_FILL), 1.0);
            EMISSION = ALBEDO * ambient * GAP_FILL;
        }
        """;

    private static Shader? _shader;

    /// <param name="theme">ステージの時間帯の色。</param>
    /// <param name="colorDepth">塗りの深さ。1 で頂点カラーのまま、上げるほど濃い発色になる。</param>
    /// <param name="moss">上を向いた切り石の面へまだらに乗せる苔の量（0〜1）。</param>
    public static ShaderMaterial CreateMaterial(StageTheme theme, float colorDepth, float moss = 0f)
    {
        var kinds = Enum.GetValues<SurfaceKind>();
        var (shape, gloss, tone) = (new Vector4[kinds.Length], new Vector4[kinds.Length], new Vector4[kinds.Length]);
        foreach (var kind in kinds)
        {
            var preset = SurfacePreset.Get(kind);
            shape[(int)kind] = new Vector4((float)preset.Pattern, 1f / preset.TileMeters, 1f / preset.Stretch, preset.NormalDepth);
            gloss[(int)kind] = new Vector4(preset.Roughness.X, preset.Roughness.Y, preset.Specular, 0f);
            tone[(int)kind] = new Vector4(preset.Relief, preset.Backlight, 0f, 0f);
        }

        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        material.SetShaderParameter(SurfaceMaps, SurfaceTextures.Shared);
        material.SetShaderParameter(SurfaceShape, shape);
        material.SetShaderParameter(SurfaceGloss, gloss);
        material.SetShaderParameter(SurfaceTone, tone);
        material.SetShaderParameter(ColorDepth, colorDepth);
        material.SetShaderParameter(MossAmount, moss);
        material.SetShaderParameter(FoliageA, theme.FoliageA);
        material.SetShaderParameter(FoliageB, theme.FoliageB);
        material.SetShaderParameter(FoliageShift, theme.FoliageShift);
        material.SetShaderParameter(FoliageValue, theme.FoliageValue);
        material.SetShaderParameter(SurfaceTint, theme.SurfaceTint);
        material.SetShaderParameter(SkyShade, theme.SkyShade);
        material.SetShaderParameter(GroundShade, theme.GroundShade);
        return material;
    }
}
