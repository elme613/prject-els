using Godot;

namespace Els.Game.View;

/// <summary>
/// 遺跡のクリスタル用のシェーダー。面の中ほどは向こうが透ける <see cref="StageTheme"/> の色（朝はターコイズ）、面と面の境の稜線と先端は白〜水色に輝かせ、
/// 内側に視差の付いた光の筋を浮かべる。スキル暗転（freeze_dim）では背景と一緒に暗くなる。
/// </summary>
/// <remarks>メッシュの高さは、ローカル座標で約1m（<see cref="SceneryMeshes.BuildCrystals"/>）と、四隅が 0〜1 の面 UV を前提にする。</remarks>
internal static class CrystalShader
{
    private const string Code = """
        shader_type spatial;
        render_mode cull_back, depth_draw_always, diffuse_burley, specular_schlick_ggx;

        global uniform float freeze_dim;

        uniform vec3 deep_color : source_color = vec3(0.03, 0.46, 0.55);
        uniform vec3 body_color : source_color = vec3(0.08, 0.74, 0.77);
        uniform vec3 edge_color : source_color = vec3(0.50, 0.96, 0.96);
        uniform vec3 ridge_color : source_color = vec3(0.90, 1.0, 0.99);
        uniform float glow_strength = 0.85;

        varying vec3 local_position;
        varying vec3 local_view;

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
            local_view = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz - VERTEX;
        }

        void fragment() {
            float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.2);
            float height = clamp(local_position.y, 0.0, 1.0);

            // 表面より奥を2段に分けて覗き、内側に浮かぶ筋と曇りを視差付きで見せる。
            vec3 inward = -normalize(local_view);
            float veins = 0.0;
            for (int i = 1; i <= 2; i++) {
                vec3 p = local_position + inward * 0.06 * float(i);
                float n = noise(p * vec3(15.0, 5.0, 15.0) + float(i) * 7.3);
                veins += (1.0 - smoothstep(0.0, 0.09, abs(n - 0.5))) * (i == 1 ? 0.6 : 0.4);
            }
            float cloud = noise((local_position + inward * 0.09) * vec3(8.0, 3.5, 8.0) + 3.1);

            // 面ごとの明暗は頂点カラーの揺らぎを使う。
            float facet = 0.25 + 1.05 * dot(COLOR.rgb, vec3(0.33));
            vec3 body = mix(deep_color, body_color, clamp(cloud * 0.9 + height * 0.25, 0.0, 1.0)) * facet;
            ALBEDO = mix(body, edge_color, fresnel * 0.4) * 0.5;

            // 稜線。遠くでは細い1本の線に、近くでは内側へにじむ面取りの照りに見せる。根元と地面の境には出さない。
            vec2 width = max(fwidth(UV), vec2(1e-4));
            float side = min(UV.x, 1.0 - UV.x);
            float ridge = 1.0 - smoothstep(width.x * 0.4, width.x * 1.2 + 0.03, side);
            float shoulder = smoothstep(0.5, 0.7, height) * (1.0 - smoothstep(width.y * 0.4, width.y * 1.5 + 0.02, min(UV.y, 1.0 - UV.y)));
            float soft = (1.0 - smoothstep(0.0, 0.3, side)) * 0.16;
            float sparkle = max(ridge, shoulder * 0.8) * (0.45 + 0.55 * height);

            // 先端の面は光を集めて白む。
            float tip = smoothstep(0.66, 1.0, height);
            ALBEDO = mix(ALBEDO, ridge_color * 0.6, clamp(sparkle * 0.55 + tip * 0.25, 0.0, 1.0));

            // 根元の芯から湧く光が、ゆっくり脈打つ。
            float pulse = 0.9 + 0.1 * sin(TIME * 1.3 + MODEL_MATRIX[3].x * 1.7);
            float core = mix(1.0, 0.55, smoothstep(0.0, 0.7, height)) + smoothstep(0.7, 1.0, height) * 0.5;
            vec3 inner = body * core + edge_color * (veins * 0.16 + fresnel * 0.55 + soft + tip * 0.16) + ridge_color * sparkle * 0.52;
            EMISSION = inner * glow_strength * pulse * freeze_dim;

            ROUGHNESS = 0.3;
            SPECULAR = 0.45 * freeze_dim;
            ALPHA = clamp(0.74 + fresnel * 0.3 + veins * 0.1 + sparkle * 0.3 + (1.0 - height) * 0.08, 0.0, 1.0);
        }
        """;

    private static Shader? _shader;

    public static ShaderMaterial CreateMaterial(StageTheme theme)
    {
        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        material.SetShaderParameter("deep_color", theme.CrystalDeep);
        material.SetShaderParameter("body_color", theme.CrystalBody);
        material.SetShaderParameter("edge_color", theme.CrystalEdge);
        material.SetShaderParameter("ridge_color", theme.CrystalRidge);
        material.SetShaderParameter("glow_strength", theme.CrystalGlow);
        return material;
    }
}
