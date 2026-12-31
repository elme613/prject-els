using Godot;

namespace Els.Game.View;

/// <summary>
/// スキル発生・溜め時の吸い込みエフェクト。
/// 3D空間から螺旋軌道を描く細い光のトレイルと短いスパークが体の中心へ吸い込まれ、
/// 中心で鋭い4芒星（クロスフレア）が回転・脈動しながら輝く。
/// </summary>
public partial class SkillCharge3D : Node3D
{
    private const int StreamCount = 22;
    private const int SparkCount = 16;
    private const int StreamSegments = 10;
    private const int SparkSegments = 4;
    private const float CenterY = 0.85f;
    private const float FrontZ = 0.28f;

    private readonly struct StreamDef(
        Basis plane,
        float phase,
        float speed,
        float startRadius,
        float swirlTurns,
        float trailLength,
        float width,
        float hueShift)
    {
        public readonly Basis Plane = plane;
        public readonly float Phase = phase;
        public readonly float Speed = speed;
        public readonly float StartRadius = startRadius;
        public readonly float SwirlTurns = swirlTurns;
        public readonly float TrailLength = trailLength;
        public readonly float Width = width;
        public readonly float HueShift = hueShift;
    }

    private readonly StreamDef[] _streams = new StreamDef[StreamCount];
    private readonly StreamDef[] _sparks = new StreamDef[SparkCount];

    private readonly ImmediateMesh _ribbonMesh = new();
    private readonly StandardMaterial3D _ribbonMaterial = CreateAdditiveMaterial();
    private readonly StandardMaterial3D _coreMaterial = CreateAdditiveMaterial();
    private readonly StandardMaterial3D _haloMaterial = CreateAdditiveMaterial();

    private MeshInstance3D _ribbons = null!;
    private MeshInstance3D _starA = null!;
    private MeshInstance3D _starB = null!;
    private MeshInstance3D _starSubA = null!;
    private MeshInstance3D _starSubB = null!;
    private MeshInstance3D _coreGlow = null!;

    private float _strength;
    private float _time;
    private Color _lastColor = new("8b6bff");

    public override void _Ready()
    {
        // 親は +s 向きが -Z なので、X を +s、Z をカメラ側に揃える。
        Basis = new Basis(Vector3.Up, Mathf.Pi * 0.5f);

        var rng = new RandomNumberGenerator { Seed = 20261231 };
        for (var i = 0; i < StreamCount; i++)
        {
            // 各トレイルに異なる傾きの3D軌道面を与え、立体的に渦を巻いて吸い込ませる。
            var yaw = rng.RandfRange(0f, Mathf.Tau);
            var pitch = rng.RandfRange(-0.85f, 0.85f);
            var roll = rng.RandfRange(0f, Mathf.Tau);
            var plane = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch) * new Basis(Vector3.Back, roll);
            var direction = (i % 2 == 0) ? 1f : -1f;
            _streams[i] = new StreamDef(
                plane,
                phase: (float)i / StreamCount + rng.RandfRange(-0.03f, 0.03f),
                speed: rng.RandfRange(0.95f, 1.35f),
                startRadius: rng.RandfRange(1.55f, 2.45f),
                swirlTurns: direction * rng.RandfRange(0.24f, 0.46f),
                trailLength: rng.RandfRange(0.26f, 0.42f),
                width: rng.RandfRange(0.022f, 0.042f),
                hueShift: rng.RandfRange(-0.06f, 0.06f));
        }

        for (var i = 0; i < SparkCount; i++)
        {
            var yaw = rng.RandfRange(0f, Mathf.Tau);
            var pitch = rng.RandfRange(-1.1f, 1.1f);
            var roll = rng.RandfRange(0f, Mathf.Tau);
            var plane = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch) * new Basis(Vector3.Back, roll);
            var direction = (i % 2 == 0) ? 1f : -1f;
            _sparks[i] = new StreamDef(
                plane,
                phase: rng.Randf(),
                speed: rng.RandfRange(1.35f, 1.85f),
                startRadius: rng.RandfRange(0.65f, 1.35f),
                swirlTurns: direction * rng.RandfRange(0.12f, 0.24f),
                trailLength: rng.RandfRange(0.12f, 0.2f),
                width: rng.RandfRange(0.014f, 0.026f),
                hueShift: rng.RandfRange(-0.04f, 0.08f));
        }

        _ribbons = ViewParts.AddMesh(this, "SpiralRibbons", _ribbonMesh, _ribbonMaterial, Vector3.Zero);
        _ribbons.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        var streak = GlowMeshes.CreateStreak();
        var disc = GlowMeshes.CreateDisc();
        _starA = AddPart("StarA", streak, _coreMaterial);
        _starB = AddPart("StarB", streak, _coreMaterial);
        _starSubA = AddPart("StarSubA", streak, _haloMaterial);
        _starSubB = AddPart("StarSubB", streak, _haloMaterial);
        _coreGlow = AddPart("CoreGlow", disc, _haloMaterial);

        Visible = false;
    }

    public void Clear()
    {
        _strength = 0f;
        _time = 0f;
        _ribbonMesh.ClearSurfaces();
        Visible = false;
    }
    /// <param name="charge">溜めの進み具合（0〜1）。0 なら溜めていないので、すぐに消える。</param>
    public void Render(Color color, float charge, float delta)
    {
        if (charge <= 0f)
        {
            if (Visible)
            {
                Clear();
            }

            return;
        }

        _lastColor = color;
        var target = 0.55f + (0.45f * charge);
        _strength = Mathf.Lerp(_strength, target, ViewParts.Damp(18f, delta));
        Visible = true;

        _time += delta * (0.95f + (0.45f * charge));

        var baseColor = _lastColor;
        var coreColor = baseColor.Lerp(Colors.White, 0.72f);
        var haloColor = ShiftHue(baseColor, 0.05f);

        _ribbonMaterial.AlbedoColor = new Color(1.55f, 1.55f, 1.55f, 1f);
        _coreMaterial.AlbedoColor = new Color(coreColor.R * 2.1f, coreColor.G * 2.1f, coreColor.B * 2.1f, 1f);
        _haloMaterial.AlbedoColor = new Color(haloColor.R * 1.45f, haloColor.G * 1.45f, haloColor.B * 1.45f, 1f);

        var center = new Vector3(0f, CenterY, FrontZ);
        var cameraLocal = GetLocalCameraPosition();

        // 1. 3D螺旋トレイルと短い吸い込みスパークを一括描画
        _ribbonMesh.ClearSurfaces();
        _ribbonMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        DrawStreams(_streams, StreamSegments, center, cameraLocal, baseColor, charge, 1f);
        DrawStreams(_sparks, SparkSegments, center, cameraLocal, baseColor.Lerp(Colors.White, 0.35f), charge, 0.9f);
        _ribbonMesh.SurfaceEnd();

        // 2. 中心で回転・脈動する鋭い4芒星（クロスフレア）
        var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 5.5f));
        var peak = Mathf.Pow(Mathf.Clamp(charge, 0f, 1f), 1.6f);
        var starLen = (0.34f + (0.58f * peak) + (0.12f * pulse)) * _strength;
        var starThick = (0.045f + (0.055f * peak)) * _strength;
        var spin = (_time * 0.75f) + (0.18f * Mathf.Sin(_time * 2.2f));

        Place(_starA, center, new Basis(Vector3.Back, spin), new Vector3(starLen, starThick, 1f), 0.95f);
        Place(_starB, center, new Basis(Vector3.Back, spin + (Mathf.Pi * 0.5f)), new Vector3(starLen * 0.92f, starThick, 1f), 0.95f);

        var subLen = starLen * 0.62f;
        var subThick = starThick * 0.72f;
        Place(_starSubA, center, new Basis(Vector3.Back, -spin * 0.7f + (Mathf.Pi * 0.25f)), new Vector3(subLen, subThick, 1f), 0.55f);
        Place(_starSubB, center, new Basis(Vector3.Back, -spin * 0.7f + (Mathf.Pi * 0.75f)), new Vector3(subLen, subThick, 1f), 0.55f);

        var glowSize = (0.24f + (0.34f * peak) + (0.06f * pulse)) * _strength;
        Place(_coreGlow, center, Basis.Identity, Vector3.One * glowSize, 0.28f + (0.26f * peak));
    }

    private void DrawStreams(
        StreamDef[] defs, int segments, Vector3 center, Vector3 cameraLocal, Color baseColor, float charge, float intensity)
    {
        for (var i = 0; i < defs.Length; i++)
        {
            ref readonly var def = ref defs[i];
            var headT = Mathf.PosMod((_time * def.Speed) + def.Phase, 1f);
            var streamColor = ShiftHue(baseColor, def.HueShift);
            var hotColor = streamColor.Lerp(Colors.White, 0.65f);

            // 出現直後と中心吸い込み直前は滑らかにフェードする
            var lifeAlpha = Mathf.SmoothStep(0f, 0.14f, headT) * (1f - Mathf.SmoothStep(0.84f, 1f, headT));
            if (lifeAlpha <= 0.01f)
            {
                continue;
            }

            var prevLeft = Vector3.Zero;
            var prevRight = Vector3.Zero;
            var prevCol = Colors.Transparent;
            var hasPrev = false;

            for (var s = 0; s <= segments; s++)
            {
                var u = (float)s / segments; // 0 = 先端（中心寄り）, 1 = 尻尾（外側）
                var sampleT = headT - (u * def.TrailLength);
                if (sampleT < 0f)
                {
                    sampleT = 0f;
                }

                var pos = SampleSpiral(def, sampleT, center);
                var nextPos = SampleSpiral(def, Mathf.Min(sampleT + 0.015f, 1f), center);
                var tangent = nextPos - pos;
                if (tangent.LengthSquared() < 1e-6f)
                {
                    tangent = def.Plane.X;
                }
                else
                {
                    tangent = tangent.Normalized();
                }

                var toCam = (cameraLocal - pos).Normalized();
                var side = tangent.Cross(toCam);
                if (side.LengthSquared() < 1e-5f)
                {
                    side = def.Plane.Z;
                }
                else
                {
                    side = side.Normalized();
                }

                // 先端は鋭く尖り、少し後ろが最も太く、尻尾へ向かって細く消える
                var taper = Mathf.Sin(Mathf.Clamp(u, 0f, 1f) * Mathf.Pi * 0.85f + 0.15f) * Mathf.Pow(1f - u, 0.85f);
                var halfWidth = def.Width * (0.75f + (0.45f * charge)) * taper;

                var left = pos - (side * halfWidth);
                var right = pos + (side * halfWidth);

                var fade = Mathf.Pow(1f - u, 1.35f) * lifeAlpha * _strength * intensity;
                var segCol = streamColor.Lerp(hotColor, Mathf.Pow(1f - u, 2.2f));
                segCol.A = Mathf.Clamp(fade, 0f, 1f);

                if (hasPrev)
                {
                    _ribbonMesh.SurfaceSetColor(prevCol);
                    _ribbonMesh.SurfaceAddVertex(prevLeft);
                    _ribbonMesh.SurfaceSetColor(prevCol);
                    _ribbonMesh.SurfaceAddVertex(prevRight);
                    _ribbonMesh.SurfaceSetColor(segCol);
                    _ribbonMesh.SurfaceAddVertex(right);

                    _ribbonMesh.SurfaceSetColor(prevCol);
                    _ribbonMesh.SurfaceAddVertex(prevLeft);
                    _ribbonMesh.SurfaceSetColor(segCol);
                    _ribbonMesh.SurfaceAddVertex(right);
                    _ribbonMesh.SurfaceSetColor(segCol);
                    _ribbonMesh.SurfaceAddVertex(left);
                }

                prevLeft = left;
                prevRight = right;
                prevCol = segCol;
                hasPrev = true;
            }
        }
    }

    /// <summary>進行度 t (0=外周, 1=中心) における3D螺旋上の位置を返す。</summary>
    private static Vector3 SampleSpiral(in StreamDef def, float t, Vector3 center)
    {
        // 中心へ近づくほど加速して吸い込まれるイージング
        var radius = def.StartRadius * Mathf.Pow(1f - t, 1.15f);
        var angle = def.SwirlTurns * Mathf.Tau * Mathf.Pow(t, 0.85f);
        var local = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f);
        return center + (def.Plane * local);
    }

    private Vector3 GetLocalCameraPosition()
    {
        var camera = GetViewport()?.GetCamera3D();
        return camera is not null ? ToLocal(camera.GlobalPosition) : new Vector3(0f, CenterY, 12f);
    }

    private static Color ShiftHue(Color color, float deltaHue)
    {
        color.ToHsv(out var h, out var s, out var v);
        return Color.FromHsv(Mathf.PosMod(h + deltaHue, 1f), Mathf.Clamp(s, 0.35f, 1f), v, color.A);
    }

    private void Place(MeshInstance3D node, Vector3 position, Basis rotation, Vector3 scale, float alpha)
    {
        node.Transform = new Transform3D(rotation.ScaledLocal(scale.Max(Vector3.One * 0.001f)), position);
        node.Transparency = 1f - Mathf.Clamp(alpha * _strength, 0f, 1f);
    }

    private MeshInstance3D AddPart(string name, Mesh mesh, StandardMaterial3D material)
    {
        var node = ViewParts.AddMesh(this, name, mesh, material, Vector3.Zero);
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return node;
    }

    private static StandardMaterial3D CreateAdditiveMaterial() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
    };
}
