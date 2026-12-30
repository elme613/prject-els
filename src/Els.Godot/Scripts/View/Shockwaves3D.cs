using Godot;

namespace Els.Game.View;

/// <summary>スキルが炸裂した足元から広がる光の輪と、立ち上る閃光。使い回すので、ノードは増えない。</summary>
public partial class Shockwaves3D : Node3D
{
    private const int Capacity = 4;
    private const float Duration = 0.42f;
    private const int Segments = 48;

    private readonly Wave[] _waves = new Wave[Capacity];
    private int _next;

    public override void _Ready()
    {
        var ring = CreateRingMesh();
        for (var i = 0; i < Capacity; i++)
        {
            var material = ViewParts.CreateGlowMaterial();
            var root = new Node3D { Name = $"Wave{i}", Visible = false };
            AddChild(root);
            var floor = ViewParts.AddMesh(root, "Floor", ring, material, Vector3.Up * 0.06f);
            var wall = ViewParts.AddMesh(root, "Wall", ring, material, Vector3.Up * 0.5f);
            floor.CastShadow = wall.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _waves[i] = new Wave(root, floor, wall, material);
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var wave = ref _waves[i];
            if (wave.Root.Visible)
            {
                wave.Age += (float)delta;
                Apply(wave);
            }
        }
    }

    public void Spawn(Stage3D stage, float s, float y, float radius, Color color)
    {
        ref var wave = ref _waves[_next];
        var frame = stage.SampleFrame(s);
        wave.Root.Transform = new Transform3D(
            new Basis(frame.Tangent, Vector3.Up, frame.Lateral), frame.Position + (Vector3.Up * y));
        wave.Radius = radius;
        wave.Color = color;
        wave.Age = 0f;
        wave.Root.Visible = true;
        Apply(wave);
        _next = (_next + 1) % Capacity;
    }

    public void Clear()
    {
        foreach (var wave in _waves)
        {
            wave.Root.Visible = false;
        }
    }

    private static void Apply(in Wave wave)
    {
        var t = wave.Age / Duration;
        if (t >= 1f)
        {
            wave.Root.Visible = false;
            return;
        }

        var size = wave.Radius * (0.15f + (0.85f * (1f - Mathf.Pow(1f - t, 3f))));
        wave.Material.AlbedoColor = wave.Color with { A = (1f - t) * (1f - t) };
        wave.Floor.Scale = new Vector3(size, 1f, size);

        // カメラへ正対する輪は一回り小さくし、床の輪と合わせて球状に弾けたように見せる。
        wave.Wall.Basis = new Basis(Vector3.Right, Mathf.Pi * 0.5f).ScaledLocal(Vector3.One * (size * 0.62f));
    }

    /// <summary>XZ平面の半径1の輪。外周ほど濃く、内側で透明になる。</summary>
    private static ArrayMesh CreateRingMesh()
    {
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (var i = 0; i <= Segments; i++)
        {
            var angle = Mathf.Tau * i / Segments;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            tool.SetColor(Colors.White);
            tool.AddVertex(direction);
            tool.SetColor(new Color(1f, 1f, 1f, 0f));
            tool.AddVertex(direction * 0.55f);
        }

        return tool.Commit();
    }

    private struct Wave(Node3D root, MeshInstance3D floor, MeshInstance3D wall, StandardMaterial3D material)
    {
        public readonly Node3D Root = root;
        public readonly MeshInstance3D Floor = floor;
        public readonly MeshInstance3D Wall = wall;
        public readonly StandardMaterial3D Material = material;
        public float Age;
        public float Radius;
        public Color Color;
    }
}
