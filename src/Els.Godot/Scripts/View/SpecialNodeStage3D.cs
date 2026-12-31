using System;
using Els.Game.Character;
using Els.Game.Flow;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 休憩・イベント・ショップに進んだとき、2D UI を開かずにそのまま歩ける3Dダミーステージを構築する。
/// 中央にノード種別の仮モニュメントと看板を置き、右端の出口ゲートをくぐることで次のステージ（または分岐）へ進む。
/// 分岐開始時の事前生成（<see cref="BuildVisuals"/>）と、ゲート通過後の引き継ぎ（<see cref="AttachPrebuilt"/>）にも対応する。
/// </summary>
internal sealed partial class SpecialNodeStage3D : Node3D
{
    internal sealed class VisualHandle
    {
        public required Color Color { get; init; }
        public required Node3D Beacon { get; init; }
        public required Vector3 BeaconBasePos { get; init; }
        public required StandardMaterial3D AccentMaterial { get; init; }
        public required StandardMaterial3D CurtainMaterial { get; init; }
    }

    private Node3D? _visualRoot;
    private VisualHandle? _activeVisual;
    private CanvasLayer _bannerLayer = null!;
    private Label _bannerTitle = null!;
    private Label _bannerSub = null!;
    private float _time;

    public bool IsActive { get; private set; }
    public float ExitS { get; private set; }

    public override void _Ready()
    {
        BuildBanner();
    }

    /// <summary>現在のステージ範囲（<paramref name="map"/>）に沿ってダミー3Dステージの目印と出口ゲートを新規配置する。</summary>
    public void Show(Stage3D stage, in RunState run, LineMap map)
    {
        Clear();

        _visualRoot = new Node3D { Name = "SpecialStageVisuals" };
        AddChild(_visualRoot);
        var exitS = GetExitS(map);
        var handle = BuildVisuals(_visualRoot, run.Node, map, exitS, s => stage.SampleExtendedFrame(s));
        Activate(run, exitS, handle);
    }

    /// <summary>
    /// 分岐開始時にすでに事前生成されていたダミーモニュメント・出口ゲートをそのまま引き継ぎ、ポップインなしでアクティブ化する。
    /// </summary>
    public void AttachPrebuilt(in RunState run, LineMap map, VisualHandle handle)
    {
        Clear();
        Activate(run, GetExitS(map), handle);
    }

    public static float GetExitS(LineMap map) => MathF.Max(map.MinS + 5f, map.MaxS - 1.8f);

    /// <summary>任意の座標変換（<paramref name="sampleFrame"/>）上に、特殊ノードの中央モニュメント＋3D看板＋出口ゲートを構築する。</summary>
    public static VisualHandle BuildVisuals(
        Node3D parent, NodeKind node, LineMap map, float exitS, Func<float, LineFrame> sampleFrame)
    {
        var look = NodeLook.Get(node);
        var color = look.Color;

        var accentMat = new StandardMaterial3D
        {
            AlbedoColor = color with { A = 0.9f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 1.15f,
            Roughness = 0.25f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };

        var curtainMat = new StandardMaterial3D
        {
            AlbedoColor = color with { A = 0.30f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };

        var boardMat = new StandardMaterial3D
        {
            AlbedoColor = color.Darkened(0.8f) with { A = 0.94f },
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };

        var stoneMat = LowPolyShader.CreateMaterial(0.35f);

        var centerS = (map.MinS + map.MaxS) * 0.5f;
        var (beacon, beaconBasePos) = BuildLandmark(
            parent, sampleFrame(centerS), map.GroundY, node, look, stoneMat, boardMat, accentMat);
        BuildExitGate(parent, sampleFrame(exitS), map.GroundY, accentMat, curtainMat);

        return new VisualHandle
        {
            Color = color,
            Beacon = beacon,
            BeaconBasePos = beaconBasePos,
            AccentMaterial = accentMat,
            CurtainMaterial = curtainMat,
        };
    }

    public static void AnimateHandle(VisualHandle handle, float time, float delta)
    {
        var pulse = 0.5f + (0.5f * Mathf.Sin(time * 4.5f));
        if (GodotObject.IsInstanceValid(handle.Beacon))
        {
            handle.Beacon.Position = handle.BeaconBasePos + (Vector3.Up * (0.12f * Mathf.Sin(time * 2.8f)));
            handle.Beacon.RotateY(delta * 1.1f);
        }

        handle.AccentMaterial.EmissionEnergyMultiplier = 1.0f + (0.65f * pulse);
        handle.CurtainMaterial.AlbedoColor = handle.Color with { A = 0.24f + (0.14f * pulse) };
    }

    public void Render(float delta)
    {
        if (!IsActive)
        {
            return;
        }

        _time += delta;
        if (_activeVisual is not null)
        {
            AnimateHandle(_activeVisual, _time, delta);
        }
    }

    public void Clear()
    {
        IsActive = false;
        _activeVisual = null;
        if (_visualRoot is not null)
        {
            RemoveChild(_visualRoot);
            _visualRoot.QueueFree();
            _visualRoot = null;
        }

        if (_bannerLayer is not null)
        {
            _bannerLayer.Visible = false;
        }
    }

    private void Activate(in RunState run, float exitS, VisualHandle handle)
    {
        var look = NodeLook.Get(run.Node);
        _activeVisual = handle;
        _time = 0f;
        ExitS = exitS;
        IsActive = true;

        var effectHint = run.Node switch
        {
            NodeKind.Rest => $"右端のゲートを通過すると HP {RunRules.RestHealPercent}% 回復",
            NodeKind.Event => $"右端のゲートを通過すると 遺跡シャード +{RunRules.EventShards}",
            _ => "ダミーマップ（準備中） — 右端のゲートから先へ進む",
        };
        _bannerTitle.Text = $"STAGE {run.StageLabel}  {look.Name}【ダミー】";
        _bannerSub.Text = effectHint;
        _bannerLayer.Visible = true;
    }

    private static (Node3D Beacon, Vector3 BasePos) BuildLandmark(
        Node3D parent,
        LineFrame frame,
        float groundY,
        NodeKind node,
        NodeLook look,
        Material stoneMat,
        Material boardMat,
        StandardMaterial3D accentMat)
    {
        var root = new Node3D
        {
            Name = "DummyLandmark",
            Position = frame.Position + (frame.Lateral * -1.85f) + (Vector3.Up * groundY),
            Basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral),
        };
        parent.AddChild(root);

        var pedestal = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.4f, 0.45f, 1.4f) },
            MaterialOverride = stoneMat,
            Position = new Vector3(0f, 0.225f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(pedestal);

        var beaconMesh = node switch
        {
            NodeKind.Rest => (Mesh)new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.42f, Height = 1.05f, RadialSegments = 6 },
            NodeKind.Shop => new BoxMesh { Size = new Vector3(0.75f, 0.75f, 0.75f) },
            _ => new PrismMesh { Size = new Vector3(0.85f, 1.15f, 0.85f) },
        };
        var beaconBasePos = new Vector3(0f, 1.18f, 0f);
        var beacon = new MeshInstance3D
        {
            Name = "Beacon",
            Mesh = beaconMesh,
            MaterialOverride = accentMat,
            Position = beaconBasePos,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        root.AddChild(beacon);

        var signRoot = new Node3D { Position = new Vector3(0f, 2.55f, 0f) };
        root.AddChild(signRoot);

        var border = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.44f, 1.18f, 0.06f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0f, 0f, -0.03f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        signRoot.AddChild(border);

        var board = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.30f, 1.04f, 0.07f) },
            MaterialOverride = boardMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        signRoot.AddChild(board);

        signRoot.AddChild(CreateLabel3D($"{look.Tag}  [DUMMY]", 30, look.Color.Lightened(0.35f), new Vector3(0f, 0.30f, 0.045f)));
        signRoot.AddChild(CreateLabel3D(look.Name, 46, Colors.White, new Vector3(0f, 0.0f, 0.045f)));
        signRoot.AddChild(CreateLabel3D(look.Effect, 26, new Color("dfe7f2"), new Vector3(0f, -0.30f, 0.045f)));

        return (beacon, beaconBasePos);
    }

    private static void BuildExitGate(
        Node3D parent, LineFrame frame, float groundY, StandardMaterial3D accentMat, StandardMaterial3D curtainMat)
    {
        var gateRoot = new Node3D
        {
            Name = "SpecialExitGate",
            Position = frame.Position + (Vector3.Up * groundY),
            Basis = new Basis(frame.Tangent, Vector3.Up, frame.Lateral),
        };
        parent.AddChild(gateRoot);

        const float gateHeight = 2.65f;
        const float halfDepth = 1.2f;

        foreach (var z in (ReadOnlySpan<float>)[-halfDepth, halfDepth])
        {
            var pillar = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.22f, gateHeight, 0.22f) },
                MaterialOverride = accentMat,
                Position = new Vector3(0f, gateHeight * 0.5f, z),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            gateRoot.AddChild(pillar);
        }

        var beam = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.26f, 0.22f, (halfDepth * 2f) + 0.3f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0f, gateHeight, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        gateRoot.AddChild(beam);

        var curtain = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.08f, gateHeight - 0.1f, halfDepth * 1.92f) },
            MaterialOverride = curtainMat,
            Position = new Vector3(0f, gateHeight * 0.5f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        gateRoot.AddChild(curtain);

        gateRoot.AddChild(CreateLabel3D("NEXT »", 54, Colors.White, new Vector3(0f, gateHeight + 0.45f, 0f)));
    }

    private static Label3D CreateLabel3D(string text, int fontSize, Color color, Vector3 pos) => new()
    {
        Text = text,
        FontSize = fontSize,
        OutlineSize = 10,
        OutlineModulate = new Color(0f, 0f, 0f, 0.9f),
        Modulate = color,
        PixelSize = 0.0055f,
        Shaded = false,
        DoubleSided = true,
        Position = pos,
    };

    private void BuildBanner()
    {
        _bannerLayer = new CanvasLayer { Name = "SpecialStageBanner", Layer = 12, Visible = false };
        AddChild(_bannerLayer);

        var style = MenuUi.CreateStyle(new Color(0.05f, 0.07f, 0.12f, 0.82f), MenuUi.Gold with { A = 0.85f }, 2, 10);
        style.ContentMarginLeft = 20f;
        style.ContentMarginRight = 20f;
        style.ContentMarginTop = 8f;
        style.ContentMarginBottom = 8f;

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        _bannerLayer.AddChild(panel);
        panel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.OffsetTop = 52f;

        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 2);
        panel.AddChild(rows);

        _bannerTitle = MenuUi.AddLabel(rows, "", 22, MenuUi.Gold, 6);
        _bannerTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _bannerSub = MenuUi.AddLabel(rows, "", 14, Colors.White, 4);
        _bannerSub.HorizontalAlignment = HorizontalAlignment.Center;
    }
}