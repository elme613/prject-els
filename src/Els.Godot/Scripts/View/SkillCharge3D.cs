using Godot;

namespace Els.Game.View;

/// <summary>スキルの溜め。体の中心へ光の輪と粒が吸い込まれ、足元の輪が脈打つ。溜まるほど速く、明るくなる。</summary>
public partial class SkillCharge3D : Node3D
{
    private const int RingCount = 3;
    private const int MoteCount = 18;
    private const float CenterY = 0.8f;
    private const float RingRadius = 1.9f;
    private const float MoteRadius = 2.3f;

    /// <summary>暗転の幕を通しても光って見えるよう、色を明るくする倍率。</summary>
    private const float Brightness = 1.7f;

    private readonly StandardMaterial3D _material = ViewParts.CreateGlowMaterial();
    private readonly MeshInstance3D[] _rings = new MeshInstance3D[RingCount];
    private readonly MeshInstance3D[] _motes = new MeshInstance3D[MoteCount];
    private MeshInstance3D _floor = null!;
    private MeshInstance3D _core = null!;
    private float _strength;
    private float _cycle;

    public override void _Ready()
    {
        // 親は +s 向きが -Z なので、X を +s、Z をカメラ側に揃える。
        Basis = new Basis(Vector3.Up, Mathf.Pi * 0.5f);
        var ring = GlowMeshes.CreateRing(0.86f);
        var streak = GlowMeshes.CreateStreak();
        for (var i = 0; i < RingCount; i++)
        {
            _rings[i] = Add($"Ring{i}", ring);
        }

        for (var i = 0; i < MoteCount; i++)
        {
            _motes[i] = Add($"Mote{i}", streak);
        }

        _floor = Add("Floor", ring);
        _core = Add("Core", GlowMeshes.CreateDisc());
        Visible = false;
    }

    public void Clear()
    {
        _strength = 0f;
        Visible = false;
    }

    /// <param name="charge">溜めの進み具合（0〜1）。0 なら溜めていないので、すぐに消える。</param>
    public void Render(Color color, float charge, float delta)
    {
        var target = charge > 0f ? 0.45f + (0.55f * charge) : 0f;
        _strength = Mathf.Lerp(_strength, target, ViewParts.Damp(charge > 0f ? 16f : 24f, delta));
        Visible = _strength > 0.02f;
        if (!Visible)
        {
            return;
        }

        _cycle = Mathf.PosMod(_cycle + (delta * (1.6f + (2f * charge))), 1f);
        if (charge > 0f)
        {
            _material.AlbedoColor = new Color(color.R * Brightness, color.G * Brightness, color.B * Brightness);
        }

        var center = new Vector3(0f, CenterY, 0.35f);
        for (var i = 0; i < RingCount; i++)
        {
            // 外側から中心へ縮みながら濃くなり、中心で消える。
            var t = Mathf.PosMod(_cycle + ((float)i / RingCount), 1f);
            Place(_rings[i], center, new Basis(Vector3.Right, Mathf.Pi * 0.5f), Vector3.One * (RingRadius * (1f - t)), Mathf.Sin(t * Mathf.Pi) * 0.9f);
        }

        for (var i = 0; i < MoteCount; i++)
        {
            var t = Mathf.PosMod(_cycle + (i * 0.618034f), 1f);
            var angle = Mathf.Tau * i / MoteCount;
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var distance = MoteRadius * (1f - (t * t));
            Place(_motes[i], center + (direction * distance), new Basis(Vector3.Back, angle), new Vector3(0.35f + (0.4f * t), 0.06f, 1f), Mathf.Sin(t * Mathf.Pi));
        }

        var pulse = 0.5f + (0.5f * Mathf.Sin(_cycle * Mathf.Tau * 2f));
        Place(_floor, Vector3.Up * 0.05f, Basis.Identity, Vector3.One * (1.2f + (0.25f * pulse)), 0.9f);
        Place(_core, center, Basis.Identity, Vector3.One * (0.28f + (0.3f * charge) + (0.05f * pulse)), 0.08f + (0.12f * charge));
    }

    private void Place(MeshInstance3D node, Vector3 position, Basis rotation, Vector3 scale, float alpha)
    {
        node.Transform = new Transform3D(rotation.ScaledLocal(scale.Max(Vector3.One * 0.001f)), position);
        node.Transparency = 1f - Mathf.Clamp(alpha * _strength, 0f, 1f);
    }

    private MeshInstance3D Add(string name, Mesh mesh)
    {
        var node = ViewParts.AddMesh(this, name, mesh, _material, Vector3.Zero);
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        return node;
    }
}
