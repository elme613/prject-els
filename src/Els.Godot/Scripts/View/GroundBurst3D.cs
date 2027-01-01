using System;
using System.Collections.Generic;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 地面が放射状・多角形状に砕け、割れ目から光の壁（カーテン）・立ち上るオーラ・
/// 下から照らされた岩片・舞い上がる光の粒と中央の小破片が吹き上がる炸裂演出。
/// プールで使い回し、実行時の確保を抑える。
/// </summary>
public partial class GroundBurst3D : Node3D
{
    private const int PoolSize = 4;
    private const int DebrisCount = 34;
    private const float Duration = 1.95f;

    private static readonly StringName ParamColor = "effect_color";
    private static readonly StringName ParamIntensity = "intensity";
    private static readonly StringName ParamProgress = "progress";
    private static readonly StringName ParamTime = "local_time";
    private static readonly StringName ParamCrackTex = "crack_tex";
    private static readonly StringName ParamRimStrength = "rim_strength";
    private static readonly StringName ParamCoreMix = "core_mix";

    private const string CrackShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

        uniform sampler2D crack_tex : filter_linear_mipmap, repeat_disable;
        uniform vec3 effect_color : source_color = vec3(0.18, 0.62, 1.0);
        uniform float intensity = 1.0;
        uniform float progress : hint_range(0.0, 1.0) = 1.0;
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
            vec2 centered = UV * 2.0 - 1.0;
            float dist = length(centered);
            float radial_mask = 1.0 - smoothstep(progress * 0.92, progress * 1.08 + 0.02, dist);
            float edge_fade = 1.0 - smoothstep(0.78, 1.0, dist);

            vec4 tex = texture(crack_tex, UV);
            float sharp = tex.r;
            float bleed = tex.g;
            float flicker = 0.88 + 0.12 * vnoise(UV * 12.0 + vec2(0.0, -local_time * 3.5));

            vec3 deep_col = effect_color * vec3(0.45, 0.70, 1.15);
            vec3 hot_col = mix(effect_color, vec3(0.84, 0.97, 1.0), 0.52);
            float crisp = smoothstep(0.16, 0.78, sharp);
            vec3 col = deep_col * bleed * 0.52 + hot_col * (crisp * 1.65 + pow(sharp, 1.2) * 1.15);

            float alpha = clamp((bleed * 0.42 + crisp * 1.15 + sharp * 0.55) * radial_mask * edge_fade * flicker * intensity, 0.0, 1.0);
            ALBEDO = col * intensity * flicker;
            ALPHA = alpha;
        }
        """;

    private const string CurtainShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

        uniform vec3 effect_color : source_color = vec3(0.18, 0.62, 1.0);
        uniform float intensity = 1.0;
        uniform float progress : hint_range(0.0, 1.0) = 1.0;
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
            float radial_pos = COLOR.r;
            float branch_strength = COLOR.g;
            float reveal = 1.0 - smoothstep(progress * 0.95 - 0.05, progress * 1.05 + 0.02, radial_pos);

            float h = UV.y;
            float n1 = vnoise(vec2(UV.x * 5.5, h * 3.2 - local_time * 2.1));
            float n2 = vnoise(vec2(UV.x * 11.0 + 3.7, h * 6.5 - local_time * 3.6));
            float wisps = 0.52 + 0.48 * (n1 * 0.65 + n2 * 0.35);

            float root_core = exp(-h * 11.5);
            float base_beam = exp(-h * 4.0);
            float upper_mist = pow(clamp(1.0 - h, 0.0, 1.0), 1.85) * wisps;
            float energy = (root_core * 1.45 + base_beam * 0.72 + upper_mist * 0.36) * branch_strength * reveal;

            vec3 deep_col = effect_color * vec3(0.38, 0.62, 1.15);
            vec3 hot_col = mix(effect_color, vec3(0.90, 0.98, 1.0), 0.62);
            vec3 col = mix(deep_col, hot_col, clamp(base_beam * 0.75 + root_core * 0.95, 0.0, 1.0));

            ALBEDO = col * (0.65 + base_beam * 0.85 + root_core * 2.45) * intensity;
            ALPHA = clamp(energy * intensity, 0.0, 1.0);
        }
        """;

    private const string AuraShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

        uniform vec3 effect_color : source_color = vec3(0.18, 0.62, 1.0);
        uniform float intensity = 1.0;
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
            float h = UV.y;
            float n1 = vnoise(vec2(UV.x * 6.0, h * 2.8 - local_time * 1.8));
            float n2 = vnoise(vec2(UV.x * 14.0 + 7.1, h * 5.5 - local_time * 3.1));
            float streaks = smoothstep(0.22, 0.92, n1 * 0.6 + n2 * 0.4);

            float edge = pow(abs(dot(normalize(NORMAL), normalize(VIEW))), 1.15);
            float vert = smoothstep(0.0, 0.08, h) * pow(clamp(1.0 - h, 0.0, 1.0), 1.55);

            vec3 deep_col = effect_color * vec3(0.34, 0.55, 1.12);
            vec3 hot_col = mix(effect_color, vec3(0.72, 0.92, 1.0), 0.22);
            vec3 col = mix(deep_col, hot_col, clamp((1.0 - h) * 0.95, 0.0, 1.0));

            float alpha = vert * edge * (0.38 + 0.62 * streaks) * intensity;
            ALBEDO = col * (0.55 + (1.0 - h) * 0.38) * intensity;
            ALPHA = clamp(alpha, 0.0, 1.0);
        }
        """;

    private const string DebrisShaderCode = """
        shader_type spatial;
        render_mode cull_back;

        uniform vec3 effect_color : source_color = vec3(0.18, 0.62, 1.0);
        uniform float rim_strength = 1.0;
        uniform float core_mix : hint_range(0.0, 1.0) = 0.0;

        varying vec3 world_normal;

        void vertex() {
            world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
        }

        void fragment() {
            vec3 stone = vec3(0.82, 0.86, 0.92);
            vec3 crystal = mix(effect_color, vec3(0.78, 0.94, 1.0), 0.26);
            ALBEDO = mix(stone, crystal, core_mix * 0.65);
            ROUGHNESS = mix(0.82, 0.25, core_mix);

            float under_light = smoothstep(0.35, -0.75, world_normal.y);
            float fresnel = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 2.1);
            vec3 bounce = mix(effect_color, vec3(0.70, 0.92, 1.0), 0.18);
            float glow = (under_light * 0.72 + fresnel * 0.48 + core_mix * 0.52) * rim_strength;
            EMISSION = bounce * glow;
        }
        """;
    private readonly record struct CrackSegment(Vector2 Start, Vector2 End, float RadialStart, float RadialEnd, float Strength);

    private sealed class Burst
    {
        public Node3D Root = null!;
        public MeshInstance3D Pool = null!;
        public StandardMaterial3D PoolMaterial = null!;
        public MeshInstance3D Cracks = null!;
        public ShaderMaterial CrackMaterial = null!;
        public MeshInstance3D FissureCurtains = null!;
        public ShaderMaterial CurtainMaterial = null!;
        public MeshInstance3D InnerAura = null!;
        public MeshInstance3D OuterAura = null!;
        public ShaderMaterial InnerAuraMaterial = null!;
        public ShaderMaterial OuterAuraMaterial = null!;
        public MeshInstance3D[] Debris = [];
        public ShaderMaterial OuterDebrisMaterial = null!;
        public ShaderMaterial CoreDebrisMaterial = null!;
        public Vector3[] DebrisVelocity = [];
        public Vector3[] DebrisSpin = [];
        public Vector3[] DebrisBaseScale = [];
        public bool[] DebrisBounced = [];
        public GpuParticles3D Motes = null!;
        public ParticleProcessMaterial MoteProcess = null!;
        public GpuParticles3D CoreShards = null!;
        public ParticleProcessMaterial CoreShardProcess = null!;
        public StandardMaterial3D CoreShardMaterial = null!;
        public OmniLight3D Light = null!;
        public Color Color;
        public float Radius;
        public float Age = float.MaxValue;
    }

    private readonly Burst[] _bursts = new Burst[PoolSize];
    private int _next;
    private readonly RandomNumberGenerator _random = new();

    public override void _Ready()
    {
        _random.Randomize();

        var crackShader = new Shader { Code = CrackShaderCode };
        var curtainShader = new Shader { Code = CurtainShaderCode };
        var auraShader = new Shader { Code = AuraShaderCode };
        var debrisShader = new Shader { Code = DebrisShaderCode };

        var segments = GenerateCrackSegments();
        var crackTexture = CreateCrackTexture(segments);
        var curtainMesh = CreateFissureCurtainMesh(segments);
        var glowTexture = CreateGlowTexture();
        var dotTexture = CreateDotTexture();
        var innerAuraMesh = CreateOpenCylinderMesh(0.55f, 0.95f, 1.0f, 24);
        var outerAuraMesh = CreateOpenCylinderMesh(1.0f, 1.55f, 1.0f, 28);
        var flatQuad = new QuadMesh { Size = Vector2.One };
        var debrisMeshes = new[]
        {
            CreateChunkMesh(101, 1.15f, 0.58f, 0.85f),
            CreateChunkMesh(202, 0.78f, 1.15f, 0.72f),
            CreateChunkMesh(303, 0.95f, 0.85f, 0.65f),
        };
        var floatingChipMesh = CreateChunkMesh(404, 0.085f, 0.055f, 0.07f);

        for (var i = 0; i < PoolSize; i++)
        {
            var burst = new Burst { Root = new Node3D { Name = $"GroundBurst{i}", Visible = false } };
            AddChild(burst.Root);

            burst.PoolMaterial = CreateTexturedGlow(glowTexture);
            burst.Pool = ViewParts.AddMesh(burst.Root, "Pool", flatQuad, burst.PoolMaterial, new Vector3(0f, 0.025f, 0f));
            burst.Pool.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            burst.Pool.RotationDegrees = new Vector3(-90f, 0f, 0f);

            burst.CrackMaterial = new ShaderMaterial { Shader = crackShader };
            burst.CrackMaterial.SetShaderParameter(ParamCrackTex, crackTexture);
            burst.Cracks = ViewParts.AddMesh(burst.Root, "Cracks", flatQuad, burst.CrackMaterial, new Vector3(0f, 0.045f, 0f));
            burst.Cracks.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            burst.Cracks.RotationDegrees = new Vector3(-90f, 0f, 0f);

            burst.CurtainMaterial = new ShaderMaterial { Shader = curtainShader };
            burst.FissureCurtains = ViewParts.AddMesh(burst.Root, "FissureCurtains", curtainMesh, burst.CurtainMaterial, new Vector3(0f, 0.03f, 0f));
            burst.FissureCurtains.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

            burst.InnerAuraMaterial = new ShaderMaterial { Shader = auraShader };
            burst.InnerAura = ViewParts.AddMesh(burst.Root, "InnerAura", innerAuraMesh, burst.InnerAuraMaterial, new Vector3(0f, 0.02f, 0f));
            burst.InnerAura.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

            burst.OuterAuraMaterial = new ShaderMaterial { Shader = auraShader };
            burst.OuterAura = ViewParts.AddMesh(burst.Root, "OuterAura", outerAuraMesh, burst.OuterAuraMaterial, new Vector3(0f, 0.02f, 0f));
            burst.OuterAura.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

            burst.OuterDebrisMaterial = new ShaderMaterial { Shader = debrisShader };
            burst.OuterDebrisMaterial.SetShaderParameter(ParamCoreMix, 0.08f);
            burst.CoreDebrisMaterial = new ShaderMaterial { Shader = debrisShader };
            burst.CoreDebrisMaterial.SetShaderParameter(ParamCoreMix, 0.78f);

            burst.Debris = new MeshInstance3D[DebrisCount];
            burst.DebrisVelocity = new Vector3[DebrisCount];
            burst.DebrisSpin = new Vector3[DebrisCount];
            burst.DebrisBaseScale = new Vector3[DebrisCount];
            burst.DebrisBounced = new bool[DebrisCount];
            for (var d = 0; d < DebrisCount; d++)
            {
                var mat = d < DebrisCount / 3 ? burst.CoreDebrisMaterial : burst.OuterDebrisMaterial;
                burst.Debris[d] = ViewParts.AddMesh(burst.Root, $"Debris{d}", debrisMeshes[d % debrisMeshes.Length], mat, Vector3.Zero);
                burst.Debris[d].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }

            var moteFade = new Gradient();
            moteFade.SetColor(0, new Color(1f, 1f, 1f, 0f));
            moteFade.AddPoint(0.14f, Colors.White);
            moteFade.AddPoint(0.68f, Colors.White);
            moteFade.SetColor(3, new Color(1f, 1f, 1f, 0f));
            burst.MoteProcess = new ParticleProcessMaterial
            {
                Direction = Vector3.Up,
                Spread = 34f,
                Gravity = new Vector3(0f, 0.65f, 0f),
                InitialVelocityMin = 0.35f,
                InitialVelocityMax = 1.95f,
                DampingMin = 0.22f,
                DampingMax = 0.75f,
                ScaleMin = 0.35f,
                ScaleMax = 1.15f,
                ColorRamp = new GradientTexture1D { Gradient = moteFade },
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring,
                EmissionRingHeight = 0.35f,
                EmissionRingRadius = 1.2f,
                EmissionRingInnerRadius = 0.05f,
                LifetimeRandomness = 0.72f,
                TurbulenceEnabled = true,
                TurbulenceNoiseStrength = 0.7f,
                TurbulenceNoiseScale = 1.6f,
            };
            var moteMaterial = CreateTexturedGlow(dotTexture);
            moteMaterial.BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles;
            burst.Motes = new GpuParticles3D
            {
                Name = "Motes",
                Amount = 132,
                Lifetime = 1.85f,
                OneShot = true,
                Explosiveness = 0.72f,
                LocalCoords = false,
                ProcessMaterial = burst.MoteProcess,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.072f, 0.072f), Material = moteMaterial },
            };
            burst.Root.AddChild(burst.Motes);

            var chipFade = new Gradient();
            chipFade.SetColor(0, new Color(1f, 1f, 1f, 0f));
            chipFade.AddPoint(0.12f, Colors.White);
            chipFade.AddPoint(0.75f, Colors.White);
            chipFade.SetColor(3, new Color(1f, 1f, 1f, 0f));
            burst.CoreShardProcess = new ParticleProcessMaterial
            {
                Direction = Vector3.Up,
                Spread = 16f,
                Gravity = new Vector3(0f, 0.35f, 0f),
                InitialVelocityMin = 1.1f,
                InitialVelocityMax = 2.9f,
                DampingMin = 0.35f,
                DampingMax = 0.9f,
                AngularVelocityMin = -140f,
                AngularVelocityMax = 140f,
                ScaleMin = 0.55f,
                ScaleMax = 1.35f,
                ColorRamp = new GradientTexture1D { Gradient = chipFade },
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.45f,
                LifetimeRandomness = 0.55f,
            };
            burst.CoreShardMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                VertexColorUseAsAlbedo = true,
                AlbedoColor = new Color(0.55f, 1.45f, 2.2f, 1f),
            };
            burst.CoreShards = new GpuParticles3D
            {
                Name = "CoreShards",
                Amount = 34,
                Lifetime = 1.65f,
                OneShot = true,
                Explosiveness = 0.78f,
                LocalCoords = false,
                ProcessMaterial = burst.CoreShardProcess,
                DrawPass1 = floatingChipMesh,
                MaterialOverride = burst.CoreShardMaterial,
            };
            burst.Root.AddChild(burst.CoreShards);

            burst.Light = new OmniLight3D
            {
                Name = "BurstLight",
                Position = new Vector3(0f, 0.85f, 0f),
                LightEnergy = 0f,
                OmniRange = 7f,
                OmniAttenuation = 1.15f,
                ShadowEnabled = false,
            };
            burst.Root.AddChild(burst.Light);

            _bursts[i] = burst;
        }
    }
    /// <summary>床の位置に、色付きの地面炸裂を出す。</summary>
    public void Spawn(Stage3D stage, float s, float floorY, byte depthLane, Color color, float radius)
    {
        var frame = stage.SampleFrame(s, depthLane);
        var basis = new Basis(frame.Tangent + (Vector3.Up * stage.GetSurfaceSlope(s, floorY)), Vector3.Up, frame.Lateral);
        SpawnTransform(new Transform3D(basis, frame.Position + (Vector3.Up * floorY)), color, radius);
    }

    /// <summary>任意のワールド座標に地面炸裂を出す（テストシーンや単独配置用）。</summary>
    public void SpawnAt(Vector3 worldPosition, Color color, float radius) =>
        SpawnTransform(new Transform3D(Basis.Identity, worldPosition), color, radius);

    private void SpawnTransform(Transform3D transform, Color color, float radius)
    {
        var burst = _bursts[_next];
        _next = (_next + 1) % PoolSize;
        burst.Age = 0f;
        burst.Color = color;
        burst.Radius = radius;
        burst.Root.Transform = transform;
        burst.Root.Visible = true;

        var yaw = _random.RandfRange(0f, 360f);
        var extentX = radius * 4.4f;
        var extentZ = radius * 3.1f;

        burst.Pool.Scale = new Vector3(extentX * 1.15f, extentZ * 1.15f, 1f);
        burst.Cracks.Scale = new Vector3(extentX, extentZ, 1f);
        burst.Cracks.RotationDegrees = new Vector3(-90f, yaw, 0f);

        // 光のカーテンを割れ目テクスチャと同じ向き・広がりに合わせる
        burst.FissureCurtains.RotationDegrees = new Vector3(0f, yaw, 0f);
        burst.FissureCurtains.Scale = new Vector3(extentX * 0.5f, radius * 1.05f, extentZ * 0.5f);

        burst.InnerAura.Scale = new Vector3(radius * 1.05f, radius * 2.15f, radius * 0.78f);
        burst.OuterAura.Scale = new Vector3(radius * 1.65f, radius * 2.75f, radius * 1.2f);

        burst.CrackMaterial.SetShaderParameter(ParamColor, color);
        burst.CurtainMaterial.SetShaderParameter(ParamColor, color);
        burst.InnerAuraMaterial.SetShaderParameter(ParamColor, color);
        burst.OuterAuraMaterial.SetShaderParameter(ParamColor, color);
        burst.OuterDebrisMaterial.SetShaderParameter(ParamColor, color);
        burst.CoreDebrisMaterial.SetShaderParameter(ParamColor, color);

        for (var d = 0; d < DebrisCount; d++)
        {
            var isCore = d < DebrisCount / 3;
            var angle = (Mathf.Tau * d / DebrisCount) + _random.RandfRange(-0.22f, 0.22f);
            var startDist = radius * (isCore ? _random.RandfRange(0.08f, 0.55f) : _random.RandfRange(0.32f, 1.05f));
            var speed = (isCore ? _random.RandfRange(0.7f, 1.9f) : _random.RandfRange(1.2f, 3.3f)) * Mathf.Sqrt(radius);

            burst.Debris[d].Position = new Vector3(
                Mathf.Cos(angle) * startDist,
                _random.RandfRange(0.06f, 0.22f),
                Mathf.Sin(angle) * startDist * 0.68f);

            var size = isCore ? _random.RandfRange(0.14f, 0.34f) : _random.RandfRange(0.18f, 0.52f);
            var baseScale = new Vector3(
                size * _random.RandfRange(0.85f, 1.35f),
                size * _random.RandfRange(0.55f, 1.35f),
                size * _random.RandfRange(0.7f, 1.15f));
            burst.DebrisBaseScale[d] = baseScale;
            burst.Debris[d].Scale = baseScale;
            burst.Debris[d].RotationDegrees = new Vector3(
                _random.RandfRange(0f, 360f), _random.RandfRange(0f, 360f), _random.RandfRange(0f, 360f));
            burst.DebrisVelocity[d] = new Vector3(
                Mathf.Cos(angle) * speed,
                isCore ? _random.RandfRange(2.2f, 4.6f) : _random.RandfRange(1.8f, 4.2f),
                Mathf.Sin(angle) * speed * 0.6f);
            burst.DebrisSpin[d] = new Vector3(
                _random.RandfRange(-7f, 7f), _random.RandfRange(-7f, 7f), _random.RandfRange(-7f, 7f));
            burst.DebrisBounced[d] = false;
        }

        burst.MoteProcess.EmissionRingRadius = radius * 1.45f;
        burst.MoteProcess.Color = color.Lerp(Colors.White, 0.26f) * 1.55f;
        burst.Motes.Position = new Vector3(0f, 0.16f, 0f);
        burst.Motes.Restart();

        burst.CoreShardProcess.EmissionSphereRadius = radius * 0.48f;
        var chipColor = color.Lerp(Colors.White, 0.20f);
        burst.CoreShardMaterial.AlbedoColor = new Color(chipColor.R * 1.35f, chipColor.G * 1.35f, chipColor.B * 1.35f, 1f);
        burst.CoreShards.Position = new Vector3(0f, 0.2f, 0f);
        burst.CoreShards.Restart();

        burst.Light.LightColor = color.Lerp(Colors.White, 0.35f);
        burst.Light.OmniRange = radius * 4.2f;
        burst.Light.LightEnergy = 1.8f;
    }

    public void Clear()
    {
        foreach (var burst in _bursts)
        {
            burst.Age = float.MaxValue;
            burst.Root.Visible = false;
        }
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        foreach (var burst in _bursts)
        {
            if (burst.Age > Duration)
            {
                continue;
            }

            burst.Age += dt;
            var t = burst.Age;
            burst.Root.Visible = t <= Duration;
            if (!burst.Root.Visible)
            {
                continue;
            }

            // 最初の0.14秒で亀裂が一気に外へ走り、その後ゆっくり光が収まる
            var expand = 1f - Mathf.Pow(1f - Mathf.Clamp(t / 0.14f, 0f, 1f), 3f);
            var fadeOut = 1f - Mathf.SmoothStep(Duration * 0.58f, Duration, t);
            var crackIntensity = (1.12f * Mathf.Exp(-t * 0.45f) + 0.26f) * fadeOut;
            var curtainIntensity = 0.85f * Mathf.Exp(-t * 0.95f) * fadeOut;
            var innerAuraIntensity = 0.42f * Mathf.Exp(-t * 1.45f) * fadeOut;
            var outerAuraIntensity = 0.30f * Mathf.Exp(-t * 1.15f) * fadeOut;

            burst.CrackMaterial.SetShaderParameter(ParamProgress, expand);
            burst.CrackMaterial.SetShaderParameter(ParamIntensity, crackIntensity);
            burst.CrackMaterial.SetShaderParameter(ParamTime, t);

            burst.CurtainMaterial.SetShaderParameter(ParamProgress, expand);
            burst.CurtainMaterial.SetShaderParameter(ParamIntensity, curtainIntensity);
            burst.CurtainMaterial.SetShaderParameter(ParamTime, t);

            // 光のカーテンとオーラは出現時に少し伸び上がる
            var curtainRise = Mathf.Lerp(0.35f, 1.18f, Mathf.Clamp(t / 0.22f, 0f, 1f));
            burst.FissureCurtains.Scale = new Vector3(
                burst.Radius * 2.2f,
                burst.Radius * 1.05f * curtainRise,
                burst.Radius * 1.55f);

            burst.InnerAuraMaterial.SetShaderParameter(ParamIntensity, innerAuraIntensity);
            burst.InnerAuraMaterial.SetShaderParameter(ParamTime, t);
            burst.OuterAuraMaterial.SetShaderParameter(ParamIntensity, outerAuraIntensity);
            burst.OuterAuraMaterial.SetShaderParameter(ParamTime, t);

            var poolAlpha = 0.34f * Mathf.Exp(-t * 1.35f) * fadeOut;
            burst.PoolMaterial.AlbedoColor = new Color(
                burst.Color.R * 0.78f, burst.Color.G * 0.78f, burst.Color.B * 0.78f, poolAlpha);

            var rimStrength = 0.85f * Mathf.Exp(-t * 0.95f) * fadeOut;
            burst.OuterDebrisMaterial.SetShaderParameter(ParamRimStrength, rimStrength);
            burst.CoreDebrisMaterial.SetShaderParameter(ParamRimStrength, rimStrength * 1.15f);

            burst.Light.LightEnergy = 1.8f * Mathf.Exp(-t * 1.75f);

            // 消滅間際は破片がスッと縮んで消える
            var debrisScaleFactor = 1f - Mathf.SmoothStep(Duration * 0.72f, Duration, t);
            for (var d = 0; d < DebrisCount; d++)
            {
                var debris = burst.Debris[d];
                burst.DebrisVelocity[d] += new Vector3(0f, -12.5f * dt, 0f);
                debris.Position += burst.DebrisVelocity[d] * dt;
                var restY = burst.DebrisBaseScale[d].Y * 0.24f;
                if (debris.Position.Y < restY)
                {
                    debris.Position = debris.Position with { Y = restY };
                    if (!burst.DebrisBounced[d] && Mathf.Abs(burst.DebrisVelocity[d].Y) > 1.6f)
                    {
                        burst.DebrisBounced[d] = true;
                        burst.DebrisVelocity[d] = new Vector3(
                            burst.DebrisVelocity[d].X * 0.42f,
                            -burst.DebrisVelocity[d].Y * 0.26f,
                            burst.DebrisVelocity[d].Z * 0.42f);
                        burst.DebrisSpin[d] *= 0.45f;
                    }
                    else
                    {
                        burst.DebrisVelocity[d] = Vector3.Zero;
                        burst.DebrisSpin[d] = Vector3.Zero;
                    }
                }

                debris.RotateX(burst.DebrisSpin[d].X * dt);
                debris.RotateY(burst.DebrisSpin[d].Y * dt);
                debris.RotateZ(burst.DebrisSpin[d].Z * dt);
                debris.Scale = burst.DebrisBaseScale[d] * debrisScaleFactor;
            }
        }
    }

    private static StandardMaterial3D CreateTexturedGlow(Texture2D texture) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        AlbedoTexture = texture,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
    };
    /// <summary>
    /// 放射状の鋭い亀裂＋枝分かれ＋プレートを割る横亀裂の線分群を生成する。
    /// 座標系は [-1, 1] x [-1, 1] の正規化空間。床テクスチャと垂直カーテンで共通利用する。
    /// </summary>
    private static List<CrackSegment> GenerateCrackSegments()
    {
        var random = new RandomNumberGenerator { Seed = 20261231 };
        var segments = new List<CrackSegment>(140);

        void TraceBranch(Vector2 origin, float angle, float maxLen, float strength, int depth)
        {
            var stepCount = depth == 0 ? 7 : 4;
            var stepLen = maxLen / stepCount;
            var pos = origin;

            for (var s = 0; s < stepCount; s++)
            {
                var jitter = depth == 0 ? 0.28f : 0.42f;
                angle += random.RandfRange(-jitter, jitter);
                var next = pos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (stepLen * random.RandfRange(0.82f, 1.18f));
                if (next.Length() > 0.96f)
                {
                    next = next.Normalized() * 0.96f;
                }

                var r0 = Mathf.Clamp(pos.Length(), 0f, 1f);
                var r1 = Mathf.Clamp(next.Length(), 0f, 1f);
                var fade = Mathf.Lerp(1f, 0.35f, (float)s / stepCount);
                segments.Add(new CrackSegment(pos, next, r0, r1, strength * fade));

                if (depth < 2 && s >= 1 && s < stepCount - 1 && random.Randf() < (depth == 0 ? 0.58f : 0.35f))
                {
                    var side = random.Randf() < 0.5f ? -1f : 1f;
                    var branchAngle = angle + (side * random.RandfRange(0.45f, 1.05f));
                    TraceBranch(next, branchAngle, maxLen * random.RandfRange(0.36f, 0.55f), strength * 0.72f, depth + 1);
                }

                pos = next;
                if (pos.Length() >= 0.95f)
                {
                    break;
                }
            }
        }

        const int mainBranches = 11;
        var ringPoints = new Vector2[mainBranches];
        for (var i = 0; i < mainBranches; i++)
        {
            var angle = (Mathf.Tau * i / mainBranches) + random.RandfRange(-0.18f, 0.18f);
            var start = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * random.RandfRange(0.03f, 0.09f);
            var length = random.RandfRange(0.68f, 0.92f);
            TraceBranch(start, angle, length, 1.0f, 0);

            var ringDist = random.RandfRange(0.28f, 0.52f);
            ringPoints[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ringDist;
        }

        for (var i = 0; i < mainBranches; i++)
        {
            if (random.Randf() < 0.75f)
            {
                var a = ringPoints[i];
                var b = ringPoints[(i + 1) % mainBranches];
                segments.Add(new CrackSegment(a, b, a.Length(), b.Length(), 0.75f));
            }
        }

        return segments;
    }

    /// <summary>線分群から、R=鋭い割れ目コア・G=周囲の光のにじみ の2chテクスチャを焼く。</summary>
    private static ImageTexture CreateCrackTexture(List<CrackSegment> segments)
    {
        const int size = 512;
        var sharpField = new float[size * size];
        var bleedField = new float[size * size];

        static float SegmentDistSq(float px, float py, float ax, float ay, float bx, float by)
        {
            var abx = bx - ax;
            var aby = by - ay;
            var apx = px - ax;
            var apy = py - ay;
            var lenSq = (abx * abx) + (aby * aby);
            var t = lenSq > 1e-5f ? Mathf.Clamp(((apx * abx) + (apy * aby)) / lenSq, 0f, 1f) : 0f;
            var cx = ax + (abx * t);
            var cy = ay + (aby * t);
            var dx = px - cx;
            var dy = py - cy;
            return (dx * dx) + (dy * dy);
        }

        var half = size * 0.5f;
        foreach (var seg in segments)
        {
            var ax = (seg.Start.X + 1f) * half;
            var ay = (seg.Start.Y + 1f) * half;
            var bx = (seg.End.X + 1f) * half;
            var by = (seg.End.Y + 1f) * half;

            var sharpWidth = Mathf.Lerp(2.75f, 1.35f, seg.RadialEnd);
            var bleedWidth = Mathf.Lerp(17f, 9f, seg.RadialEnd);
            var pad = (int)Mathf.Ceil(bleedWidth * 1.9f);

            var minX = Mathf.Max(0, (int)Mathf.Min(ax, bx) - pad);
            var maxX = Mathf.Min(size - 1, (int)Mathf.Max(ax, bx) + pad);
            var minY = Mathf.Max(0, (int)Mathf.Min(ay, by) - pad);
            var maxY = Mathf.Min(size - 1, (int)Mathf.Max(ay, by) + pad);

            var sharpInv = 1f / (sharpWidth * sharpWidth);
            var bleedInv = 1f / (bleedWidth * bleedWidth);
            for (var py = minY; py <= maxY; py++)
            {
                var row = py * size;
                for (var px = minX; px <= maxX; px++)
                {
                    var d2 = SegmentDistSq(px, py, ax, ay, bx, by);
                    var sVal = seg.Strength * Mathf.Exp(-d2 * sharpInv);
                    var bVal = seg.Strength * 0.55f * Mathf.Exp(-d2 * bleedInv);
                    var idx = row + px;
                    sharpField[idx] = Mathf.Max(sharpField[idx], sVal);
                    bleedField[idx] += bVal;
                }
            }
        }

        var image = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
        for (var y = 0; y < size; y++)
        {
            var dy = (y - half) / half;
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / half;
                var r2 = (dx * dx) + (dy * dy);
                var coreSharp = Mathf.Exp(-r2 * 42f) * 1.15f;
                var coreBleed = Mathf.Exp(-r2 * 7.5f) * 0.85f;
                var idx = (y * size) + x;
                var r = Mathf.Clamp(sharpField[idx] + coreSharp, 0f, 1f);
                var g = Mathf.Clamp(bleedField[idx] + coreBleed, 0f, 1f);
                image.SetPixel(x, y, new Color(r, g, 0f, 1f));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>すべての亀裂線分から上へ立ち上がる光の壁を1つのArrayMeshにまとめる。</summary>
    private static ArrayMesh CreateFissureCurtainMesh(List<CrackSegment> segments)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);

        var uCursor = 0f;
        foreach (var seg in segments)
        {
            var p0 = new Vector3(seg.Start.X, 0f, seg.Start.Y);
            var p1 = new Vector3(seg.End.X, 0f, seg.End.Y);
            var segLen = seg.Start.DistanceTo(seg.End);

            var h0 = Mathf.Lerp(1.18f, 0.24f, seg.RadialStart) * seg.Strength;
            var h1 = Mathf.Lerp(1.18f, 0.24f, seg.RadialEnd) * seg.Strength;
            var top0 = p0 + new Vector3(0f, h0, 0f);
            var top1 = p1 + new Vector3(0f, h1, 0f);

            var u0 = uCursor;
            var u1 = uCursor + (segLen * 2.2f);
            uCursor = u1;

            var c0 = new Color(seg.RadialStart, seg.Strength, 0f, 1f);
            var c1 = new Color(seg.RadialEnd, seg.Strength, 0f, 1f);
            var normal = (p1 - p0).Cross(Vector3.Up).Normalized();
            if (normal.LengthSquared() < 0.001f)
            {
                normal = Vector3.Forward;
            }

            void Emit(Vector3 pos, Vector2 uv, Color col)
            {
                tool.SetNormal(normal);
                tool.SetUV(uv);
                tool.SetColor(col);
                tool.AddVertex(pos);
            }

            Emit(p0, new Vector2(u0, 0f), c0);
            Emit(p1, new Vector2(u1, 0f), c1);
            Emit(top1, new Vector2(u1, 1f), c1);

            Emit(p0, new Vector2(u0, 0f), c0);
            Emit(top1, new Vector2(u1, 1f), c1);
            Emit(top0, new Vector2(u0, 1f), c0);
        }

        return tool.Commit();
    }

    /// <summary>上下の蓋がない円錐台メッシュ（光のオーラ・霧柱用）。</summary>
    private static ArrayMesh CreateOpenCylinderMesh(float bottomRadius, float topRadius, float height, int segments)
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);

        for (var i = 0; i < segments; i++)
        {
            var u0 = (float)i / segments;
            var u1 = (float)(i + 1) / segments;
            var a0 = u0 * Mathf.Tau;
            var a1 = u1 * Mathf.Tau;

            var dir0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            var dir1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));

            var b0 = dir0 * bottomRadius;
            var b1 = dir1 * bottomRadius;
            var t0 = (dir0 * topRadius) + (Vector3.Up * height);
            var t1 = (dir1 * topRadius) + (Vector3.Up * height);

            void Emit(Vector3 pos, Vector3 n, Vector2 uv)
            {
                tool.SetNormal(n);
                tool.SetUV(uv);
                tool.AddVertex(pos);
            }

            Emit(b0, dir0, new Vector2(u0, 0f));
            Emit(b1, dir1, new Vector2(u1, 0f));
            Emit(t1, dir1, new Vector2(u1, 1f));

            Emit(b0, dir0, new Vector2(u0, 0f));
            Emit(t1, dir1, new Vector2(u1, 1f));
            Emit(t0, dir0, new Vector2(u0, 1f));
        }

        return tool.Commit();
    }

    /// <summary>縁がはっきりした小さな光の粒テクスチャ。</summary>
    private static ImageTexture CreateDotTexture()
    {
        const int size = 64;
        var image = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x / (float)size * 2f) - 1f;
                var dy = (y / (float)size * 2f) - 1f;
                var distance = Mathf.Sqrt((dx * dx) + (dy * dy));
                var core = Mathf.Clamp((0.32f - distance) / 0.12f, 0f, 1f);
                var halo = Mathf.Exp(-distance * distance * 6.5f) * 0.65f;
                var alpha = Mathf.Clamp(core + halo, 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>中心が明るく縁へ溶ける、柔らかい光のテクスチャ。</summary>
    private static ImageTexture CreateGlowTexture()
    {
        const int size = 128;
        var image = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x / (float)size * 2f) - 1f;
                var dy = (y / (float)size * 2f) - 1f;
                var distance = Mathf.Sqrt((dx * dx) + (dy * dy));
                var alpha = Mathf.Pow(Mathf.Clamp(1f - distance, 0f, 1f), 2.1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>角張ったフラットシェーディングの岩片・スラブ形状を生成する。</summary>
    private static ArrayMesh CreateChunkMesh(ulong seed, float sx, float sy, float sz)
    {
        var rng = new RandomNumberGenerator { Seed = seed };
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 6;
        var upper = new Vector3[sides];
        var lower = new Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var angle = (Mathf.Tau * i / sides) + rng.RandfRange(-0.22f, 0.22f);
            var rTop = rng.RandfRange(0.26f, 0.48f);
            var rBot = rng.RandfRange(0.32f, 0.56f);
            upper[i] = new Vector3(
                Mathf.Cos(angle) * rTop * sx,
                rng.RandfRange(0.22f, 0.42f) * sy,
                Mathf.Sin(angle) * rTop * sz);
            lower[i] = new Vector3(
                Mathf.Cos(angle) * rBot * sx,
                rng.RandfRange(-0.36f, -0.18f) * sy,
                Mathf.Sin(angle) * rBot * sz);
        }

        var topCenter = new Vector3(rng.RandfRange(-0.08f, 0.08f) * sx, 0.46f * sy, rng.RandfRange(-0.08f, 0.08f) * sz);
        var botCenter = new Vector3(rng.RandfRange(-0.08f, 0.08f) * sx, -0.4f * sy, rng.RandfRange(-0.08f, 0.08f) * sz);

        void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            var n = (b - a).Cross(c - a).Normalized();
            tool.SetNormal(n);
            tool.AddVertex(a);
            tool.SetNormal(n);
            tool.AddVertex(b);
            tool.SetNormal(n);
            tool.AddVertex(c);
        }

        for (var i = 0; i < sides; i++)
        {
            var next = (i + 1) % sides;
            AddTri(upper[i], upper[next], topCenter);
            AddTri(lower[next], lower[i], botCenter);
            AddTri(lower[i], lower[next], upper[next]);
            AddTri(lower[i], upper[next], upper[i]);
        }

        return tool.Commit();
    }
}
