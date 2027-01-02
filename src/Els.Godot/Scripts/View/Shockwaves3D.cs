using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 暗転スキルとボスの大技の炸裂演出。アニメ調エネルギーシェーダーを適用した輪・光の柱・三日月・閃光・
/// 空間歪み（ディストーション）を技ごとに組み合わせ、時間差で弾けさせる。
/// 部品はすべて使い回すので、ノードは増えない。
/// </summary>
public partial class Shockwaves3D : Node3D
{
    /// <summary>同時に出せる部品の数。最も多い技（大爆発に衝撃波や柱が続く進化スキル）の約2発分。</summary>
    private const int Capacity = 128;

    /// <summary>カメラへ正対する光を、キャラクターに隠れないよう手前へ出す距離。</summary>
    private const float FrontZ = 0.5f;

    /// <summary>床に敷く光を、床と重ならないよう浮かせる高さ。</summary>
    private const float FloorY = 0.06f;

    /// <summary>白熱した芯の色。これだけは加算合成のコアシェーダーにして、鋭く光らせる。</summary>
    private static readonly Color Core = new(1.3f, 1.3f, 1.3f);

    /// <summary>XZ平面の輪を、カメラへ正対させる向き。</summary>
    private static readonly Basis Upright = new(Vector3.Right, Mathf.Pi * 0.5f);

    private static readonly StringName ParamColor = "effect_color";
    private static readonly StringName ParamDeepColor = "deep_color";
    private static readonly StringName ParamProgress = "progress";
    private static readonly StringName ParamStyle = "style";
    private static readonly StringName ParamSeed = "seed";

    private const string EnergyShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never;

        uniform vec3 effect_color : source_color = vec3(1.0, 0.55, 0.2);
        uniform vec3 deep_color : source_color = vec3(0.45, 0.12, 0.18);
        uniform float progress : hint_range(0.0, 1.0) = 0.0;
        uniform int style = 0; // 0: Ring/Crescent, 1: Beam/Spikes, 2: Disc/Streak
        uniform float seed = 0.0;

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
            float v_alpha = COLOR.a;
            float fade = 1.0 - progress * progress;
            float n = 0.5;
            float core_mask = 0.0;
            float shape = v_alpha;

            if (style == 0) {
                // Ring / Crescent: 放射状の鋭いエネルギー筋＋外縁白熱＋砕け散るディゾルブ
                float n1 = vnoise(vec2(UV.x * 22.0 + seed, UV.y * 5.0 - progress * 4.5));
                float n2 = vnoise(vec2(UV.x * 46.0 - seed * 1.7, UV.y * 9.0 - progress * 7.2));
                n = n1 * 0.62 + n2 * 0.38;
                float edge = exp(-pow((UV.y - 0.88) / 0.11, 2.0));
                float body = smoothstep(0.05, 0.85, UV.y) * v_alpha;
                float cut = mix(0.08, 0.78, progress * progress);
                float body_cut = smoothstep(cut, cut + 0.14, body * (0.48 + 0.85 * n));
                shape = clamp(body_cut * 0.85 + edge * v_alpha * (0.55 + 0.55 * n), 0.0, 1.0);
                core_mask = edge * v_alpha * (1.0 - progress * 0.55);
            } else if (style == 1) {
                // Beam / Spikes: 上へ激しく走る縦エネルギー筋＋根元の白熱
                float n1 = vnoise(vec2(UV.x * 10.0 + seed, UV.y * 4.5 - progress * 6.5));
                float n2 = vnoise(vec2(UV.x * 24.0 - seed, UV.y * 10.0 - progress * 11.0));
                n = n1 * 0.6 + n2 * 0.4;
                float center_line = 1.0 - abs(UV.x * 2.0 - 1.0);
                float base_hot = exp(-UV.y * 3.8) * pow(clamp(center_line, 0.0, 1.0), 0.7);
                float cut = mix(0.06, 0.75, progress * progress);
                float body_cut = smoothstep(cut, cut + 0.16, v_alpha * (0.45 + 0.9 * n));
                shape = clamp(body_cut * 0.9 + base_hot * 0.65, 0.0, 1.0);
                core_mask = clamp(base_hot * 0.95 + pow(v_alpha, 2.0) * smoothstep(0.42, 0.85, n) * 0.65, 0.0, 1.0);
            } else {
                // Disc / Streak: 鋭い中心コア＋放射状の光芒筋
                float n1 = vnoise(vec2(UV.x * 14.0 + seed, UV.y * 6.0 - progress * 5.0));
                n = n1;
                float core = pow(clamp(v_alpha, 0.0, 1.0), 1.6);
                float cut = mix(0.04, 0.65, progress * progress);
                shape = smoothstep(cut, cut + 0.18, v_alpha * (0.55 + 0.75 * n));
                core_mask = core * (0.65 + 0.35 * n);
            }

            float alpha = clamp(shape * fade, 0.0, 1.0);
            if (alpha < 0.01) {
                discard;
            }

            vec3 grad_col = mix(deep_color, effect_color, clamp(v_alpha * 1.1 + n * 0.32, 0.0, 1.0));
            vec3 streak_col = grad_col * (0.9 + 0.55 * smoothstep(0.32, 0.82, n));
            vec3 hot_col = mix(effect_color, vec3(1.0, 0.99, 0.96), 0.76);

            ALBEDO = streak_col * 1.2 + hot_col * core_mask * 2.15;
            ALPHA = alpha;
        }
        """;

    private const string CoreShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;

        uniform vec3 effect_color : source_color = vec3(1.0, 1.0, 1.0);
        uniform float progress : hint_range(0.0, 1.0) = 0.0;
        uniform int style = 2;
        uniform float seed = 0.0;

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
            float fade = 1.0 - progress * progress;
            float n = vnoise(vec2(UV.x * 16.0 + seed, UV.y * 8.0 - progress * 8.0));
            float sharp = pow(clamp(COLOR.a, 0.0, 1.0), 1.35) * (0.65 + 0.55 * n);
            float alpha = clamp(sharp * fade, 0.0, 1.0);
            if (alpha < 0.01) {
                discard;
            }

            ALBEDO = effect_color * (1.45 + 0.75 * sharp) * fade;
            ALPHA = alpha;
        }
        """;

    private const string DistortionShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never;

        uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
        uniform float progress : hint_range(0.0, 1.0) = 0.0;

        void fragment() {
            // UV.y: 0=中心, 1=外周。リング状の帯だけ背景を放射状に歪ませる
            float ring = exp(-pow((UV.y - 0.76) / 0.14, 2.0));
            float fade = (1.0 - progress) * (1.0 - progress);
            float strength = ring * fade * 0.026;
            if (strength < 0.0005) {
                discard;
            }

            float angle = UV.x * 6.2831853;
            vec2 dir = vec2(cos(angle), -sin(angle));
            vec2 uv = clamp(SCREEN_UV + dir * strength, vec2(0.002), vec2(0.998));
            vec3 refracted = texture(screen_tex, uv).rgb;
            ALBEDO = refracted + vec3(0.06, 0.09, 0.14) * ring * fade;
            ALPHA = clamp(ring * fade * 0.9, 0.0, 1.0);
        }
        """;

    private static Shader? _energyShader;
    private static Shader? _coreShader;
    private static Shader? _distortionShader;

    private readonly Slot[] _slots = new Slot[Capacity];
    private int _next;
    private Mesh _ring = null!;
    private Mesh _thinRing = null!;
    private Mesh _disc = null!;
    private Mesh _streak = null!;
    private Mesh _beam = null!;
    private Mesh _crescent = null!;
    private Mesh _spikes = null!;

    /// <summary>これから出す部品の基準。X がラインの +s、Z がカメラ側。</summary>
    private Transform3D _frame;

    public override void _Ready()
    {
        _energyShader ??= new Shader { Code = EnergyShaderCode };
        _coreShader ??= new Shader { Code = CoreShaderCode };
        _distortionShader ??= new Shader { Code = DistortionShaderCode };

        _ring = GlowMeshes.CreateRing(0.55f);
        _thinRing = GlowMeshes.CreateRing(0.82f);
        _disc = GlowMeshes.CreateDisc();
        _streak = GlowMeshes.CreateStreak();
        _beam = GlowMeshes.CreateBeam();
        _crescent = GlowMeshes.CreateCrescent();
        _spikes = GlowMeshes.CreateSpikes();

        for (var i = 0; i < Capacity; i++)
        {
            var paint = new ShaderMaterial { Shader = _energyShader };
            var light = new ShaderMaterial { Shader = _coreShader };
            var distort = new ShaderMaterial { Shader = _distortionShader };
            var node = ViewParts.AddMesh(this, $"Glow{i}", _ring, paint, Vector3.Zero);
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.Visible = false;
            _slots[i] = new Slot(node, paint, light, distort);
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var slot = ref _slots[i];
            if (slot.Active)
            {
                slot.Age += (float)delta;
                Apply(ref slot);
            }
        }
    }
    /// <summary>技の一撃が出た瞬間の演出を出す。</summary>
    /// <param name="hitIndex">何段目の一撃か（0始まり）。多段ヒットの回数は数えない。</param>
    public void Spawn(Stage3D stage, in FighterState attacker, MoveDef move, int hitIndex)
    {
        var hitbox = hitIndex > 0 ? move.SecondHitbox!.Value : move.Hitbox;
        SetFrame(stage, attacker.S + (attacker.Facing * hitbox.OffsetS), attacker.Y, attacker.DepthLane);
        var color = SwingPose.Get(move, hitIndex).Color;
        var radius = hitbox.Width * 0.75f;
        if (SpawnEvolved(move, hitbox, hitIndex, color, radius, attacker.Facing))
        {
            return;
        }

        switch (move.Id)
        {
            case MoveId.SkillRising:
                SpawnRising(color, radius, attacker.Facing);
                break;
            case MoveId.SkillMeteor:
                SpawnMeteor(color, radius);
                break;
            case MoveId.SkillGrandCross when hitIndex == 0:
                SpawnCrossOpening(color, attacker.Facing);
                break;
            case MoveId.SkillGrandCross:
                SpawnCrossFinish(color, radius);
                break;
            case MoveId.BowSkillAssaultKick:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, color, 1.3f);
                break;
            case MoveId.BowSkillAssaultKickFinish:
                SpawnRising(color, radius, attacker.Facing);
                break;
            case MoveId.StaffZ4:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, new Color("ff9ae0"), hitbox.Width * 0.6f);
                break;
            case MoveId.StaffXXZ:
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height, attacker.Facing);
                break;
            case MoveId.StaffSkillManaPillar:
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height * 1.25f, attacker.Facing);
                SpawnBeam(color, 0f, 2.1f, 6.4f, 0f, 0.7f);
                SpawnBeam(new Color("ffc23a"), 0f, 1.3f, 6f, 0.04f, 0.6f);
                SpawnBeam(Core, 0f, 0.55f, 6.8f, 0f, 0.5f);
                SpawnFloorRing(color, radius * 1.3f, 0.1f);
                SpawnDistortion(Vector3.Up * 1.2f, radius * 1.4f);
                break;
            case MoveId.BossQuake:
            case MoveId.LargeBossSlam:
                SpawnQuake(color, hitbox.Width * 0.5f);
                break;
            default:
                if (move.Projectile is { } shot)
                {
                    SetFrame(stage, attacker.S + (attacker.Facing * 0.8f), attacker.Y, attacker.DepthLane);
                    SpawnBurst(Vector3.Up * Mathf.Min(shot.OffsetY, 1.6f), color, 1.5f);
                    SpawnFloorRing(color, 2f, 0f);
                    break;
                }

                SpawnFloorRing(color, radius, 0f);
                break;
        }
    }

    /// <summary>転職で進化した技のうち、炸裂の仕方が元の技と違うものの演出を出す。元の技と同じでよければ false。</summary>
    private bool SpawnEvolved(MoveDef move, in HitboxDef hitbox, int hitIndex, Color color, float radius, int facing)
    {
        switch (move.Evolution)
        {
            // 落ちてきた巨大な剣が突き刺さる衝撃。続く爆発は2段目で見せる。
            case SkillEvolution.BigBangBlade when hitIndex == 0:
                SpawnQuake(color, hitbox.Width * 0.6f);
                SpawnBeam(color, 0f, 2.2f, 8f, 0f, 0.5f);
                SpawnBeam(Core, 0f, 0.8f, 9f, 0f, 0.4f);
                return true;
            case SkillEvolution.BigBangBlade:
                SpawnNova(color, hitbox.Width * 0.62f);
                return true;
            case SkillEvolution.GalaxyNova when hitIndex == 0:
                SpawnCrossOpening(color, facing);
                SpawnImplosion(color, move.GravityField!.Value.Radius);
                return true;
            case SkillEvolution.GalaxyNova:
                SpawnNova(color, hitbox.Width * 0.5f);
                return true;
            case SkillEvolution.MeteorFall when hitIndex == 1:
                SpawnNova(color, hitbox.Width * 0.5f);
                return true;
            case SkillEvolution.ReflectNova when hitIndex == 1:
                SpawnNova(color, hitbox.Width * 0.45f);
                return true;
            case SkillEvolution.ReflectNova:
                SpawnFacingRing(Vector3.Up * 1.1f, color, hitbox.Width * 0.5f, 0f);
                SpawnFacingRing(Vector3.Up * 1.1f, color, hitbox.Width * 0.42f, 0.1f);
                SpawnBurst(Vector3.Up * 1.1f, color, 2.2f);
                SpawnFloorRing(color, radius, 0f);
                return true;
            case SkillEvolution.DragonRise when hitIndex == 1:
                SpawnRising(color, radius, facing);
                SpawnBeam(color, 0f, 2.6f, 8.5f, 0.04f, 0.7f);
                return true;
            case SkillEvolution.SonicBurst when hitIndex == 1:
                SpawnQuake(color, hitbox.Width * 0.5f);
                return true;
            case SkillEvolution.OverkillSlash when hitIndex == 1:
            case SkillEvolution.GravitySlash when hitIndex == 1:
                SpawnGreatSlash(color, radius, facing);
                return true;
            case SkillEvolution.GravitySlash:
                SpawnFacingRing(Vector3.Up * 1.1f, color, radius * 0.7f, 0f);
                SpawnFloorRing(color, radius, 0f);
                SpawnFloorRing(color, radius, 0.12f);
                return true;
            case SkillEvolution.FlareKick when hitIndex == 1:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, color, radius * 0.8f);
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height, facing);
                SpawnDistortion(Vector3.Up * hitbox.OffsetY, radius * 1.3f);
                return true;
            case SkillEvolution.BlinkSlash:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, color, radius * 0.55f);
                SpawnSlash(new Vector3(0f, hitbox.OffsetY, FrontZ), color, 0.5f, hitbox.Width * 0.6f, 0.3f, 0f, 0.36f);
                SpawnSlash(new Vector3(0f, hitbox.OffsetY, FrontZ), color, -0.6f, hitbox.Width * 0.6f, 0.3f, 0.07f, 0.36f);
                SpawnFloorRing(color, radius * 0.8f, 0f);
                return true;
            case SkillEvolution.DimensionShift:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, color, radius);
                SpawnFloorRing(color, radius * 1.2f, 0f);
                SpawnDistortion(new Vector3(0f, hitbox.OffsetY, FrontZ), radius * 1.9f, 0.34f);
                return true;
            case SkillEvolution.ManaStorm:
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height * 1.2f, facing);
                SpawnFlames(color.Lerp(Colors.White, 0.4f), hitbox.Width * 0.34f, hitbox.Height * 1.5f, -facing);
                SpawnBeam(Core, 0f, 0.7f, 7f, 0f, 0.6f);
                SpawnFloorRing(color, radius * 1.1f, 0.12f);
                SpawnDistortion(Vector3.Up * 1.6f, radius * 1.3f, 0.4f);
                return true;
            default:
                return false;
        }
    }

    /// <summary>地面を走る衝撃波1つ分。棘と光の柱が、その場で弾ける。</summary>
    public void SpawnShockBurst(Stage3D stage, float s, float floorY, byte depthLane, Color color, float halfWidth, float halfHeight)
    {
        SetFrame(stage, s, floorY, depthLane);
        var hot = color.Lerp(Colors.White, 0.35f);
        SpawnFloorRing(color, halfWidth * 1.5f, 0f);
        SpawnDistortion(new Vector3(0f, halfHeight, FrontZ), halfWidth * 1.4f, 0.22f);
        Emit(new Glow(_spikes, hot, 0.4f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(halfWidth * 0.4f, halfHeight * 0.5f, halfWidth * 0.4f),
            ScaleTo = new Vector3(halfWidth * 1.15f, halfHeight * 1.9f, halfWidth * 1.15f),
        });
        for (var i = -1; i <= 1; i++)
        {
            SpawnBeam(i == 0 ? hot : color, i * halfWidth * 0.55f, halfWidth * 0.38f, halfHeight * (i == 0 ? 2.9f : 2f), Mathf.Abs(i) * 0.03f, 0.42f);
        }

        SpawnShards(Vector3.Up * 0.2f, color, 5, halfWidth * 1.3f, upperHalfOnly: true);
    }

    /// <summary>柱が地面を割って出る瞬間の、小さな輪と破片。</summary>
    public void SpawnEruption(Stage3D stage, float s, float floorY, byte depthLane, Color color, float halfWidth)
    {
        SetFrame(stage, s, floorY, depthLane);
        SpawnFloorRing(color, halfWidth * 1.9f, 0f);
        SpawnShards(Vector3.Up * 0.15f, color, 4, halfWidth * 2f, upperHalfOnly: true);
    }

    /// <summary>マークした相手へ届く斬撃。離れた相手の上で、十字の閃光が弾ける。</summary>
    public void SpawnMarkedSlash(Stage3D stage, float s, float y, byte depthLane, Color color)
    {
        SetFrame(stage, s, y, depthLane);
        var center = new Vector3(0f, 0f, FrontZ);
        SpawnSlash(center, color, 0.7f, 2.6f, 0.42f, 0f, 0.42f);
        SpawnSlash(center, color, -0.7f, 2.6f, 0.42f, 0.05f, 0.42f);
        SpawnSlash(center, Core, 0.7f, 2.1f, 0.16f, 0f, 0.34f);
        SpawnSlash(center, Core, -0.7f, 2.1f, 0.16f, 0.05f, 0.34f);
        SpawnFacingRing(center, color, 1.5f, 0f);
    }

    /// <summary>飛び道具が爆発した演出を出す。</summary>
    public void SpawnExplosion(Stage3D stage, float s, float y, float floorY, byte depthLane, Color color, float radius)
    {
        SetFrame(stage, s, y, depthLane);
        var hot = color.Lerp(new Color("ffd040"), 0.5f);
        SpawnBurst(Vector3.Zero, color, radius);
        SpawnFlash(new Vector3(0f, 0f, FrontZ * 0.5f), hot, radius * 0.95f, 0.36f);
        SpawnDistortion(new Vector3(0f, 0f, FrontZ * 0.6f), radius * 1.65f, 0.28f);
        if (y - floorY > radius)
        {
            return;
        }

        SetFrame(stage, s, floorY, depthLane);
        SpawnFloorRing(hot, radius * 1.25f, 0.04f);
        for (var i = -1; i <= 1; i++)
        {
            SpawnBeam(hot, i * radius * 0.5f, radius * 0.24f, radius * (i == 0 ? 1.7f : 1.15f), Mathf.Abs(i) * 0.05f, 0.4f);
        }
    }

    /// <summary>突進で蹴り上げる土煙と火花を、足元に残す。</summary>
    public void SpawnChargeTrail(Stage3D stage, in FighterState attacker)
    {
        SetFrame(stage, attacker.S, attacker.Y, attacker.DepthLane);
        var color = SwingPose.Get(attacker.ActiveMove).Color;
        SpawnFloorRing(color, 1.1f, 0f);
        for (var i = 0; i < 3; i++)
        {
            var height = 0.25f + (i * 0.55f);
            Emit(new Glow(_streak, color, 0.35f)
            {
                From = new Vector3(attacker.Facing * -0.4f, height, FrontZ),
                To = new Vector3(attacker.Facing * (-1.7f + (i * 0.3f)), height + 0.15f, FrontZ),
                ScaleFrom = new Vector3(0.9f, 0.09f, 1f),
                ScaleTo = new Vector3(0.35f, 0.03f, 1f),
            });
        }
    }

    /// <summary>敵が現れた場所に、光の柱と輪を立てる。</summary>
    public void SpawnArrival(Stage3D stage, float s, float y, byte depthLane, Color color, float radius)
    {
        SetFrame(stage, s, y, depthLane);
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.5f, 0.1f);
        SpawnBeam(color, 0f, radius * 0.6f, radius * 3f, 0f, 0.5f);
        SpawnShards(Vector3.Up * 0.3f, color, 8, radius * 1.1f, upperHalfOnly: true);
    }

    /// <summary>瞬間移動の、消えた場所・現れた場所に光を弾けさせる。</summary>
    public void SpawnTeleport(Stage3D stage, float s, float y, byte depthLane, Color color)
    {
        SetFrame(stage, s, y, depthLane);
        SpawnFloorRing(color, 1.5f, 0f);
        SpawnBeam(color, 0f, 0.75f, 3.2f, 0f, 0.45f);
        SpawnBeam(Core, 0f, 0.28f, 3.6f, 0f, 0.35f);
        SpawnBurst(Vector3.Up * 0.8f, color, 1.25f);
    }

    /// <summary>味方を強化する範囲いっぱいまで、魔法の輪を床に広げる。</summary>
    public void SpawnBuffRing(Stage3D stage, float s, float y, byte depthLane, Color color, float radius)
    {
        const float duration = 0.95f;
        SetFrame(stage, s, y, depthLane);
        for (var i = 0; i < 3; i++)
        {
            Emit(new Glow(i == 0 ? _ring : _thinRing, i == 1 ? color.Lerp(Colors.White, 0.55f) : color, duration)
            {
                From = Vector3.Up * (FloorY + (i * 0.02f)),
                To = Vector3.Up * (FloorY + (i * 0.02f)),
                ScaleFrom = Vector3.One * (radius * 0.05f),
                ScaleTo = Vector3.One * radius,
                Delay = i * 0.12f,
            });
        }

        foreach (var side in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            Emit(new Glow(_beam, color.Lerp(Colors.White, 0.35f), duration)
            {
                From = Vector3.Zero,
                To = Vector3.Right * (side * radius),
                ScaleFrom = new Vector3(0.6f, 2.6f, 1f),
                ScaleTo = new Vector3(0.3f, 1.3f, 1f),
            });
        }

        SpawnFacingRing(Vector3.Up * 0.8f, color, 2.4f, 0f);
    }

    private void SetFrame(Stage3D stage, float s, float y, byte depthLane)
    {
        var frame = stage.SampleFrame(s, depthLane);

        // 床に立つ光は垂直のまま、横への広がりだけを坂に沿わせる。
        _frame = new Transform3D(new Basis(frame.Tangent + (Vector3.Up * stage.GetSurfaceSlope(s, y)), Vector3.Up, frame.Lateral), frame.Position + (Vector3.Up * y));
    }

    public void Clear()
    {
        for (var i = 0; i < Capacity; i++)
        {
            _slots[i].Active = false;
            _slots[i].Node.Visible = false;
        }
    }

    /// <summary>ライジングスラッシュ: 光の柱に沿って、三日月の斬撃波が次々と駆け上がる。</summary>
    private void SpawnRising(Color color, float radius, int facing)
    {
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.35f, 0.12f);
        SpawnBeam(color, 0f, 1.5f, 5.5f, 0f, 0.6f);
        SpawnBeam(Core, 0f, 0.5f, 6.5f, 0f, 0.42f);
        SpawnDistortion(new Vector3(0f, 1.4f, FrontZ), radius * 1.45f, 0.24f);
        for (var i = 0; i < 3; i++)
        {
            var size = 1.15f + (i * 0.25f);
            Emit(new Glow(_crescent, i == 0 ? Core : color, 0.5f)
            {
                From = new Vector3(facing * -0.3f, 0.2f, FrontZ),
                To = new Vector3(facing * 0.35f, 2.2f + (i * 0.75f), FrontZ),
                ScaleFrom = Vector3.One * (size * 0.7f),
                ScaleTo = new Vector3(size * 1.35f, size * 1.1f, 1f),
                Rotation = new Basis(Vector3.Back, facing * -0.3f),
                Delay = i * 0.075f,
            });
        }

        for (var i = 0; i < 9; i++)
        {
            var x = Scatter(i) * 1.9f;
            Emit(new Glow(_streak, i % 3 == 0 ? Core : color, 0.45f)
            {
                From = new Vector3(x, 0.3f, FrontZ * Scatter(i + 5)),
                To = new Vector3(x * 1.1f, 2.4f + (Mathf.Abs(Scatter(i + 11)) * 2f), FrontZ * Scatter(i + 5)),
                ScaleFrom = new Vector3(0.09f, 0.3f, 1f),
                ScaleTo = new Vector3(0.04f, 1f, 1f),
                Delay = i * 0.025f,
            });
        }
    }
    /// <summary>メテオブレイク: 着地点から棘と衝撃波が走り、左右へ順に火柱が噴き上がる。</summary>
    private void SpawnMeteor(Color color, float radius)
    {
        var hot = color.Lerp(new Color("ffd040"), 0.5f);
        SpawnFlash(Vector3.Up * 0.5f, Core, 2.4f, 0.22f);
        SpawnDistortion(new Vector3(0f, 0.7f, FrontZ), radius * 1.6f, 0.26f);
        SpawnFloorRing(hot, radius * 0.7f, 0f);
        SpawnFloorRing(color, radius, 0.08f);
        SpawnFloorRing(color, radius * 1.35f, 0.18f);
        SpawnFacingRing(Vector3.Up * 0.5f, color, radius * 0.6f, 0f);
        SpawnBeam(color, 0f, 1.4f, 5f, 0f, 0.55f);
        SpawnBeam(Core, 0f, 0.5f, 6f, 0f, 0.4f);
        Emit(new Glow(_spikes, hot, 0.5f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.5f, 0.8f),
            ScaleTo = new Vector3(radius * 0.72f, 1.9f, radius * 0.72f),
        });
        for (var i = 1; i <= 3; i++)
        {
            var height = 3.4f - (i * 0.65f);
            SpawnBeam(hot, i * 0.95f, 0.5f, height, i * 0.07f, 0.45f);
            SpawnBeam(hot, i * -0.95f, 0.5f, height, i * 0.07f, 0.45f);
        }

        SpawnShards(Vector3.Up * 0.3f, hot, 12, radius * 0.85f, upperHalfOnly: true);
    }

    /// <summary>大地砕き: 判定の端まで棘と衝撃波が走り、左右へ順に土柱が噴き上がる。</summary>
    private void SpawnQuake(Color color, float reach)
    {
        var dust = new Color("d9b27a");
        SpawnFlash(Vector3.Up * 0.4f, color, 1.9f, 0.22f);
        SpawnDistortion(new Vector3(0f, 0.6f, FrontZ), reach * 1.4f, 0.26f);
        SpawnFloorRing(color, reach, 0f);
        SpawnFloorRing(dust, reach * 1.25f, 0.09f);
        Emit(new Glow(_spikes, dust, 0.45f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.4f, 0.8f),
            ScaleTo = new Vector3(reach, 1.5f, reach),
        });
        for (var i = 1; i <= 3; i++)
        {
            var x = reach * i / 3f;
            SpawnBeam(color, x, 0.42f, 2.3f - (i * 0.35f), i * 0.05f, 0.4f);
            SpawnBeam(color, -x, 0.42f, 2.3f - (i * 0.35f), i * 0.05f, 0.4f);
        }

        SpawnShards(Vector3.Up * 0.3f, dust, 10, reach * 0.9f, upperHalfOnly: true);
    }

    /// <summary>その場で弾ける、小さな閃光と輪と破片。</summary>
    private void SpawnBurst(Vector3 center, Color color, float radius)
    {
        center += Vector3.Back * FrontZ;
        SpawnFlash(center, Core, radius * 0.6f, 0.16f);
        SpawnFacingRing(center, color, radius, 0f);
        SpawnShards(center, color, 8, radius * 1.1f, upperHalfOnly: false);
    }

    /// <summary>手前から奥へ順に噴き上がる炎の柱。</summary>
    private void SpawnFlames(Color color, float reach, float height, int facing)
    {
        var hot = color.Lerp(new Color("ffd040"), 0.45f);
        SpawnFloorRing(color, reach, 0f);
        for (var i = 0; i < 5; i++)
        {
            var x = facing * Mathf.Lerp(-0.85f, 0.85f, i / 4f) * reach;
            SpawnBeam(i % 2 == 0 ? color : hot, x, 0.55f, height * (i % 2 == 0 ? 1f : 0.8f), i * 0.03f, 0.42f);
        }

        SpawnShards(Vector3.Up * 0.3f, hot, 9, height * 0.8f, upperHalfOnly: true);
    }

    /// <summary>グランドクロス1段目: 溜めの前触れになる、横一文字の閃光。</summary>
    private void SpawnCrossOpening(Color color, int facing)
    {
        var center = new Vector3(0f, 1f, FrontZ);
        const float tilt = 0f;
        SpawnSlash(center, color, tilt, 3.4f, 0.45f, 0f, 0.42f);
        SpawnSlash(center, Core, tilt, 2.8f, 0.18f, 0f, 0.34f);
        SpawnFacingRing(center, color, 1.3f, 0f);
        SpawnShards(center, color, 6, 1.6f, upperHalfOnly: false);
    }

    /// <summary>グランドクロス2段目: 巨大な十字の閃光が弾け、遅れて斜めの十字と残光が重なる。</summary>
    private void SpawnCrossFinish(Color color, float radius)
    {
        var center = new Vector3(0f, 1.5f, FrontZ);
        SpawnFlash(center, Core, 1.3f, 0.14f);
        SpawnDistortion(center, radius * 1.55f, 0.28f);
        foreach (var angle in (System.ReadOnlySpan<float>)[0f, Mathf.Pi * 0.5f])
        {
            SpawnSlash(center, color, angle, 5f, 1f, 0f, 0.62f);
            SpawnSlash(center, Core, angle, 4.4f, 0.42f, 0f, 0.55f);
            SpawnSlash(center, color, angle, 5.8f, 0.3f, 0.26f, 0.45f);
        }

        SpawnSlash(center, color, Mathf.Pi * 0.25f, 3f, 0.36f, 0.1f, 0.42f);
        SpawnSlash(center, color, Mathf.Pi * -0.25f, 3f, 0.36f, 0.1f, 0.42f);
        SpawnFacingRing(center, color, radius * 0.75f, 0f);
        SpawnFacingRing(center, color, radius * 1.05f, 0.14f);
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.4f, 0.14f);
        SpawnBeam(color, 0f, 1.2f, 6.5f, 0.04f, 0.6f);
        Emit(new Glow(_spikes, color, 0.45f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.4f, 0.8f),
            ScaleTo = new Vector3(radius * 0.7f, 1.4f, radius * 0.7f),
        });
        SpawnShards(center, color, 14, radius, upperHalfOnly: false);
    }

    /// <summary>周りを丸ごと呑み込む大爆発。何重もの輪と光の柱が、<paramref name="radius"/> の先まで広がる。</summary>
    private void SpawnNova(Color color, float radius)
    {
        var hot = color.Lerp(Colors.White, 0.45f);
        var center = new Vector3(0f, 1.5f, FrontZ);

        // 加算の面が何枚も重なるので、広い面ほど暗くして、中の敵と輪の形が白飛びで消えないようにする。
        var dim = color.Darkened(0.5f);
        SpawnFlash(center, Core, radius * 0.3f, 0.2f);
        SpawnFlash(center, dim, radius * 0.9f, 0.5f);
        SpawnDistortion(center, radius * 1.7f, 0.42f);
        SpawnFacingRing(center, color, radius, 0f);
        SpawnFacingRing(center, hot, radius * 0.72f, 0.08f);
        SpawnFacingRing(center, color, radius * 1.2f, 0.18f);
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(dim, radius * 1.2f, 0.1f);
        SpawnFloorRing(dim, radius * 1.45f, 0.22f);
        Emit(new Glow(_spikes, dim, 0.55f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.5f, 0.8f),
            ScaleTo = new Vector3(radius * 0.5f, 2.4f, radius * 0.5f),
        });
        SpawnBeam(dim, 0f, radius * 0.38f, radius * 1.5f, 0f, 0.65f);
        SpawnBeam(Core, 0f, radius * 0.08f, radius * 1.7f, 0f, 0.5f);
        for (var i = 1; i <= 2; i++)
        {
            var height = radius * (1.15f - (i * 0.3f));
            SpawnBeam(hot, i * radius * 0.36f, radius * 0.13f, height, i * 0.07f, 0.5f);
            SpawnBeam(hot, i * radius * -0.36f, radius * 0.13f, height, i * 0.07f, 0.5f);
        }

        SpawnShards(center, color, 16, radius * 1.15f, upperHalfOnly: false);
    }

    /// <summary>重力場が開く瞬間に、外から中心へ縮む輪。</summary>
    private void SpawnImplosion(Color color, float radius)
    {
        for (var i = 0; i < 3; i++)
        {
            Emit(new Glow(i == 0 ? _ring : _thinRing, color, 0.6f)
            {
                From = Vector3.Up * (FloorY + (i * 0.02f)),
                To = Vector3.Up * (FloorY + (i * 0.02f)),
                ScaleFrom = Vector3.One * radius,
                ScaleTo = Vector3.One * (radius * 0.08f),
                Delay = i * 0.12f,
            });
        }

        SpawnDistortion(new Vector3(0f, 1f, FrontZ), radius * 0.6f, 0.5f);
    }

    /// <summary>横一文字の大きな斬撃。閃光の筋が前へ走り、破片が散る。</summary>
    private void SpawnGreatSlash(Color color, float radius, int facing)
    {
        var center = new Vector3(0f, 1.2f, FrontZ);
        SpawnSlash(center, color, facing * 0.16f, radius * 1.15f, 0.8f, 0f, 0.5f);
        SpawnSlash(center, Core, facing * 0.16f, radius, 0.3f, 0f, 0.42f);
        SpawnSlash(center, color, facing * -0.2f, radius * 0.9f, 0.3f, 0.08f, 0.42f);
        SpawnFlash(center, Core, 1.1f, 0.14f);
        SpawnFacingRing(center, color, radius * 0.6f, 0f);
        SpawnFloorRing(color, radius, 0f);
        SpawnDistortion(center, radius * 1.2f, 0.26f);
        SpawnShards(center, color, 10, radius * 0.9f, upperHalfOnly: false);
    }

    /// <summary>大技炸裂の瞬間だけ背景をリング状に一瞬歪ませる衝撃波。</summary>
    private void SpawnDistortion(Vector3 center, float radius, float duration = 0.25f) => Emit(new Glow(_disc, Colors.White, duration)
    {
        From = center,
        To = center,
        ScaleFrom = Vector3.One * (radius * 0.12f),
        ScaleTo = Vector3.One * radius,
        IsDistortion = true,
    });

    private void SpawnFloorRing(Color color, float radius, float delay) => Emit(new Glow(_ring, color, 0.45f)
    {
        From = Vector3.Up * FloorY,
        To = Vector3.Up * FloorY,
        ScaleFrom = Vector3.One * (radius * 0.15f),
        ScaleTo = Vector3.One * radius,
        Delay = delay,
    });

    private void SpawnFacingRing(Vector3 center, Color color, float radius, float delay) => Emit(new Glow(_thinRing, color, 0.4f)
    {
        From = center,
        To = center,
        ScaleFrom = Vector3.One * (radius * 0.15f),
        ScaleTo = Vector3.One * radius,
        Rotation = Upright,
        Delay = delay,
    });

    private void SpawnFlash(Vector3 center, Color color, float radius, float duration) => Emit(new Glow(_disc, color, duration)
    {
        From = center,
        To = center,
        ScaleFrom = Vector3.One * (radius * 0.4f),
        ScaleTo = Vector3.One * radius,
    });

    private void SpawnBeam(Color color, float x, float width, float height, float delay, float duration) => Emit(new Glow(_beam, color == Core ? Core : color.Lerp(Colors.White, 0.25f), duration)
    {
        From = new Vector3(x, 0f, 0f),
        To = new Vector3(x, 0f, 0f),
        ScaleFrom = new Vector3(width, height * 0.35f, 1f),
        ScaleTo = new Vector3(width * 0.3f, height, 1f),
        Delay = delay,
    });

    private void SpawnSlash(Vector3 center, Color color, float angle, float length, float width, float delay, float duration) =>
        Emit(new Glow(_streak, color, duration)
        {
            From = center,
            To = center,
            ScaleFrom = new Vector3(length * 0.3f, width, 1f),
            ScaleTo = new Vector3(length, width * 0.4f, 1f),
            Rotation = new Basis(Vector3.Back, angle),
            Delay = delay,
        });

    private void SpawnShards(Vector3 center, Color color, int count, float distance, bool upperHalfOnly)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (i + 0.5f + (Scatter(i) * 0.3f)) * (upperHalfOnly ? Mathf.Pi : Mathf.Tau) / count;
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var reach = distance * (1f + (Scatter(i + 7) * 0.3f));
            Emit(new Glow(_streak, i % 3 == 0 ? Core : color, 0.45f)
            {
                From = center + (direction * 0.3f),
                To = center + (direction * reach),
                ScaleFrom = new Vector3(0.6f, 0.1f, 1f),
                ScaleTo = new Vector3(0.22f, 0.03f, 1f),
                Rotation = new Basis(Vector3.Back, angle),
            });
        }
    }

    private static float Scatter(int index) => (Mathf.PosMod(index * 0.618034f, 1f) * 2f) - 1f;

    private int GetStyle(Mesh mesh) =>
        mesh == _beam || mesh == _spikes ? 1 :
        mesh == _disc || mesh == _streak ? 2 : 0;

    private static Color ComputeDeepColor(Color color)
    {
        color.ToHsv(out var h, out var s, out var v);
        var shift = h < 0.25f || h > 0.85f ? -0.06f : 0.07f;
        return Color.FromHsv(Mathf.PosMod(h + shift, 1f), Mathf.Clamp(s * 1.15f, 0.55f, 1f), v * 0.35f, 1f);
    }

    private void Emit(in Glow glow)
    {
        var idx = _next;
        ref var slot = ref _slots[idx];
        _next = (_next + 1) % Capacity;
        slot.Glow = glow;
        slot.Frame = _frame;
        slot.Age = 0f;
        slot.Active = true;
        slot.Node.Mesh = glow.Mesh;

        if (glow.IsDistortion)
        {
            slot.Node.MaterialOverride = slot.Distort;
        }
        else if (glow.Color == Core)
        {
            slot.Node.MaterialOverride = slot.Light;
            slot.Light.SetShaderParameter(ParamColor, glow.Color);
            slot.Light.SetShaderParameter(ParamStyle, GetStyle(glow.Mesh));
            slot.Light.SetShaderParameter(ParamSeed, idx * 3.71f);
        }
        else
        {
            slot.Node.MaterialOverride = slot.Paint;
            slot.Paint.SetShaderParameter(ParamColor, glow.Color);
            slot.Paint.SetShaderParameter(ParamDeepColor, ComputeDeepColor(glow.Color));
            slot.Paint.SetShaderParameter(ParamStyle, GetStyle(glow.Mesh));
            slot.Paint.SetShaderParameter(ParamSeed, idx * 3.71f);
        }

        Apply(ref slot);
    }

    private static void Apply(ref Slot slot)
    {
        ref readonly var glow = ref slot.Glow;
        var t = (slot.Age - glow.Delay) / glow.Duration;
        slot.Active = t < 1f;
        slot.Node.Visible = t is >= 0f and < 1f;
        if (!slot.Node.Visible)
        {
            return;
        }

        var spread = 1f - Mathf.Pow(1f - t, 3f);
        var mat = glow.IsDistortion ? slot.Distort : glow.Color == Core ? slot.Light : slot.Paint;
        mat.SetShaderParameter(ParamProgress, t);
        slot.Node.Transform = slot.Frame * new Transform3D(
            glow.Rotation.ScaledLocal(glow.ScaleFrom.Lerp(glow.ScaleTo, spread)), glow.From.Lerp(glow.To, spread));
    }

    /// <summary>1つの光の形と動き。位置と大きさは From から To へ、減速しながら変わる。</summary>
    private readonly record struct Glow(Mesh Mesh, Color Color, float Duration)
    {
        public Vector3 From { get; init; }
        public Vector3 To { get; init; }
        public Vector3 ScaleFrom { get; init; }
        public Vector3 ScaleTo { get; init; }
        public Basis Rotation { get; init; } = Basis.Identity;
        public float Delay { get; init; }
        public bool IsDistortion { get; init; }
    }

    private struct Slot(MeshInstance3D node, ShaderMaterial paint, ShaderMaterial light, ShaderMaterial distort)
    {
        public readonly MeshInstance3D Node = node;
        public readonly ShaderMaterial Paint = paint;
        public readonly ShaderMaterial Light = light;
        public readonly ShaderMaterial Distort = distort;
        public Glow Glow;
        public Transform3D Frame;
        public float Age;
        public bool Active;
    }
}
