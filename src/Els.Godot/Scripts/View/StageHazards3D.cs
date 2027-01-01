using System;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// エリアボスのステージギミックの描画。<see cref="StageHazard"/> の予告と発動をそのまま写し、範囲はカーブしたラインに沿って描く。
/// 発動の瞬間は <see cref="Struck"/> で伝え、画面の揺れや音は受け取った側が付ける。
/// </summary>
public partial class StageHazards3D : Node3D
{
    private const float LiftY = 0.045f;
    private const float BorderWidth = 0.1f;
    private const float SegmentLength = 0.4f;

    /// <summary>床に敷く危険帯の、ラインの中心から手前・奥までの幅。</summary>
    private const float WaveHalfDepth = 1.6f;
    private const float CrystalHalfDepth = 0.95f;

    /// <summary>クリスタルが形になって待つ高さと、落ち始めてから刺さるまでのティック数。</summary>
    private const float CrystalHoverY = 4.7f;
    private const float CrystalFallTicks = 8f;
    private const float CrystalLength = 2.7f;

    /// <summary>落下地点に立てる、危険を示す柱の高さ。</summary>
    private const float ColumnHeight = 6.5f;

    /// <summary>判定が消えてから、衝撃波とクリスタルが消えるまでの秒数。</summary>
    private const float WaveFadeSeconds = 0.4f;
    private const float CrystalFadeSeconds = 0.65f;

    private static readonly StringName IntensityParameter = "intensity";
    private static readonly StringName AgeParameter = "age";

    private static readonly Color Danger = new("ff1a08");
    private static readonly Color DangerFill = new("ff6a14");
    private static readonly Color DangerEdge = new("ffb03c");
    private static readonly Color Safe = new("5dffb0");
    private static readonly Color CrystalColor = new("59d8ff");

    /// <summary>地面を走るエネルギーの壁。UV.x はラインに沿った距離(m)、UV.y は足元から上端(0〜1)。</summary>
    private const string WallShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

        uniform float intensity = 1.0;
        uniform float age = 0.0;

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
                f.y);
        }

        void fragment() {
            float h = UV.y;
            float flow = vnoise(vec2(UV.x * 1.6, h * 2.2 - age * 7.0)) * 0.6 + vnoise(vec2(UV.x * 5.0 + 3.0, h * 5.0 - age * 13.0)) * 0.4;

            // 上端はちょうど判定の高さで切れ、炎のようにわずかに波打つ。
            float body = smoothstep(1.0, 0.72, h + (0.5 - flow) * 0.24) * mix(0.5, 1.0, flow);
            float root = exp(-h * 5.0);
            float crest = exp(-pow((h - 0.9) / 0.06, 2.0)) * (0.35 + 0.65 * flow);
            vec3 color = mix(vec3(1.0, 0.16, 0.03), vec3(1.0, 0.72, 0.22), clamp(flow * 0.8 + root * 0.6, 0.0, 1.0));
            ALBEDO = color * (1.0 + root * 0.7 + crest * 1.2);
            ALPHA = clamp((body * 0.8 + root * 0.5 + crest * 0.6) * intensity, 0.0, 1.0);
        }
        """;

    private readonly ImmediateMesh _mesh = new();
    private readonly ImmediateMesh _wallMesh = new();
    private readonly ImmediateMesh _debugMesh = new();
    private readonly ShaderMaterial _wallMaterial = new() { Shader = new Shader { Code = WallShaderCode } };
    private readonly Slot[] _slots = new Slot[StageHazardSim.MaxHazards];
    private MeshInstance3D _warning = null!;
    private MeshInstance3D _wall = null!;
    private MeshInstance3D _debug = null!;
    private Label3D _hint = null!;
    private Stage3D _stage = null!;
    private float _time;

    /// <summary>衝撃波の壁の濃さと、出てからの秒数。</summary>
    private float _wallIntensity;
    private float _wallAge;
    private bool _hasSurface;

    /// <summary>予告が始まった。1度に並ぶクリスタルは、まとめて1回だけ伝える。</summary>
    public event Action? Warned;

    /// <summary>判定が出た。</summary>
    public event Action<StageHazard>? Struck;

    /// <summary>F1 の判定表示を出すか。</summary>
    public bool BoxesVisible
    {
        get => _debug.Visible;
        set => _debug.Visible = value;
    }

    public override void _Ready()
    {
        _warning = AddInstance("Warning", _mesh, CreateFlatMaterial());
        _wall = AddInstance("Wall", _wallMesh, _wallMaterial);
        _debug = AddInstance("CombatBoxes", _debugMesh, CreateFlatMaterial(noDepthTest: true));
        _debug.Visible = false;
        var crystal = BuildCrystal();
        for (var i = 0; i < _slots.Length; i++)
        {
            var material = LowPolyShader.CreateMaterial(0.5f, dimExempt: true);
            var node = ViewParts.AddMesh(this, $"Crystal{i}", crystal, material, Vector3.Zero);
            node.Visible = false;
            _slots[i] = new Slot(node, material);
        }

        _hint = new Label3D
        {
            Name = "Hint",
            Text = "▲ 足場の上へ！ ▲",
            FontSize = 72,
            OutlineSize = 24,
            PixelSize = 0.0055f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            RenderPriority = 3,
            OutlineRenderPriority = 2,
            Visible = false,
        };
        AddChild(_hint);
    }

    public void Clear()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i].Hazard = default;
            _slots[i].Fade = 0f;
            _slots[i].Crystal.Visible = false;
        }

        _wallIntensity = 0f;
        _hint.Visible = false;
        _mesh.ClearSurfaces();
        _wallMesh.ClearSurfaces();
        _debugMesh.ClearSurfaces();
    }

    /// <summary>Simの1ティックの後に呼び、予告の始まりと発動の瞬間を伝える。</summary>
    public void OnTick(ReadOnlySpan<StageHazard> hazards)
    {
        var warned = false;
        for (var i = 0; i < _slots.Length; i++)
        {
            ref var slot = ref _slots[i];
            var previous = slot.Hazard;
            var current = hazards[i];
            warned |= current.IsPresent && !previous.IsPresent;
            if (current.IsActive && !previous.IsActive)
            {
                if (current.Kind == StageHazardKind.GroundWave)
                {
                    _wallAge = 0f;
                }

                Struck?.Invoke(current);
            }

            // 発動し終えたものだけ、消える途中の姿を残す。予告のまま取り消されたものは、その場で消す。
            if (previous.IsPresent && !current.IsPresent)
            {
                slot.Fade = previous.IsActive && previous.Kind == StageHazardKind.CrystalFall ? 1f : 0f;
                slot.LandedS = previous.S;
            }

            slot.Hazard = current;
        }

        if (warned)
        {
            Warned?.Invoke();
        }
    }

    /// <param name="focusS">カメラが追うキャラの位置。避け方の案内を、その近くに出す。</param>
    public void Render(Stage3D stage, float focusS, float delta)
    {
        _stage = stage;
        _time += delta;
        _mesh.ClearSurfaces();
        _hasSurface = false;
        var waving = false;
        var hint = false;
        for (var i = 0; i < _slots.Length; i++)
        {
            ref var slot = ref _slots[i];
            ref readonly var hazard = ref slot.Hazard;
            if (hazard.Kind == StageHazardKind.GroundWave)
            {
                waving |= hazard.IsActive;
                if (hazard.IsActive)
                {
                    BuildWall(hazard);
                }
                else
                {
                    hint = true;
                    DrawWaveWarning(hazard);
                    PlaceHint(hazard, focusS);
                }
            }
            else if (hazard.Kind == StageHazardKind.CrystalFall && hazard.IsTelegraphing)
            {
                DrawCrystalWarning(hazard);
            }

            UpdateCrystal(ref slot, delta);
        }

        if (_hasSurface)
        {
            _mesh.SurfaceEnd();
        }

        _hint.Visible = hint;
        _wallAge += delta;
        _wallIntensity = waving ? 1f : Mathf.Max(_wallIntensity - (delta / WaveFadeSeconds), 0f);
        _wall.Visible = _wallIntensity > 0f;
        _wallMaterial.SetShaderParameter(IntensityParameter, _wallIntensity * _wallIntensity);
        _wallMaterial.SetShaderParameter(AgeParameter, _wallAge);
        if (_debug.Visible)
        {
            DrawBoxes();
        }
    }

    // --- 地面の衝撃波 ---
    /// <summary>床一面の危険帯と、当たる高さまでの薄い幕、その上へ逃げる向きの矢印を描く。乗れる足場は緑に光らせる。</summary>
    private void DrawWaveWarning(in StageHazard hazard)
    {
        var progress = Mathf.Clamp((float)hazard.Ticks / hazard.WindupTicks, 0f, 1f);
        var shown = Mathf.Min(hazard.Ticks / 6f, 1f);
        var blink = GetBlink(progress);
        var (from, to) = (hazard.S - hazard.HalfWidth, hazard.S + hazard.HalfWidth);
        var edge = DangerEdge with { A = shown * (0.6f + (0.4f * blink)) };
        AddBand(from, to, -WaveHalfDepth, WaveHalfDepth, 0f, Danger with { A = shown * (0.24f + (0.12f * blink)) });

        // ボスのいる右端から左へ満ちていき、満ちきると噴き上がる。
        var front = Mathf.Lerp(to, from, progress);
        AddBand(front, to, -WaveHalfDepth, WaveHalfDepth, 0f, DangerFill with { A = shown * (0.3f + (0.25f * blink)) });
        AddBand(front, front + 0.16f, -WaveHalfDepth, WaveHalfDepth, 0f, edge);
        AddBand(from, to, WaveHalfDepth - BorderWidth, WaveHalfDepth, 0f, edge);
        AddBand(from, to, -WaveHalfDepth, -WaveHalfDepth + BorderWidth, 0f, edge);

        // 当たる高さまでを薄い幕で、その上端を破線で示す。
        var curtain = Danger with { A = shown * (0.2f + (0.14f * blink)) };
        AddCurtain(from, to, 0f, 0f, hazard.TopY, curtain, curtain with { A = curtain.A * 0.3f });
        for (var s = from; s < to; s += 0.8f)
        {
            AddCurtain(s, Mathf.Min(s + 0.5f, to), 0f, hazard.TopY - 0.035f, hazard.TopY + 0.035f, edge, edge);
        }

        // 逃げる向きの矢印を、下から上へ流す。
        for (var s = from + 0.9f; s < to; s += 1.8f)
        {
            for (var i = 0; i < 3; i++)
            {
                var t = Mathf.PosMod((_time * 1.3f) + (i / 3f), 1f);
                var color = DangerEdge.Lerp(Safe, t) with { A = shown * Mathf.Sin(t * Mathf.Pi) * 0.95f };
                AddUpArrow(s, 0.25f + (t * (hazard.TopY - 0.1f)), color);
            }
        }

        foreach (var platform in _stage.Map.Platforms)
        {
            var (left, right) = (Mathf.Max(platform.SStart, from), Mathf.Min(platform.SEnd, to));
            var middle = (left + right) * 0.5f;
            if (left < right && platform.GetYAt(middle) > _stage.Map.GetGroundY(middle) + hazard.TopY)
            {
                AddBand(left, right, -1f, 1f, 0f, Safe with { A = shown * (0.3f + (0.2f * blink)) }, platform);
                AddCurtain(left, right, 1.16f, -0.14f, 0.03f, Safe with { A = shown * 0.85f }, Safe with { A = shown * 0.85f }, platform);
            }
        }
    }

    /// <summary>避け方の案内を、カメラの追うキャラの頭上に出す。</summary>
    private void PlaceHint(in StageHazard hazard, float focusS)
    {
        var s = Mathf.Clamp(focusS, hazard.S - hazard.HalfWidth + 1.5f, hazard.S + hazard.HalfWidth - 2.5f);
        _hint.Position = GetPoint(s, 1.3f, 2f + (0.08f * Mathf.Sin(_time * 9f)));
        _hint.Modulate = Safe.Lerp(Colors.White, 0.35f) with { A = Mathf.Min(hazard.Ticks / 6f, 1f) };
    }

    /// <summary>判定の高さちょうどの、手前から奥まで3枚重ねたエネルギーの壁を作る。</summary>
    private void BuildWall(in StageHazard hazard)
    {
        var (from, to) = (hazard.S - hazard.HalfWidth, hazard.S + hazard.HalfWidth);
        var count = Mathf.CeilToInt((to - from) / SegmentLength);
        _wallMesh.ClearSurfaces();
        _wallMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        foreach (var lateral in (ReadOnlySpan<float>)[-1.2f, 0f, 1.2f])
        {
            for (var i = 0; i < count; i++)
            {
                var a = Mathf.Lerp(from, to, (float)i / count);
                var b = Mathf.Lerp(from, to, (i + 1f) / count);
                foreach (var (s, v) in (ReadOnlySpan<(float, float)>)[(a, 0f), (a, 1f), (b, 1f), (a, 0f), (b, 1f), (b, 0f)])
                {
                    _wallMesh.SurfaceSetUV(new Vector2(s + (lateral * 3f), v));
                    _wallMesh.SurfaceAddVertex(GetPoint(s, lateral, v * hazard.TopY));
                }
            }
        }

        _wallMesh.SurfaceEnd();
    }

    // --- 落下するクリスタル ---
    /// <summary>落下地点の的と、そこから立つ危険の柱を描く。満ちきると落ちてくる。</summary>
    private void DrawCrystalWarning(in StageHazard hazard)
    {
        var progress = Mathf.Clamp((float)hazard.Ticks / hazard.WindupTicks, 0f, 1f);
        var shown = Mathf.Min(hazard.Ticks / 6f, 1f);
        var blink = GetBlink(progress);
        var (s, half) = (hazard.S, hazard.HalfWidth);
        var edge = DangerEdge with { A = shown * (0.6f + (0.4f * blink)) };
        AddBand(s - half, s + half, -CrystalHalfDepth, CrystalHalfDepth, 0f, Danger with { A = shown * (0.34f + (0.14f * blink)) });
        AddBand(s - (half * progress), s + (half * progress), -CrystalHalfDepth * progress, CrystalHalfDepth * progress, 0f, DangerFill with { A = shown * 0.6f });
        AddBand(s - half, s + half, CrystalHalfDepth - BorderWidth, CrystalHalfDepth, 0f, edge);
        AddBand(s - half, s + half, -CrystalHalfDepth, -CrystalHalfDepth + BorderWidth, 0f, edge);
        AddBand(s - half, s - half + BorderWidth, -CrystalHalfDepth, CrystalHalfDepth, 0f, edge);
        AddBand(s + half - BorderWidth, s + half, -CrystalHalfDepth, CrystalHalfDepth, 0f, edge);

        var column = Danger with { A = shown * (0.26f + (0.16f * blink)) };
        AddCurtain(s - half, s + half, 0f, 0f, ColumnHeight, column, column with { A = 0.04f });
        foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            var line = s + (side * half);
            AddCurtain(line - 0.03f, line + 0.03f, 0f, 0f, ColumnHeight, edge, edge with { A = 0f });
        }

        // 下向きの矢印が、柱の中を落ちていく。
        for (var i = 0; i < 3; i++)
        {
            var t = Mathf.PosMod((_time * 1.5f) + (i / 3f), 1f);
            AddUpArrow(s, Mathf.Lerp(3.4f, 0.5f, t), edge with { A = shown * Mathf.Sin(t * Mathf.Pi) * 0.8f }, up: -1f);
        }
    }

    /// <summary>予告の間に上空で育ち、終わり際に落ちて地面へ突き刺さり、しばらく残って砕ける。</summary>
    private void UpdateCrystal(ref Slot slot, float delta)
    {
        ref readonly var hazard = ref slot.Hazard;
        var present = hazard.Kind == StageHazardKind.CrystalFall;
        slot.Fade = present ? 0f : Mathf.Max(slot.Fade - (delta / CrystalFadeSeconds), 0f);
        slot.Crystal.Visible = present || slot.Fade > 0f;
        if (!slot.Crystal.Visible)
        {
            return;
        }

        if (!present)
        {
            // 地面に刺さったまま、沈みながら細って消える。
            var left = slot.Fade * slot.Fade;
            PlaceCrystal(slot, slot.LandedS, -0.55f - ((1f - slot.Fade) * 0.5f), new Vector3(left, 0.4f + (0.6f * left), left), 0f);
            LowPolyShader.SetGlow(slot.Material, CrystalColor, 1f - slot.Fade, Colors.White, 0f);
            return;
        }

        var untilImpact = hazard.WindupTicks - hazard.Ticks;
        var fall = Mathf.Clamp(1f - (untilImpact / CrystalFallTicks), 0f, 1f);
        var grown = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(hazard.Ticks / (hazard.WindupTicks * 0.65f), 0f, 1f));

        // 落ちる直前に、いったん持ち上がって震える。
        var ready = Mathf.Clamp(1f - ((untilImpact - CrystalFallTicks) / 10f), 0f, 1f) * (1f - fall);
        var shake = ready * 0.05f * Mathf.Sin(_time * 70f);
        var y = Mathf.Lerp(CrystalHoverY + (ready * 0.35f), -0.55f, hazard.IsActive ? 1f : fall * fall);
        PlaceCrystal(slot, hazard.S + shake, y, new Vector3(grown, grown, grown), (1f - grown) * 3f);
        LowPolyShader.SetGlow(slot.Material, CrystalColor, hazard.IsActive ? 0.9f : 0.25f + (0.5f * ready), Colors.White, hazard.IsActive ? 0.5f : 0f);
    }

    private void PlaceCrystal(in Slot slot, float s, float height, Vector3 scale, float spin)
    {
        var transform = _stage.SampleTransform(s, _stage.Map.GetGroundY(s) + height, 1);
        slot.Crystal.Transform = new Transform3D((transform.Basis * new Basis(Vector3.Up, spin)).ScaledLocal(scale.Max(Vector3.One * 0.01f)), transform.Origin);
    }

    /// <summary>先を下へ向けた、大きなローポリの結晶。原点は下の先端。</summary>
    private static ArrayMesh BuildCrystal()
    {
        var b = new LowPolyMeshBuilder(760) { ValueJitter = 0.16f, HueJitter = 0.02f, Glowing = true };
        b.Loft(
            6, CrystalColor.Darkened(0.15f),
            [
                new(0f, 0.02f, 0.02f), new(CrystalLength * 0.55f, 0.52f, 0.52f, Color: CrystalColor.Lightened(0.3f)),
                new(CrystalLength * 0.8f, 0.46f, 0.46f, Color: CrystalColor), new(CrystalLength, 0.05f, 0.05f),
            ]);
        foreach (var (angle, height, size) in (ReadOnlySpan<(float, float, float)>)[(20f, 1.35f, 0.9f), (140f, 1.6f, 0.75f), (255f, 1.2f, 0.8f)])
        {
            // 横から斜め上へ突き出す、小さな結晶。
            b.At(Vector3.Up * height, new Vector3(0f, angle, 0f));
            b.Transform *= new Transform3D(new Basis(Vector3.Right, -0.75f), new Vector3(0f, 0f, -0.2f));
            SceneryMeshes.AddCrystal(b, size, 0.17f, CrystalColor.Lightened(0.15f));
        }

        return b.Build();
    }

    // --- F1 の判定表示 ---
    /// <summary>Simが当たりの計算に使う範囲を、その場の地面の高さからそのまま描く。予告中は黄、当たる間は赤。</summary>
    private void DrawBoxes()
    {
        const float halfDepth = 0.4f;
        _debugMesh.ClearSurfaces();
        var started = false;
        foreach (ref readonly var slot in _slots.AsSpan())
        {
            if (!slot.Hazard.IsPresent)
            {
                continue;
            }

            if (!started)
            {
                _debugMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                started = true;
            }

            var box = slot.Hazard.GetBox(0f);
            var (from, to) = (box.CenterS - (box.Width * 0.5f), box.CenterS + (box.Width * 0.5f));
            var (bottom, top) = (box.CenterY - (box.Height * 0.5f), box.CenterY + (box.Height * 0.5f));
            var color = slot.Hazard.IsActive ? new Color(1f, 0.15f, 0.1f, 0.4f) : new Color(1f, 0.9f, 0.2f, 0.16f);
            var line = color with { A = 0.95f };
            var count = Mathf.Max(Mathf.CeilToInt((to - from) / SegmentLength), 1);
            for (var i = 0; i < count; i++)
            {
                var a = Mathf.Lerp(from, to, (float)i / count);
                var b = Mathf.Lerp(from, to, (i + 1f) / count);
                AddQuad(_debugMesh, GetPoint(a, halfDepth, bottom), GetPoint(a, halfDepth, top), GetPoint(b, halfDepth, top), GetPoint(b, halfDepth, bottom), color, color);
                AddQuad(_debugMesh, GetPoint(a, -halfDepth, top), GetPoint(a, halfDepth, top), GetPoint(b, halfDepth, top), GetPoint(b, -halfDepth, top), color, color);
                foreach (var y in (ReadOnlySpan<float>)[bottom, top - 0.04f])
                {
                    AddQuad(_debugMesh, GetPoint(a, halfDepth, y), GetPoint(a, halfDepth, y + 0.04f), GetPoint(b, halfDepth, y + 0.04f), GetPoint(b, halfDepth, y), line, line);
                }
            }

            foreach (var s in (ReadOnlySpan<float>)[from, to - 0.04f])
            {
                AddQuad(
                    _debugMesh, GetPoint(s, halfDepth, bottom), GetPoint(s, halfDepth, top), GetPoint(s + 0.04f, halfDepth, top), GetPoint(s + 0.04f, halfDepth, bottom), line, line);
            }
        }

        if (started)
        {
            _debugMesh.SurfaceEnd();
        }
    }

    // --- 共通の部品 ---
    /// <summary>判定が近づくほど速くなる点滅（0〜1）。</summary>
    private static float GetBlink(float progress) =>
        0.5f + (0.5f * Mathf.Sin(Mathf.Tau * ((2f * progress) + (5f * progress * progress * progress))));

    /// <summary>床から <paramref name="y"/> の高さに、ラインの曲がりと起伏に沿った帯を敷く。</summary>
    /// <param name="platform">床にする足場。省略すると地面。</param>
    private void AddBand(float from, float to, float back, float front, float y, Color color, PlatformDef? platform = null)
    {
        var count = Mathf.Max(Mathf.CeilToInt((to - from) / SegmentLength), 1);
        for (var i = 0; i < count; i++)
        {
            var a = Mathf.Lerp(from, to, (float)i / count);
            var b = Mathf.Lerp(from, to, (i + 1f) / count);
            AddFlat(
                GetPoint(a, back, y + LiftY, platform), GetPoint(a, front, y + LiftY, platform),
                GetPoint(b, front, y + LiftY, platform), GetPoint(b, back, y + LiftY, platform), color, color);
        }
    }

    /// <summary>ラインに沿って立つ幕を張る。高さは床から測る。</summary>
    /// <param name="platform">床にする足場。省略すると地面。</param>
    private void AddCurtain(
        float from, float to, float lateral, float bottom, float top, Color bottomColor, Color topColor, PlatformDef? platform = null)
    {
        var count = Mathf.Max(Mathf.CeilToInt((to - from) / SegmentLength), 1);
        for (var i = 0; i < count; i++)
        {
            var a = Mathf.Lerp(from, to, (float)i / count);
            var b = Mathf.Lerp(from, to, (i + 1f) / count);
            AddFlat(
                GetPoint(a, lateral, bottom, platform), GetPoint(b, lateral, bottom, platform),
                GetPoint(b, lateral, top, platform), GetPoint(a, lateral, top, platform), bottomColor, topColor);
        }
    }

    /// <summary>カメラ側を向いた「︿」形の矢印。</summary>
    /// <param name="up">1 で上向き、-1 で下向き。</param>
    private void AddUpArrow(float s, float y, Color color, float up = 1f)
    {
        const float width = 0.32f;
        const float rise = 0.26f;
        const float thickness = 0.13f;
        foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
        {
            AddFlat(
                GetPoint(s + (side * width), 0.05f, y - (up * rise)), GetPoint(s, 0.05f, y),
                GetPoint(s, 0.05f, y + (up * thickness)), GetPoint(s + (side * width), 0.05f, y - (up * (rise - thickness))), color, color);
        }
    }

    /// <summary>床から <paramref name="height"/> の高さの位置。床は <paramref name="platform"/>、省略すると地面。</summary>
    private Vector3 GetPoint(float s, float lateral, float height, PlatformDef? platform = null)
    {
        var frame = _stage.SampleFrame(s);
        return frame.Position + (frame.Lateral * lateral) + (Vector3.Up * ((platform?.GetYAt(s) ?? _stage.Map.GetGroundY(s)) + height));
    }

    private void AddFlat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ab, Color cd)
    {
        if (!_hasSurface)
        {
            _hasSurface = true;
            _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        }

        AddQuad(_mesh, a, b, c, d, ab, cd);
    }

    /// <summary>四角面。<paramref name="ab"/> は a と b、<paramref name="cd"/> は c と d の色。</summary>
    private static void AddQuad(ImmediateMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ab, Color cd)
    {
        mesh.SurfaceSetColor(ab);
        mesh.SurfaceAddVertex(a);
        mesh.SurfaceAddVertex(b);
        mesh.SurfaceSetColor(cd);
        mesh.SurfaceAddVertex(c);
        mesh.SurfaceSetColor(ab);
        mesh.SurfaceAddVertex(a);
        mesh.SurfaceSetColor(cd);
        mesh.SurfaceAddVertex(c);
        mesh.SurfaceAddVertex(d);
    }

    private MeshInstance3D AddInstance(string name, Mesh mesh, Material material)
    {
        var instance = ViewParts.AddMesh(this, name, mesh, material, Vector3.Zero);
        instance.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return instance;
    }

    private static StandardMaterial3D CreateFlatMaterial(bool noDepthTest = false) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = true,
        NoDepthTest = noDepthTest,
    };

    /// <summary>ギミック1枠の、最後に受け取った状態と見た目。</summary>
    private struct Slot(MeshInstance3D crystal, ShaderMaterial material)
    {
        public readonly MeshInstance3D Crystal = crystal;
        public readonly ShaderMaterial Material = material;
        public StageHazard Hazard;

        /// <summary>刺さったクリスタルが消えるまでの残り（1〜0）と、刺さった位置。</summary>
        public float Fade;
        public float LandedS;
    }
}
