using System;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 仮キャラの描画。Simの前回・現在状態を補間して表示するだけで、ゲームロジックには影響しない。
/// </summary>
[GlobalClass]
public partial class FighterView3D : Node3D
{
    private const float TurnSharpness = 28f;
    private const float PoseSharpness = 20f;
    private const float SquashRecoverySharpness = 14f;

    /// <summary>反転三角飛びの宙返り1周にかける秒数。</summary>
    private const float FlipDuration = 0.28f;

    /// <summary>宙返りの回転中心の高さ（体の中心）。</summary>
    private const float FlipPivotY = 0.6f;

    /// <summary>真横では顔が隠れるため、常にこの角度だけカメラ側へ向ける。</summary>
    private const float TowardCameraDegrees = 28f;

    private const float HeadRadius = 0.285f;
    private const float HandX = 0.25f;
    private const float HandY = 0.36f;
    private const float FootX = 0.1f;
    private const float FootY = 0.065f;
    private const float RunSwing = 0.17f;
    private const float RunFootLift = 0.09f;

    private static readonly Color BodyColor = new("3f7fe0");
    private static readonly Color FastFallColor = new("ff5a3c");

    private readonly StandardMaterial3D _bodyMaterial = new() { AlbedoColor = BodyColor, Roughness = 0.5f };

    private Node3D _pose = null!;
    private Node3D _head = null!;
    private MeshInstance3D _leftHand = null!;
    private MeshInstance3D _rightHand = null!;
    private MeshInstance3D _leftFoot = null!;
    private MeshInstance3D _rightFoot = null!;
    private MeshInstance3D _shadow = null!;
    private StandardMaterial3D _shadowMaterial = null!;
    private MeshInstance3D _hurtbox = null!;
    private BoxMesh _hurtboxMesh = null!;

    private float _yaw;
    private float _lean;
    private float _stretch = 1f;
    private float _impact;
    private float _heat;
    private float _runPhase;
    private float _airPose;

    /// <summary>宙返りの残り秒数。0 なら回転していない。</summary>
    private float _flipRemaining;

    public bool HurtboxVisible
    {
        get => _hurtbox.Visible;
        set => _hurtbox.Visible = value;
    }

    public override void _Ready()
    {
        _pose = new Node3D { Name = "Pose" };
        AddChild(_pose);
        BuildBody(_pose);
        BuildShadow();
        BuildHurtbox();
    }

    /// <summary>位置リセット時など、補間せずに見た目を初期化する。</summary>
    public void Snap(in FighterState state)
    {
        _yaw = GetTargetYaw(state.Facing);
        _lean = 0f;
        _stretch = 1f;
        _impact = 0f;
        _heat = 0f;
        _runPhase = 0f;
        _airPose = 0f;
        _flipRemaining = 0f;
    }

    /// <summary>Simの1ティックで起きた出来事を演出に反映する。</summary>
    public void OnEvents(FighterEvents events)
    {
        // 着地と同時に跳び直しても、宙返りは必ず打ち切る。
        if ((events & FighterEvents.Landed) != 0)
        {
            _flipRemaining = 0f;
        }

        // 同じティックに重なったときは、三角飛び > ジャンプ > 着地 > ダッシュ の順に優先する。
        if ((events & FighterEvents.ReverseJumped) != 0)
        {
            _impact = 0.28f;
            _flipRemaining = FlipDuration;
        }
        else if ((events & FighterEvents.Jumped) != 0)
        {
            _impact = 0.22f;
        }
        else if ((events & FighterEvents.Landed) != 0)
        {
            _impact = -0.32f;
        }
        else if ((events & FighterEvents.DashStarted) != 0)
        {
            _impact = 0.12f;
        }
    }

    public void Render(in FighterState previous, in FighterState current, float alpha, Stage3D stage, FighterSpec spec, float delta)
    {
        var s = Mathf.Lerp(previous.S, current.S, alpha);
        var y = Mathf.Lerp(previous.Y, current.Y, alpha);

        UpdatePose(current, delta);
        _bodyMaterial.AlbedoColor = BodyColor.Lerp(FastFallColor, _heat);
        _bodyMaterial.EmissionEnabled = _heat > 0.01f;
        _bodyMaterial.Emission = FastFallColor;
        _bodyMaterial.EmissionEnergyMultiplier = _heat * 0.8f;

        // 常に +s 向きを基準に置き、振り向きはカメラ側を通るヨー回転で表す。
        Transform = stage.SampleTransform(s, y, 1);
        var scaleY = Mathf.Max(_stretch + _impact, 0.4f);
        var scaleXZ = 1f / Mathf.Sqrt(scaleY);
        var bob = current.Grounded ? Mathf.Abs(Mathf.Sin(_runPhase)) * 0.05f : 0f;
        var upright = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, _lean);
        var rotation = upright * new Basis(Vector3.Right, GetFlipAngle());

        // 原点は足元なので、宙返り中は体の中心が動かないように位置をずらす。
        var pivot = Vector3.Up * (FlipPivotY * scaleY);
        var origin = (Vector3.Up * bob) + (upright * pivot) - (rotation * pivot);
        _pose.Transform = new Transform3D(rotation.ScaledLocal(new Vector3(scaleXZ, scaleY, scaleXZ)), origin);

        UpdateLimbs();
        UpdateShadow(s, y, stage);
        UpdateHurtbox(spec);
    }

    private static float GetTargetYaw(int facing)
    {
        // カメラは -90° の方向にある。
        var towardCamera = Mathf.DegToRad(TowardCameraDegrees);
        return facing < 0 ? towardCamera - Mathf.Pi : -towardCamera;
    }

    /// <summary>進行方向への前宙の角度。勢いよく回り始め、ちょうど1周して 0 に戻る。</summary>
    private float GetFlipAngle()
    {
        var remaining = _flipRemaining / FlipDuration;
        return remaining > 0f ? -Mathf.Tau * (1f - (remaining * remaining)) : 0f;
    }

    /// <summary>フレームレートに依存しない指数補間の係数。</summary>
    private static float Damp(float sharpness, float delta) => 1f - Mathf.Exp(-sharpness * delta);

    private static StandardMaterial3D CreateMaterial(string color, float metallic = 0f) => new()
    {
        AlbedoColor = new Color(color),
        Roughness = 0.45f,
        Metallic = metallic,
    };

    private void UpdatePose(in FighterState state, float delta)
    {
        var (leanDegrees, stretch) = state.Locomotion switch
        {
            FighterLocomotionState.Walk => (-5f, 1f),
            FighterLocomotionState.Dash => (-24f, 0.96f),
            FighterLocomotionState.Jump => (-3f, 1.1f),
            FighterLocomotionState.DashJump => (-18f, 1.1f),
            FighterLocomotionState.AirDash => (-22f, 1.04f),
            FighterLocomotionState.Fall => (state.DashMomentum ? -10f : 0f, 1.03f),
            FighterLocomotionState.FastFall => (state.DashMomentum ? -8f : 0f, 1.28f),
            FighterLocomotionState.Landing => (-4f, 0.88f),
            _ => (0f, 1f),
        };

        var pose = Damp(PoseSharpness, delta);
        _lean = Mathf.Lerp(_lean, Mathf.DegToRad(leanDegrees), pose);
        _stretch = Mathf.Lerp(_stretch, stretch, pose);
        _heat = Mathf.Lerp(_heat, state.IsFastFalling ? 1f : 0f, pose);
        _impact = Mathf.Lerp(_impact, 0f, Damp(SquashRecoverySharpness, delta));
        _yaw = Mathf.Lerp(_yaw, GetTargetYaw(state.Facing), Damp(TurnSharpness, delta));

        _flipRemaining = Mathf.Max(_flipRemaining - delta, 0f);

        _runPhase = state.Grounded && state.VelS != 0f
            ? Mathf.PosMod(_runPhase + (Mathf.Abs(state.VelS) * 2.2f * delta), Mathf.Tau)
            : 0f;
        _airPose = Mathf.Lerp(_airPose, state.Grounded ? 0f : 1f, pose);
    }

    /// <summary>走行中は手足を互い違いに振り、空中では手を上げて足を後ろへ流す。</summary>
    private void UpdateLimbs()
    {
        var swing = Mathf.Sin(_runPhase);
        var lift = Mathf.Cos(_runPhase);

        // 前(-Z)へ振り出している側の足だけを持ち上げる。
        _leftFoot.Position = GetFootPosition(-1, swing, lift);
        _rightFoot.Position = GetFootPosition(1, -swing, -lift);
        _leftHand.Position = GetHandPosition(-1, -swing);
        _rightHand.Position = GetHandPosition(1, swing);

        // 体が前傾しても顔は進行方向を向かせる。
        _head.Rotation = new Vector3(-_lean * 0.75f, 0f, 0f);
    }

    private Vector3 GetFootPosition(int side, float swing, float lift)
    {
        var raise = _runPhase == 0f ? 0f : Mathf.Max(lift, 0f) * RunFootLift;
        return new Vector3(side * FootX, FootY + raise + (_airPose * 0.03f), (-swing * RunSwing) + (_airPose * 0.08f));
    }

    private Vector3 GetHandPosition(int side, float swing) =>
        new(side * (HandX + (_airPose * 0.04f)), HandY + (_airPose * 0.12f), -swing * RunSwing);

    private void UpdateShadow(float s, float y, Stage3D stage)
    {
        // 補間中のわずかな沈み込みで1段下の床を拾わないよう、少し余裕を持たせる。
        var floorY = stage.Map.GetFloorBelow(s, y + 0.02f);
        var height = Mathf.Max(y - floorY, 0f);
        _shadow.Position = Vector3.Up * (floorY - y + 0.02f);
        _shadow.Scale = Vector3.One * Mathf.Clamp(1f - (height * 0.08f), 0.5f, 1f);
        _shadowMaterial.AlbedoColor = new Color(0f, 0f, 0f, Mathf.Clamp(0.75f - (height * 0.07f), 0.3f, 0.75f));
    }

    private void UpdateHurtbox(FighterSpec spec)
    {
        // ルートの -Z が接線方向なので、判定の幅は Z に対応する。
        var size = new Vector3(0.7f, spec.HurtboxHeight, spec.HurtboxWidth);
        if (_hurtboxMesh.Size != size)
        {
            _hurtboxMesh.Size = size;
            _hurtbox.Position = Vector3.Up * (spec.HurtboxHeight * 0.5f);
        }
    }

    /// <summary>全高約1.2m・2頭身の仮モデル。-Z が正面、原点が足元。</summary>
    private void BuildBody(Node3D parent)
    {
        var skin = CreateMaterial("ffdcc2");
        var trim = CreateMaterial("fff6e0");
        var shoes = CreateMaterial("8a4b32");

        // 丸い胴体に、裾の広がったチュニックを重ねる。
        AddMesh(parent, "Torso", new CapsuleMesh { Radius = 0.18f, Height = 0.48f }, _bodyMaterial, new Vector3(0f, 0.37f, 0f));
        AddMesh(parent, "Skirt", new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.25f, Height = 0.2f }, _bodyMaterial, new Vector3(0f, 0.32f, 0f));
        AddMesh(parent, "Hem", new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.26f, Height = 0.04f }, trim, new Vector3(0f, 0.21f, 0f));

        _leftHand = AddEllipsoid(parent, "LeftHand", Vector3.One * 0.14f, skin, new Vector3(-HandX, HandY, 0f));
        _rightHand = AddEllipsoid(parent, "RightHand", Vector3.One * 0.14f, skin, new Vector3(HandX, HandY, 0f));
        _leftFoot = AddEllipsoid(parent, "LeftFoot", new Vector3(0.15f, 0.13f, 0.21f), shoes, new Vector3(-FootX, FootY, 0f));
        _rightFoot = AddEllipsoid(parent, "RightFoot", new Vector3(0.15f, 0.13f, 0.21f), shoes, new Vector3(FootX, FootY, 0f));

        _head = BuildHead(parent, skin);
        BuildSword(parent);
    }

    private static Node3D BuildHead(Node3D parent, Material skin)
    {
        var hair = CreateMaterial("ff9f45");
        var eye = CreateMaterial("3a2a4d");
        var highlight = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        var cheek = CreateMaterial("ff9fa8");
        var ribbon = CreateMaterial("f0435a");

        var head = new Node3D { Name = "Head", Position = new Vector3(0f, 0.875f, 0f) };
        parent.AddChild(head);
        AddEllipsoid(head, "Face", Vector3.One * HeadRadius * 2f, skin, Vector3.Zero);

        // 顔より少し大きい球を後ろ上へずらし、額から上と後頭部だけを髪で覆う。
        AddEllipsoid(head, "Hair", Vector3.One * 0.6f, hair, new Vector3(0f, 0.045f, 0.035f));

        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var name = side < 0 ? "Left" : "Right";
            var eyeRoot = AddOnHead(head, $"{name}Eye", side * 23f, -6f, new Vector3(0.085f, 0.135f, 0.04f), eye);
            AddEllipsoid(eyeRoot, "Highlight", new Vector3(0.034f, 0.044f, 0.02f), highlight, new Vector3(0.014f, 0.03f, -0.018f));
            AddOnHead(head, $"{name}Cheek", side * 43f, -25f, new Vector3(0.1f, 0.06f, 0.02f), cheek);
            AddOnHead(head, $"{name}Bang", side * 24f, 32f, new Vector3(0.21f, 0.13f, 0.08f), hair, side * -18f);
            AddOnHead(head, $"{name}Sidelock", side * 74f, 0f, new Vector3(0.12f, 0.3f, 0.08f), hair);

            // 後頭部の大きなリボン。後ろ姿と進行方向の目印になる。
            var loop = AddEllipsoid(head, $"{name}Ribbon", new Vector3(0.24f, 0.17f, 0.08f), ribbon, new Vector3(side * 0.12f, 0.27f, 0.17f));
            loop.RotationDegrees = new Vector3(0f, side * -20f, side * 28f);
        }

        AddOnHead(head, "Mouth", 0f, -25f, new Vector3(0.05f, 0.022f, 0.015f), CreateMaterial("c8505a"));
        AddEllipsoid(head, "RibbonKnot", Vector3.One * 0.09f, ribbon, new Vector3(0f, 0.25f, 0.18f));

        // アホ毛。
        var ahoge = AddEllipsoid(head, "Ahoge", new Vector3(0.05f, 0.2f, 0.07f), hair, new Vector3(0f, 0.39f, -0.06f));
        ahoge.RotationDegrees = new Vector3(-38f, 0f, 0f);
        return head;
    }

    /// <summary>背中に斜めに背負った、体格に対して大きめの大剣。</summary>
    private static void BuildSword(Node3D parent)
    {
        var steel = CreateMaterial("dfe7f2", 0.3f);
        var gold = CreateMaterial("ffcf4a", 0.3f);
        var sword = new Node3D
        {
            Name = "GreatSword",
            Position = new Vector3(0f, 0.55f, 0.42f),

            // 刃の面を真横へ向けて柄を後ろへ倒し、左右どちらを向いても同じシルエットで見せる。
            RotationDegrees = new Vector3(0f, 90f, 24f),
        };
        parent.AddChild(sword);
        AddMesh(sword, "Blade", new BoxMesh { Size = new Vector3(0.25f, 0.66f, 0.06f) }, steel, new Vector3(0f, -0.06f, 0f));
        var tip = AddMesh(sword, "Tip", new PrismMesh { Size = new Vector3(0.25f, 0.15f, 0.06f) }, steel, new Vector3(0f, -0.465f, 0f));
        tip.RotationDegrees = new Vector3(0f, 0f, 180f);
        AddMesh(sword, "Guard", new BoxMesh { Size = new Vector3(0.4f, 0.09f, 0.12f) }, gold, new Vector3(0f, 0.31f, 0f));
        AddMesh(sword, "Grip", new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 0.22f }, CreateMaterial("6b4531"), new Vector3(0f, 0.46f, 0f));
        AddEllipsoid(sword, "Pommel", Vector3.One * 0.1f, gold, new Vector3(0f, 0.59f, 0f));
    }

    /// <summary>頭の表面に、面に沿わせてパーツを貼る。角度は正面(-Z)基準で、右と上が正。</summary>
    private static Node3D AddOnHead(
        Node3D head, string name, float azimuthDegrees, float elevationDegrees, Vector3 size, Material material, float rollDegrees = 0f)
    {
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(-azimuthDegrees))
            * new Basis(Vector3.Right, Mathf.DegToRad(elevationDegrees));
        var root = new Node3D { Name = name, Transform = new Transform3D(basis, basis * (Vector3.Forward * HeadRadius)) };
        head.AddChild(root);
        AddEllipsoid(root, "Mesh", size, material, Vector3.Zero).RotationDegrees = new Vector3(0f, 0f, rollDegrees);
        return root;
    }

    private static MeshInstance3D AddEllipsoid(Node3D parent, string name, Vector3 size, Material material, Vector3 position)
    {
        var instance = AddMesh(parent, name, new SphereMesh { Radius = 0.5f, Height = 1f }, material, position);
        instance.Scale = size;
        return instance;
    }

    private void BuildShadow()
    {
        var gradient = new Gradient
        {
            Offsets = [0f, 0.55f, 1f],
            Colors = [Colors.White, new Color(1f, 1f, 1f, 0.8f), new Color(1f, 1f, 1f, 0f)],
        };
        _shadowMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoTexture = new GradientTexture2D
            {
                Gradient = gradient,
                Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(0.5f, 0.5f),
                FillTo = new Vector2(1f, 0.5f),
                Width = 64,
                Height = 64,
            },
        };
        _shadow = AddMesh(this, "DropShadow", new PlaneMesh { Size = new Vector2(0.95f, 0.95f) }, _shadowMaterial, Vector3.Zero);
        _shadow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    private void BuildHurtbox()
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.2f, 1f, 0.4f, 0.35f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
        };
        _hurtboxMesh = new BoxMesh();
        _hurtbox = AddMesh(this, "Hurtbox", _hurtboxMesh, material, Vector3.Zero);
        _hurtbox.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _hurtbox.Visible = false;
    }

    private static MeshInstance3D AddMesh(Node3D parent, string name, Mesh mesh, Material material, Vector3 position)
    {
        var instance = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            Position = position,
        };
        parent.AddChild(instance);
        return instance;
    }
}
