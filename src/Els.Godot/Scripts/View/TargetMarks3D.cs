using System;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ソードバスターの1撃目で敵へ放つ矢と、マークの表示。矢はすぐに飛び着いて敵に刺さったまま残り、2撃目まで照準が回り続ける。
/// 当たりはSimが決め、ここでは <see cref="FighterState.MarkedTargets"/> を見て出し入れするだけ。
/// </summary>
public partial class TargetMarks3D : Node3D
{
    private const int Capacity = 32;

    /// <summary>矢が飛び着くまでの秒数と、照準が消えるまでの秒数。</summary>
    private const float FlightSeconds = 0.11f;
    private const float FadeSeconds = 0.16f;

    /// <summary>矢を放つ高さと、照準をキャラクターの手前へ出す距離(m)。</summary>
    private const float MuzzleY = 1.1f;
    private const float FrontZ = 0.55f;
    private const int TickCount = 4;

    private static readonly Color MarkColor = new("5affc8");

    private readonly Mark[] _marks = new Mark[Capacity];
    private int _next;

    public override void _Ready()
    {
        var arrow = WeaponMeshes.BuildArrow(new Color("d8fff0"), MarkColor);
        var ring = GlowMeshes.CreateRing(0.86f);
        var streak = GlowMeshes.CreateStreak();
        for (var i = 0; i < Capacity; i++)
        {
            var root = new Node3D { Name = $"Mark{i}", Visible = false };
            AddChild(root);
            var shaft = LowPolyShader.CreateMaterial(dimExempt: true);
            LowPolyShader.SetGlow(shaft, MarkColor, 0.45f, Colors.White, 0f);
            var glow = ViewParts.CreateGlowMaterial();
            var body = ViewParts.AddMesh(root, "Arrow", arrow, shaft, Vector3.Zero);
            var trail = ViewParts.AddMesh(root, "Trail", streak, glow, Vector3.Zero);
            var sight = new Node3D { Name = "Sight" };
            root.AddChild(sight);
            var outer = ViewParts.AddMesh(sight, "Outer", ring, glow, Vector3.Zero);
            outer.RotationDegrees = new Vector3(90f, 0f, 0f);
            var inner = ViewParts.AddMesh(sight, "Inner", ring, glow, Vector3.Zero);
            inner.RotationDegrees = new Vector3(90f, 0f, 0f);
            inner.Scale = Vector3.One * 0.42f;
            for (var t = 0; t < TickCount; t++)
            {
                // 照準の四方から中心へ向かう目盛り。
                var (sin, cos) = Mathf.SinCos(Mathf.Tau * t / TickCount);
                var tick = ViewParts.AddMesh(sight, $"Tick{t}", streak, glow, new Vector3(cos, sin, 0f) * 0.92f);
                tick.Basis = new Basis(Vector3.Back, Mathf.Tau * t / TickCount).ScaledLocal(new Vector3(0.34f, 0.07f, 1f));
                tick.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }

            body.CastShadow = trail.CastShadow = outer.CastShadow = inner.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _marks[i] = new Mark { Root = root, Body = body, Trail = trail, Sight = sight, Glow = glow };
        }
    }

    /// <summary><paramref name="attacker"/> から <paramref name="target"/> へ矢を放つ。</summary>
    public void Launch(int attacker, int target)
    {
        ref var mark = ref _marks[_next];
        _next = (_next + 1) % Capacity;
        mark.Active = true;
        mark.Attacker = attacker;
        mark.Target = target;
        mark.Age = 0f;
        mark.Fade = 0f;
    }

    public void Render(ReadOnlySpan<FighterState> previous, ReadOnlySpan<FighterState> current, ReadOnlySpan<FighterSpec> specs, float alpha, Stage3D stage, float delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var mark = ref _marks[i];
            if (!mark.Active)
            {
                continue;
            }

            if (mark.Attacker >= current.Length || mark.Target >= current.Length)
            {
                Hide(ref mark);
                continue;
            }

            ref readonly var attacker = ref current[mark.Attacker];
            ref readonly var target = ref current[mark.Target];
            mark.Age += delta;
            if (!attacker.HasMarked(mark.Target) || target.IsVanished)
            {
                mark.Fade += delta / FadeSeconds;
                if (mark.Fade >= 1f)
                {
                    Hide(ref mark);
                    continue;
                }
            }

            var s = Mathf.Lerp(previous[mark.Target].S, target.S, alpha);
            var y = Mathf.Lerp(previous[mark.Target].Y, target.Y, alpha) + (specs[mark.Target].HurtboxHeight * 0.55f);
            var flight = Mathf.Clamp(mark.Age / FlightSeconds, 0f, 1f);
            var facing = target.S >= attacker.S ? 1 : -1;
            var from = attacker.S + (facing * 0.6f);
            var start = attacker.Y + MuzzleY;
            var frame = stage.SampleFrame(Mathf.Lerp(from, s, flight), target.DepthLane);
            mark.Root.Visible = true;
            mark.Root.Transform = new Transform3D(
                new Basis(frame.Tangent, Vector3.Up, frame.Lateral), frame.Position + (Vector3.Up * Mathf.Lerp(start, y, flight)));

            // X がラインの +s。矢は -Z 向きなので、飛ぶ向きへ回す。刺さった後は、矢先だけを体に埋める。
            var direction = new Vector3(s - from, y - start, 0f);
            direction = direction.LengthSquared() > 0.01f ? direction.Normalized() : Vector3.Right * facing;
            var fade = 1f - mark.Fade;
            var quiver = flight >= 1f ? Mathf.Sin(mark.Age * 70f) * 0.12f * Mathf.Exp(-(mark.Age - FlightSeconds) * 9f) : 0f;
            var back = -direction;
            var up = Vector3.Back.Cross(direction);
            mark.Body.Transform = new Transform3D(
                (new Basis(Vector3.Back, quiver) * new Basis(up.Cross(back), up, back)).ScaledLocal(Vector3.One * (1.7f * fade)),
                (back * 1.05f) + (Vector3.Back * FrontZ * 0.5f));
            mark.Trail.Visible = flight < 1f;
            mark.Trail.Transform = new Transform3D(
                new Basis(Vector3.Back, Mathf.Atan2(direction.Y, direction.X)).ScaledLocal(new Vector3(1.9f, 0.13f, 1f)), back * 1.4f);

            // 着いた瞬間に大きな照準が縮んで重なり、2撃目まで脈打ちながら回る。
            var locked = Mathf.Clamp((mark.Age - FlightSeconds) / 0.16f, 0f, 1f);
            mark.Sight.Visible = locked > 0f;
            var size = Mathf.Lerp(2.1f, 0.72f, 1f - Mathf.Pow(1f - locked, 3f)) * (1f + (0.06f * Mathf.Sin(mark.Age * 13f))) * (1f + (mark.Fade * 0.9f));
            mark.Sight.Transform = new Transform3D(new Basis(Vector3.Back, mark.Age * 2.4f).Scaled(Vector3.One * size), Vector3.Back * FrontZ);
            mark.Glow.AlbedoColor = (MarkColor * 1.4f) with { A = fade * (flight < 1f ? 1f : locked) };
        }
    }

    public void Clear()
    {
        for (var i = 0; i < Capacity; i++)
        {
            Hide(ref _marks[i]);
        }
    }

    private static void Hide(ref Mark mark)
    {
        mark.Active = false;
        mark.Root.Visible = false;
    }

    private struct Mark
    {
        public Node3D Root;
        public MeshInstance3D Body;
        public MeshInstance3D Trail;
        public Node3D Sight;
        public StandardMaterial3D Glow;
        public bool Active;
        public int Attacker;
        public int Target;
        public float Age;

        /// <summary>消え具合（0〜1）。</summary>
        public float Fade;
    }
}
