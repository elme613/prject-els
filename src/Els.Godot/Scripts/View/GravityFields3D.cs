using System;
using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 進化スキルが作る重力場の表示。床に引き寄せの届く範囲の輪を敷き、縮み続ける輪と、中心の黒い球へ吸い込まれる光の筋で、引き寄せる向きを見せる。
/// 部品はファイターごとに1組で、初めて重力場を作ったときに組み立てて使い回す。
/// </summary>
public partial class GravityFields3D : Node3D
{
    private const int RingCount = 4;
    private const int StreakCount = 18;

    /// <summary>中心の球の高さと、床から輪を浮かせる高さ(m)。</summary>
    private const float CoreY = 1.25f;
    private const float FloorY = 0.08f;

    /// <summary>光の筋が吸い込まれ始める距離の、半径に対する割合。カメラに収まる範囲へ寄せる。</summary>
    private const float StreakReach = 0.62f;

    /// <summary>現れる速さと、解けて中心へ潰れる速さ（1秒あたり）。</summary>
    private const float OpenRate = 7f;
    private const float CollapseRate = 9f;

    private readonly List<Field> _fields = [];
    private Mesh _ring = null!;
    private Mesh _rim = null!;
    private Mesh _disc = null!;
    private Mesh _streak = null!;
    private Mesh _sphere = null!;

    public override void _Ready()
    {
        _ring = GlowMeshes.CreateRing(0.8f);
        _rim = GlowMeshes.CreateRing(0.955f);
        _disc = GlowMeshes.CreateDisc();
        _streak = GlowMeshes.CreateStreak();
        _sphere = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 32, Rings = 16 };
    }

    /// <param name="fighters">重力場を作れるファイター（プレイヤー）の今の状態。</param>
    /// <param name="specs"><paramref name="fighters"/> と同じ並びの性能。</param>
    public void Render(ReadOnlySpan<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, Stage3D stage, float delta)
    {
        for (var i = 0; i < Math.Max(fighters.Length, _fields.Count); i++)
        {
            var def = i < fighters.Length && fighters[i] is { GravityFieldTicks: > 0, ActiveMove: not MoveId.None }
                ? specs[i].Moves[fighters[i].ActiveMove].GravityField
                : null;
            if (def is { } open)
            {
                while (_fields.Count <= i)
                {
                    _fields.Add(CreateField(_fields.Count));
                }

                ref readonly var caster = ref fighters[i];
                var field = _fields[i];
                field.Radius = open.Radius;
                field.Color = SwingPose.Get(specs[i].Moves[caster.ActiveMove]).Color;
                var frame = stage.SampleFrame(caster.GravityFieldS, caster.DepthLane);
                var tangent = frame.Tangent + (Vector3.Up * stage.GetSurfaceSlope(caster.GravityFieldS, caster.GravityFieldY));
                field.Root.Transform = new Transform3D(new Basis(tangent, Vector3.Up, frame.Lateral), frame.Position + (Vector3.Up * caster.GravityFieldY));
            }

            if (i < _fields.Count)
            {
                Animate(_fields[i], def is not null, delta);
            }
        }
    }

    public void Clear()
    {
        foreach (var field in _fields)
        {
            field.Power = 0f;
            field.Root.Visible = false;
        }
    }

    private static void Animate(Field field, bool open, float delta)
    {
        field.Power = Mathf.MoveToward(field.Power, open ? 1f : 0f, delta * (open ? OpenRate : CollapseRate));
        field.Root.Visible = field.Power > 0.01f;
        if (!field.Root.Visible)
        {
            return;
        }

        field.Age += delta;
        var (power, age, radius) = (field.Power, field.Age, field.Radius);
        var bright = field.Color.Lerp(Colors.White, 0.35f);

        // 範囲の縁。この輪の内側が引き寄せられる。
        Paint(field.Rim, bright, power * (0.75f + (0.15f * Mathf.Sin(age * 14f))));
        field.Rim.Node.Scale = Vector3.One * (radius * power);
        for (var i = 0; i < RingCount; i++)
        {
            var phase = Mathf.PosMod((age * 0.95f) + (i / (float)RingCount), 1f);
            Paint(field.Rings[i], field.Color, power * Mathf.Sin(phase * Mathf.Pi) * 0.9f);
            field.Rings[i].Node.Scale = Vector3.One * Mathf.Max(radius * (1f - (phase * phase)), 0.05f);
        }

        // 光の筋は渦を巻きながら、中心へ近いほど速く細長く吸い込まれる。
        for (var i = 0; i < StreakCount; i++)
        {
            var seed = Mathf.PosMod(i * 0.618034f, 1f);
            var phase = Mathf.PosMod((age * 1.5f) + seed, 1f);
            var distance = radius * StreakReach * (1f - (phase * phase));
            var angle = (Mathf.Tau * i / StreakCount) + (phase * 1.1f);
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.55f, 0f);
            var node = field.Streaks[i].Node;
            Paint(field.Streaks[i], i % 3 == 0 ? Colors.White : bright, power * Mathf.Sin(phase * Mathf.Pi) * 0.8f);
            node.Transform = new Transform3D(
                new Basis(Vector3.Back, Mathf.Atan2(direction.Y, direction.X)).ScaledLocal(new Vector3(0.35f + (phase * 0.75f), 0.05f, 1f)),
                new Vector3(0f, CoreY, 0.35f) + (direction * distance));
        }

        var pulse = 1f + (0.07f * Mathf.Sin(age * 22f));
        var core = power * (0.42f + (radius * 0.022f));
        field.Core.Scale = Vector3.One * Mathf.Max(core * pulse, 0.01f);
        Paint(field.Halo, field.Color, power * 0.95f);
        field.Halo.Node.Scale = Vector3.One * Mathf.Max(core * 3.4f * pulse, 0.01f);
        Paint(field.Accretion, bright, power);
        field.Accretion.Node.Transform = new Transform3D(
            (new Basis(Vector3.Right, 0.42f) * new Basis(Vector3.Up, age * 5f)).Scaled(Vector3.One * Mathf.Max(core * 2.5f, 0.01f)), Vector3.Up * CoreY);
    }

    private static void Paint(in Part part, Color color, float alpha) =>
        part.Material.AlbedoColor = (color * 1.25f) with { A = Mathf.Clamp(alpha, 0f, 1f) };

    private Field CreateField(int index)
    {
        var root = new Node3D { Name = $"GravityField{index}", Visible = false };
        AddChild(root);
        var floor = Vector3.Up * FloorY;
        var field = new Field
        {
            Root = root,
            Rim = AddPart(root, "Rim", _rim, floor),
            Rings = Array.ConvertAll(new int[RingCount], _ => AddPart(root, "Ring", _ring, floor)),
            Streaks = Array.ConvertAll(new int[StreakCount], _ => AddPart(root, "Streak", _streak, Vector3.Zero)),
            Halo = AddPart(root, "Halo", _disc, new Vector3(0f, CoreY, -0.3f)),
            Accretion = AddPart(root, "Accretion", _ring, Vector3.Up * CoreY),
            Core = ViewParts.AddMesh(
                root, "Core", _sphere,
                new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.005f, 0.05f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
                Vector3.Up * CoreY),
        };
        field.Core.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return field;
    }

    private static Part AddPart(Node3D root, string name, Mesh mesh, Vector3 position)
    {
        var material = ViewParts.CreateGlowMaterial();
        var node = ViewParts.AddMesh(root, name, mesh, material, position);
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return new Part(node, material);
    }

    private readonly record struct Part(MeshInstance3D Node, StandardMaterial3D Material);

    private sealed class Field
    {
        public required Node3D Root { get; init; }
        public required Part Rim { get; init; }
        public required Part[] Rings { get; init; }
        public required Part[] Streaks { get; init; }
        public required Part Halo { get; init; }
        public required Part Accretion { get; init; }
        public required MeshInstance3D Core { get; init; }
        public float Radius { get; set; }
        public Color Color { get; set; }

        /// <summary>開いている度合い（0〜1）。0 なら見えない。</summary>
        public float Power { get; set; }
        public float Age { get; set; }
    }
}
