using System;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 森の空気感。木々の間から斜めに差し込む木漏れ日と、漂う光の粒をラインに沿って置く。
/// 木漏れ日は必ずプレイレーンより奥に立て、どちらもスキル暗転（freeze_dim）で一緒に消える。
/// </summary>
internal sealed class StageAtmosphere
{
    /// <summary>光の筋の向き（ラインの進行方向・上・手前）。太陽の向きのうち、手前への傾きだけを抑えてレーンに被せない。</summary>
    private readonly Vector3 _shaftSlope;

    /// <summary>光の粒を、1つの発生源が受け持つラインの長さ(m)。</summary>
    private const float MoteSpan = 12f;

    private const string ShaftCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;

        global uniform float freeze_dim;

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
        uniform vec3 light_color : source_color = vec3(1.0, 0.92, 0.70);
        uniform float strength = 0.66;

        varying flat float seed;
        varying float view_fade;

        float hash(float n) {
            return fract(sin(n) * 43758.5453);
        }

        float noise(float x) {
            float i = floor(x);
            float f = fract(x);
            return mix(hash(i), hash(i + 1.0), f * f * (3.0 - 2.0 * f));
        }

        void vertex() {
            // 光の筋の軸のまわりだけを回して、いつもカメラへ正面を向ける。
            vec3 center = MODEL_MATRIX[3].xyz;
            vec3 axis = MODEL_MATRIX[1].xyz;
            vec3 to_camera = CAMERA_POSITION_WORLD - center;
            vec3 side = normalize(cross(axis, to_camera)) * length(MODEL_MATRIX[0].xyz);
            VERTEX = (VIEW_MATRIX * vec4(center + side * VERTEX.x + axis * VERTEX.y, 1.0)).xyz;
            seed = fract(center.x * 0.137 + center.z * 0.291) * 100.0;

            // 軸に沿って覗き込む向きでは、板が潰れて見える前に消す。
            view_fade = 1.0 - smoothstep(0.6, 0.92, abs(dot(normalize(axis), normalize(to_camera))));
        }

        void fragment() {
            // 下へ行くほど広がる筋にする。UV.y は上端が0。
            float across = (UV.x - 0.5) * 2.0 / mix(0.62, 1.0, UV.y);
            float sides = pow(clamp(1.0 - across * across, 0.0, 1.0), 2.0);
            float ends = smoothstep(0.0, 0.3, UV.y) * (1.0 - smoothstep(0.42, 1.0, UV.y));

            // 枝葉の隙間から漏れる細い筋。ゆっくり横へ流れて明滅する。
            float streaks = noise(across * 2.6 + seed + TIME * 0.07) * 0.6 + noise(across * 6.3 - seed - TIME * 0.11) * 0.4;
            float shimmer = 0.72 + 0.28 * sin(TIME * (0.22 + hash(seed) * 0.2) + seed);

            // 木や柱と交わる所と、カメラの目の前では、境目を見せずに溶かす。
            vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_texture, SCREEN_UV).r, 1.0);
            float contact = smoothstep(0.0, 2.0, VERTEX.z - behind.z / behind.w);
            float near = smoothstep(2.0, 6.0, -VERTEX.z);

            ALBEDO = light_color * strength;
            ALPHA = sides * ends * smoothstep(0.0, 0.95, streaks) * shimmer * view_fade * contact * near * freeze_dim;
        }
        """;

    private const string MoteCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

        global uniform float freeze_dim;

        uniform sampler2D glow_texture : source_color, filter_linear_mipmap, repeat_disable;
        uniform float brightness = 1.7;

        varying flat float phase;

        void vertex() {
            float size = length(MODEL_MATRIX[0].xyz);
            MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
            phase = fract(float(INSTANCE_ID) * 0.618034) * TAU;
        }

        void fragment() {
            float twinkle = 0.5 + 0.5 * sin(TIME * (0.9 + phase * 0.16) + phase * 5.0);
            float near = smoothstep(1.5, 4.0, -VERTEX.z);
            ALBEDO = COLOR.rgb * brightness;
            ALPHA = texture(glow_texture, UV).a * COLOR.a * mix(0.22, 1.0, twinkle * twinkle) * near * freeze_dim;
        }
        """;

    private static Shader? _shaftShader;
    private static Shader? _moteShader;

    private readonly Stage3D _stage;
    private readonly StageTheme _theme;
    private readonly Node3D _root;
    private readonly int _seed;
    private readonly Random _random;

    public StageAtmosphere(Stage3D stage, Node3D root, int seed)
    {
        _stage = stage;
        _root = root;
        _seed = seed;
        _theme = stage.Theme;
        _shaftSlope = new Vector3(0.5f * Mathf.Sign(_theme.SunAngles.Y), 0.72f, 0.04f).Normalized();

        // 既存の飾りの配置を変えないよう、乱数は別に持つ。
        _random = new Random(seed ^ 0x5A17);
    }

    public void Build()
    {
        BuildShafts();
        BuildMotes();
    }

    /// <summary>奥〜中景に、太さと奥行きの違う木漏れ日を2〜3本ずつまとめて差し込ませる。</summary>
    private void BuildShafts()
    {
        var material = new ShaderMaterial { Shader = _shaftShader ??= new Shader { Code = ShaftCode } };
        material.SetShaderParameter("light_color", _theme.ShaftColor);
        material.SetShaderParameter("strength", _theme.ShaftStrength);

        // 頂点シェーダーで軸のまわりに回すので、どの向きでも画面外と誤判定されない大きさを持たせる。
        var mesh = new QuadMesh { Size = Vector2.One, CustomAabb = new Aabb(new Vector3(-1f, -0.5f, -1f), new Vector3(2f, 1f, 2f)) };
        for (var s = -6f; s < _stage.Length + 10f; s += Range(6f, 9f))
        {
            var count = _random.Next(2, 4);
            for (var i = 0; i < count; i++)
            {
                AddShaft(mesh, material, s + (i * Range(1.1f, 2f)), -Range(4.2f, 8.5f), Range(11f, 15f), Range(1.1f, 2.6f));
            }
        }
    }

    private void AddShaft(Mesh mesh, Material material, float s, float lateral, float length, float width)
    {
        var frame = _stage.SampleMainExtendedFrame(s);
        lateral += _stage.ScenerySplitOffset(s);
        var axis = (frame.Tangent * _shaftSlope.X) + (Vector3.Up * _shaftSlope.Y) + (frame.Lateral * _shaftSlope.Z);
        var side = axis.Cross(frame.Lateral).Normalized();
        var foot = frame.Position + (frame.Lateral * lateral) + (Vector3.Up * (_stage.Map.GetGroundY(s) - 0.8f));
        var shaft = ViewParts.AddMesh(_root, "LightShaft", mesh, material, Vector3.Zero);
        shaft.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        shaft.Transform = new Transform3D(new Basis(side * width, axis * length, side.Cross(axis) * width), foot + (axis * (length * 0.5f)));
    }

    /// <summary>ゆっくり漂って明滅する、光の粒。カーブと坂に沿うよう、区間ごとに発生源を分ける。</summary>
    private void BuildMotes()
    {
        const float lifetime = 9f;
        var glow = new GradientTexture2D
        {
            Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient
            {
                Offsets = [0f, 0.22f, 0.5f, 1f],
                Colors = [Colors.White, new Color(1f, 1f, 1f, 0.7f), new Color(1f, 1f, 1f, 0.16f), new Color(1f, 1f, 1f, 0f)],
            },
        };
        var material = new ShaderMaterial { Shader = _moteShader ??= new Shader { Code = MoteCode } };
        material.SetShaderParameter("glow_texture", glow);
        var mesh = new QuadMesh { Size = Vector2.One, Material = material };
        var extents = new Vector3(MoteSpan * 0.55f, 2.9f, 4.6f);
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = extents,
            Direction = new Vector3(-0.6f, 0.5f, 0f),
            Spread = 70f,
            InitialVelocityMin = 0.05f,
            InitialVelocityMax = 0.2f,
            Gravity = new Vector3(-0.008f, 0.012f, 0f),
            ScaleMin = 0.06f,
            ScaleMax = 0.13f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.35f,
            TurbulenceNoiseScale = 3.5f,
            TurbulenceInfluenceMin = 0.02f,
            TurbulenceInfluenceMax = 0.06f,
            ColorInitialRamp = new GradientTexture1D
            {
                Gradient = new Gradient { Offsets = [0f, 0.6f, 1f], Colors = _theme.MoteColors },
            },
            ColorRamp = new GradientTexture1D
            {
                Gradient = new Gradient { Offsets = [0f, 0.2f, 0.75f, 1f], Colors = [new Color(1f, 1f, 1f, 0f), Colors.White, Colors.White, new Color(1f, 1f, 1f, 0f)] },
            },
        };
        for (var s = 0f; s < _stage.Length + MoteSpan; s += MoteSpan)
        {
            var frame = _stage.SampleMainExtendedFrame(s);
            _root.AddChild(new GpuParticles3D
            {
                Name = "ForestMotes",
                Transform = new Transform3D(
                    new Basis(frame.Tangent + (Vector3.Up * _stage.GetGroundSlope(s, MoteSpan * 0.5f)), Vector3.Up, frame.Lateral),
                    frame.Position + (frame.Lateral * (_stage.ScenerySplitOffset(s) - 3.8f)) + (Vector3.Up * (_stage.Map.GetGroundY(s) + 3.2f))),
                Amount = 38,
                Lifetime = lifetime,
                Preprocess = lifetime * 0.6f,
                FixedFps = 15,
                Randomness = 0.6f,
                UseFixedSeed = true,
                Seed = (uint)(_seed + Mathf.RoundToInt(s)),
                ProcessMaterial = process,
                DrawPass1 = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityAabb = new Aabb(-extents - Vector3.One, (extents + Vector3.One) * 2f),
            });
        }
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());
}
