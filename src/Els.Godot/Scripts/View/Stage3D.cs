using System.Collections.Generic;
using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>ライン上の1点における3Dの基準座標系。</summary>
/// <param name="Position">y=0 のときの3D位置。</param>
/// <param name="Tangent">s が増える向き（画面右）。</param>
/// <param name="Lateral">ラインに垂直で水平な、カメラ側の向き（画面手前）。</param>
public readonly record struct LineFrame(Vector3 Position, Vector3 Tangent, Vector3 Lateral);

/// <summary>
/// 論理ライン(s, y)と3D空間の対応付け。<see cref="Path3D"/> の弧長をそのまま s として使い、
/// 同じ足場定義から <see cref="LineMap"/> と見た目のメッシュの両方を作る。
/// </summary>
[Tool]
[GlobalClass]
public partial class Stage3D : Node3D
{
    private const float MeshStep = 0.5f;
    private const float TangentSampleDistance = 0.05f;

    private Path3D? _path;
    private Vector3[] _oneWayPlatforms =
    [
        // 左: 2段の階段
        new(8f, 14f, 2.3f),
        new(12f, 18f, 4.6f),
        // 中央: 飛び石
        new(24f, 27f, 2.3f),
        new(29.5f, 32.5f, 4.6f),
        new(35f, 38f, 2.3f),
        // 右: 重なった2段
        new(44f, 54f, 2.3f),
        new(46f, 52f, 4.6f),
    ];

    private Node3D? _generated;
    private bool _rebuildQueued;

    /// <summary>ラインの形。Curve が空なら既定のS字カーブを自動生成する。</summary>
    [Export]
    public Path3D? Path
    {
        get => _path;
        set
        {
            _path = value;
            QueueRebuild();
        }
    }

    /// <summary>すり抜け足場。1要素 = (開始s, 終了s, 高さy)。</summary>
    [Export]
    public Vector3[] OneWayPlatforms
    {
        get => _oneWayPlatforms;
        set
        {
            _oneWayPlatforms = value;
            QueueRebuild();
        }
    }

    /// <summary>移動できる範囲を、地面の両端からどれだけ内側にするか。</summary>
    [Export] public float EdgeMargin { get; set; } = 1f;

    [Export] public float LaneHalfWidth { get; set; } = 1.6f;

    public LineMap Map { get; private set; } = new(0f, 1f, 0f);

    public float Length { get; private set; }

    public override void _Ready()
    {
        Rebuild();
        if (Engine.IsEditorHint() && _path is not null)
        {
            _path.CurveChanged += QueueRebuild;
        }
    }

    public LineFrame SampleFrame(float s)
    {
        var curve = _path!.Curve;
        s = Mathf.Clamp(s, 0f, Length);
        var from = curve.SampleBaked(Mathf.Max(s - TangentSampleDistance, 0f), cubic: true);
        var to = curve.SampleBaked(Mathf.Min(s + TangentSampleDistance, Length), cubic: true);

        var toStage = _path.Transform;
        var tangent = (toStage.Basis * (to - from)).Slide(Vector3.Up).Normalized();
        return new LineFrame(toStage * curve.SampleBaked(s, cubic: true), tangent, tangent.Cross(Vector3.Up));
    }

    /// <summary>
    /// 論理座標をこのノード基準の3D姿勢に変換する。Godotの慣例どおり -Z が前（facingの向き）、+Y が上。
    /// facing=+1 のとき +X がカメラ側になる。
    /// </summary>
    public Transform3D SampleTransform(float s, float y, int facing)
    {
        var frame = SampleFrame(s);
        var forward = facing < 0 ? -frame.Tangent : frame.Tangent;
        var basis = new Basis(forward.Cross(Vector3.Up), Vector3.Up, -forward);
        return new Transform3D(basis, frame.Position + (Vector3.Up * y));
    }

    private static Curve3D CreateDefaultCurve()
    {
        // 全長約60m・振幅4mのS字。最小曲率半径は約20mで、カメラ距離(約12m)より十分大きい。
        const float quarter = 14.25f;
        const float amplitude = 4f;
        const float handle = quarter / 3f;
        var slope = new Vector3(handle, 0f, amplitude * Mathf.Pi / (2f * quarter) * handle);
        var descend = slope with { Z = -slope.Z };
        var flat = new Vector3(handle, 0f, 0f);

        var curve = new Curve3D { BakeInterval = 0.1f };
        curve.AddPoint(new Vector3(-2f * quarter, 0f, 0f), -descend, descend);
        curve.AddPoint(new Vector3(-quarter, 0f, -amplitude), -flat, flat);
        curve.AddPoint(Vector3.Zero, -slope, slope);
        curve.AddPoint(new Vector3(quarter, 0f, amplitude), -flat, flat);
        curve.AddPoint(new Vector3(2f * quarter, 0f, 0f), -descend, descend);
        return curve;
    }

    private void QueueRebuild()
    {
        if (!IsNodeReady() || _rebuildQueued)
        {
            return;
        }

        _rebuildQueued = true;
        Callable.From(Rebuild).CallDeferred();
    }

    private void Rebuild()
    {
        _rebuildQueued = false;
        if (_path is null)
        {
            _path = new Path3D { Name = "Path3D" };
            AddChild(_path);
        }

        if (_path.Curve is null || _path.Curve.PointCount < 2)
        {
            _path.Curve = CreateDefaultCurve();
        }

        Length = _path.Curve.GetBakedLength();
        Map = new LineMap(
            EdgeMargin,
            Length - EdgeMargin,
            0f,
            _oneWayPlatforms.Select(p => new PlatformDef(p.X, p.Y, p.Z)));

        _generated?.QueueFree();
        _generated = new Node3D { Name = "Generated" };
        AddChild(_generated, forceReadableName: false, InternalMode.Back);
        BuildVisuals(_generated);
    }

    private void BuildVisuals(Node3D root)
    {
        var ground = CreateMaterial(new Color("4b5a6b"));
        var platform = CreateMaterial(new Color("d59b4a"));
        var pillar = CreateMaterial(new Color("6d7f99"));
        var line = CreateMaterial(new Color("a9bccf"));
        var majorLine = CreateMaterial(new Color("ffe27a"));

        AddStrip(root, "Ground", 0f, Length, Map.GroundY, 0.6f, -LaneHalfWidth * 2f, LaneHalfWidth, ground);

        foreach (var p in Map.Platforms)
        {
            AddStrip(root, "Platform", p.SStart, p.SEnd, p.Y, 0.18f, -LaneHalfWidth * 0.7f, LaneHalfWidth * 0.7f, platform);
        }

        for (var s = 0f; s <= Length; s += 5f)
        {
            var isMajor = Mathf.PosMod(s, 10f) < 0.01f;
            var start = Mathf.Max(s - 0.04f, 0f);
            AddStrip(
                root,
                "DistanceLine",
                start,
                Mathf.Min(start + 0.08f, Length),
                Map.GroundY + 0.012f,
                0.01f,
                -LaneHalfWidth,
                LaneHalfWidth,
                isMajor ? majorLine : line);

            AddDistanceLabel(root, s);
        }

        for (var s = 2.5f; s < Length; s += 6f)
        {
            var frame = SampleFrame(s);
            const float height = 7f;
            root.AddChild(new MeshInstance3D
            {
                Name = "Pillar",
                Mesh = new BoxMesh { Size = new Vector3(0.9f, height, 0.9f), Material = pillar },
                Transform = new Transform3D(
                    new Basis(frame.Tangent, Vector3.Up, frame.Lateral),
                    frame.Position - (frame.Lateral * 5.5f) + (Vector3.Up * ((height * 0.5f) - 0.6f))),
            });
        }
    }

    private void AddDistanceLabel(Node3D root, float s)
    {
        var frame = SampleFrame(s);
        root.AddChild(new Label3D
        {
            Name = "DistanceLabel",
            Text = $"{s:0}m",
            FontSize = 64,
            OutlineSize = 16,
            PixelSize = 0.008f,
            Transform = new Transform3D(
                new Basis(frame.Tangent, Vector3.Up, frame.Lateral),
                frame.Position + (frame.Lateral * (LaneHalfWidth + 0.02f)) + (Vector3.Up * -0.3f)),
        });
    }

    /// <summary>ラインに沿って曲がる直方体を作る。上面は厳密に topY、両端は厳密に sStart / sEnd になる。</summary>
    private void AddStrip(
        Node3D root,
        string name,
        float sStart,
        float sEnd,
        float topY,
        float thickness,
        float lateralFar,
        float lateralNear,
        Material material)
    {
        var segments = Mathf.Max(1, Mathf.CeilToInt((sEnd - sStart) / MeshStep));
        var sections = new List<(Vector3 FarTop, Vector3 NearTop, Vector3 FarBottom, Vector3 NearBottom)>();
        for (var i = 0; i <= segments; i++)
        {
            var frame = SampleFrame(Mathf.Lerp(sStart, sEnd, (float)i / segments));
            var far = frame.Position + (frame.Lateral * lateralFar);
            var near = frame.Position + (frame.Lateral * lateralNear);
            var top = Vector3.Up * topY;
            var bottom = Vector3.Up * (topY - thickness);
            sections.Add((far + top, near + top, far + bottom, near + bottom));
        }

        using var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i < segments; i++)
        {
            var a = sections[i];
            var b = sections[i + 1];
            AddQuad(tool, a.FarTop, b.FarTop, b.NearTop, a.NearTop);
            AddQuad(tool, a.NearTop, b.NearTop, b.NearBottom, a.NearBottom);
            AddQuad(tool, a.NearBottom, b.NearBottom, b.FarBottom, a.FarBottom);
            AddQuad(tool, a.FarBottom, b.FarBottom, b.FarTop, a.FarTop);
        }

        var first = sections[0];
        var last = sections[^1];
        AddQuad(tool, first.FarTop, first.NearTop, first.NearBottom, first.FarBottom);
        AddQuad(tool, last.NearTop, last.FarTop, last.FarBottom, last.NearBottom);

        root.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = tool.Commit(),
            MaterialOverride = material,
        });
    }

    /// <summary>表から見て時計回り（Godotの表面）に並んだ4点から四角形を追加する。</summary>
    private static void AddQuad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        tool.SetNormal((c - a).Cross(b - a).Normalized());
        tool.AddVertex(a);
        tool.AddVertex(b);
        tool.AddVertex(c);
        tool.AddVertex(a);
        tool.AddVertex(c);
        tool.AddVertex(d);
    }

    private static StandardMaterial3D CreateMaterial(Color color) => new()
    {
        AlbedoColor = color,
        Roughness = 0.85f,
    };
}
