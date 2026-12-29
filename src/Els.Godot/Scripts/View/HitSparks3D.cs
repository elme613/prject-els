using Godot;

namespace Els.Game.View;

/// <summary>ヒット位置で弾ける十字星のフラッシュ。使い回すので、連続ヒットでもノードは増えない。</summary>
public partial class HitSparks3D : Node3D
{
    private const int Capacity = 12;
    private const float Duration = 0.18f;

    private readonly Spark[] _sparks = new Spark[Capacity];
    private int _next;

    public override void _Ready()
    {
        var star = CreateStarMesh();
        for (var i = 0; i < Capacity; i++)
        {
            // 半透明度を個別に動かすため、マテリアルはスパークごとに持つ。
            var material = ViewParts.CreateGlowMaterial();
            material.NoDepthTest = true;
            var root = new Node3D { Name = $"Spark{i}", Visible = false };
            AddChild(root);
            var cross = ViewParts.AddMesh(root, "Cross", star, material, Vector3.Zero);
            var side = ViewParts.AddMesh(root, "SideCross", star, material, Vector3.Zero);
            cross.CastShadow = side.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _sparks[i] = new Spark(root, cross, side, material) { Age = Duration };
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var spark = ref _sparks[i];
            if (!spark.Root.Visible)
            {
                continue;
            }

            spark.Age += (float)delta;
            Apply(spark);
        }
    }

    /// <param name="hitstopTicks">当たりの重さ。大きいほど大きく光る。</param>
    public void Spawn(Stage3D stage, float s, float y, int hitstopTicks)
    {
        ref var spark = ref _sparks[_next];
        var frame = stage.SampleFrame(s);
        var basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral);
        spark.Root.Transform = new Transform3D(basis, frame.Position + (Vector3.Up * y) + (frame.Lateral * 0.35f));
        spark.Size = 0.55f + (hitstopTicks * 0.09f);
        spark.Color = new Color("fff0a0").Lerp(new Color("ff8a3c"), Mathf.Clamp((hitstopTicks - 3) / 5f, 0f, 1f));

        // 同じ位置に続けて出ても形が変わって見えるよう、1発ごとに傾きを変える。
        spark.Roll = 0.25f + (_next * 0.9f);
        spark.Age = 0f;
        spark.Root.Visible = true;
        Apply(spark);
        _next = (_next + 1) % Capacity;
    }

    public void Clear()
    {
        foreach (var spark in _sparks)
        {
            spark.Root.Visible = false;
        }
    }

    private static void Apply(in Spark spark)
    {
        var t = spark.Age / Duration;
        if (t >= 1f)
        {
            spark.Root.Visible = false;
            return;
        }

        // 一気に開いてから、細くなって消える。
        var size = spark.Size * (0.5f + (0.8f * (1f - Mathf.Pow(1f - t, 3f))));
        spark.Material.AlbedoColor = spark.Color with { A = 1f - (t * t) };
        spark.Cross.Transform = new Transform3D(
            new Basis(Vector3.Back, spark.Roll + (t * 0.5f)).ScaledLocal(new Vector3(size, size, size)), Vector3.Zero);
        spark.Side.Transform = new Transform3D(
            (new Basis(Vector3.Up, 0.9f) * new Basis(Vector3.Back, spark.Roll + 0.8f - (t * 0.7f)))
                .ScaledLocal(Vector3.One * (size * 0.75f)),
            Vector3.Zero);
    }

    /// <summary>長短のとげが交互に並ぶ星。中心ほど白く、先端で透明になる。</summary>
    private static ArrayMesh CreateStarMesh()
    {
        const int spikes = 8;
        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < spikes; i++)
        {
            var angle = Mathf.Tau * i / spikes;
            var length = i % 2 == 0 ? 1f : 0.5f;
            AddVertex(0f, 0f, 1f);
            AddVertex(angle - (Mathf.Pi / spikes), 0.16f, 0.9f);
            AddVertex(angle, length, 0f);
            AddVertex(0f, 0f, 1f);
            AddVertex(angle, length, 0f);
            AddVertex(angle + (Mathf.Pi / spikes), 0.16f, 0.9f);
        }

        return tool.Commit();

        void AddVertex(float angle, float radius, float alpha)
        {
            tool.SetColor(new Color(1f, 1f, 1f, alpha));
            tool.AddVertex(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius);
        }
    }

    private struct Spark(Node3D root, MeshInstance3D cross, MeshInstance3D side, StandardMaterial3D material)
    {
        public readonly Node3D Root = root;
        public readonly MeshInstance3D Cross = cross;
        public readonly MeshInstance3D Side = side;
        public readonly StandardMaterial3D Material = material;
        public float Age;
        public float Size;
        public float Roll;
        public Color Color;
    }
}
