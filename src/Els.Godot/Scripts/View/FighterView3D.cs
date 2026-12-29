using System;
using Els.Sim;
using Godot;
using static Els.Game.View.ViewParts;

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

    /// <summary>大剣を振る円の中心（肩）の高さと、そこから手までの距離。</summary>
    private const float SwingCenterY = 0.52f;
    private const float SwingHandRadius = 0.3f;

    /// <summary>大剣のモデル原点から柄の握り位置まで。刃は反対側(-Y)へ伸びる。</summary>
    private const float SwordGripY = 0.46f;

    /// <summary>振り切った後、斬撃の弧が消えるまでのティック数。</summary>
    private const float SlashFadeTicks = 5f;

    /// <summary>技が終わってから大剣を背中へ戻すまでの秒数。</summary>
    private const float SheatheDelay = 0.22f;

    private static readonly Color BodyColor = new("3f7fe0");
    private static readonly Color FastFallColor = new("ff5a3c");

    /// <summary>背負っているときの姿勢。刃の面を真横へ向けて柄を後ろへ倒し、左右どちらを向いても同じシルエットで見せる。</summary>
    private static readonly Transform3D SheathedSword = new(
        Basis.FromEuler(new Vector3(0f, Mathf.Pi * 0.5f, Mathf.DegToRad(24f))), new Vector3(0f, 0.55f, 0.42f));

    private readonly StandardMaterial3D _bodyMaterial = new() { AlbedoColor = BodyColor, Roughness = 0.5f };

    private Node3D _pose = null!;
    private Node3D _head = null!;
    private MeshInstance3D _leftHand = null!;
    private MeshInstance3D _rightHand = null!;
    private MeshInstance3D _leftFoot = null!;
    private MeshInstance3D _rightFoot = null!;
    private Node3D _sword = null!;
    private SlashArc3D _slash = null!;
    private DropShadow3D _shadow = null!;
    private CombatBoxView3D _boxes = null!;

    private float _yaw;
    private float _lean;
    private float _stretch = 1f;
    private float _impact;
    private float _heat;
    private float _runPhase;
    private float _airPose;

    /// <summary>宙返りの残り秒数。0 なら回転していない。</summary>
    private float _flipRemaining;

    /// <summary>最後に出した技の振り方と、刃の角度（ラジアン）。</summary>
    private SwingPose _swing;
    private float _swordAngle;
    private float _swordScale = 1f;

    /// <summary>大剣を手に持っている残り秒数。0 なら背負っている。</summary>
    private float _drawnRemaining;

    /// <summary>まだ振り始めていない（構えている）か。</summary>
    private bool _windingUp;

    public bool BoxesVisible
    {
        get => _boxes.Visible;
        set => _boxes.Visible = value;
    }

    public override void _Ready()
    {
        _pose = new Node3D { Name = "Pose" };
        AddChild(_pose);
        BuildBody(_pose);
        _slash = new SlashArc3D { Name = "SlashArc", Position = Vector3.Up * SwingCenterY };
        _pose.AddChild(_slash);
        _shadow = new DropShadow3D { Name = "DropShadow" };
        AddChild(_shadow);
        _boxes = new CombatBoxView3D { Name = "CombatBoxes", Visible = false };
        AddChild(_boxes);
    }

    /// <summary>位置リセット時など、補間せずに見た目を初期化する。</summary>
    public void Snap(in FighterState state)
    {
        _yaw = GetFacingYaw(state.Facing, TowardCameraDegrees);
        _lean = 0f;
        _stretch = 1f;
        _impact = 0f;
        _heat = 0f;
        _runPhase = 0f;
        _airPose = 0f;
        _flipRemaining = 0f;
        _drawnRemaining = 0f;
    }

    /// <summary>Simの1ティックで起きた出来事を演出に反映する。</summary>
    public void OnEvents(FighterEvents events)
    {
        // 着地と同時に跳び直しても、宙返りは必ず打ち切る。技を出したとき・被弾したときも同じ。
        if ((events & (FighterEvents.Landed | FighterEvents.AttackStarted | FighterEvents.HitReceived)) != 0)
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
        else if ((events & FighterEvents.FastFallLanded) != 0)
        {
            // 急降下中の縦伸びが残っていると潰れが打ち消されるので、伸びごと潰れた形へ切り替える。
            _stretch = 0.82f;
            _impact = -0.52f;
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

        UpdatePose(current, spec, delta);
        UpdateSwing(previous, current, alpha, spec, delta);
        _bodyMaterial.AlbedoColor = BodyColor.Lerp(FastFallColor, _heat);
        _bodyMaterial.EmissionEnabled = _heat > 0.01f;
        _bodyMaterial.Emission = FastFallColor;
        _bodyMaterial.EmissionEnergyMultiplier = _heat * 0.8f;

        // 常に +s 向きを基準に置き、振り向きはカメラ側を通るヨー回転で表す。
        Transform = stage.SampleTransform(s, y, 1);
        var scaleY = Mathf.Max(_stretch + _impact, 0.3f);
        var scaleXZ = 1f / Mathf.Sqrt(scaleY);
        var bob = current.Grounded ? Mathf.Abs(Mathf.Sin(_runPhase)) * 0.05f : 0f;
        var upright = new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Right, _lean);
        var rotation = upright * new Basis(Vector3.Right, GetFlipAngle());

        // 原点は足元なので、宙返り中は体の中心が動かないように位置をずらす。
        var pivot = Vector3.Up * (FlipPivotY * scaleY);
        var origin = (Vector3.Up * bob) + (upright * pivot) - (rotation * pivot)
            + GetHitstopShake(current, current.IsReacting ? 0.07f : 0.015f);
        _pose.Transform = new Transform3D(rotation.ScaledLocal(new Vector3(scaleXZ, scaleY, scaleXZ)), origin);

        UpdateLimbs();
        UpdateSword();
        _shadow.Update(stage, s, y);
        _boxes.Update(current, spec);
    }

    /// <summary>進行方向への前宙の角度。勢いよく回り始め、ちょうど1周して 0 に戻る。</summary>
    private float GetFlipAngle()
    {
        var remaining = _flipRemaining / FlipDuration;
        return remaining > 0f ? -Mathf.Tau * (1f - (remaining * remaining)) : 0f;
    }

    private void UpdatePose(in FighterState state, FighterSpec spec, float delta)
    {
        var diving = state.ActiveMove != MoveId.None && spec.Moves[state.ActiveMove].IsDivingAt(state.MoveTick);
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
            FighterLocomotionState.Attack when diving => (0f, 1.22f), // 傾きは UpdateSwing が決める。
            FighterLocomotionState.Hitstun => (22f, 0.96f),
            FighterLocomotionState.Launch => (55f, 1f),
            FighterLocomotionState.Down => (88f, 1f),
            FighterLocomotionState.Wakeup => (30f, 0.92f),
            _ => (0f, 1f),
        };

        var pose = Damp(PoseSharpness, delta);
        _lean = Mathf.Lerp(_lean, Mathf.DegToRad(leanDegrees), pose);
        _stretch = Mathf.Lerp(_stretch, stretch, pose);
        _heat = Mathf.Lerp(_heat, state.IsFastFalling || diving ? 1f : 0f, pose);
        _impact = Mathf.Lerp(_impact, 0f, Damp(SquashRecoverySharpness, delta));
        _yaw = Mathf.Lerp(_yaw, GetFacingYaw(state.Facing, TowardCameraDegrees), Damp(TurnSharpness, delta));

        _flipRemaining = Mathf.Max(_flipRemaining - delta, 0f);

        var running = state.Locomotion is FighterLocomotionState.Walk or FighterLocomotionState.Dash;
        _runPhase = running && state.VelS != 0f
            ? Mathf.PosMod(_runPhase + (Mathf.Abs(state.VelS) * 2.2f * delta), Mathf.Tau)
            : 0f;
        _airPose = Mathf.Lerp(_airPose, state.Grounded ? 0f : 1f, pose);
    }

    /// <summary>技の経過ティックから、大剣の角度・体の傾き・斬撃の弧を決める。</summary>
    private void UpdateSwing(in FighterState previous, in FighterState current, float alpha, FighterSpec spec, float delta)
    {
        if (current.ActiveMove == MoveId.None)
        {
            // 構えの途中で技が打ち切られたら（台への着地・段差からの落下など）、後ろへ引いた刃を残さずすぐ背負う。
            _drawnRemaining = _windingUp ? 0f : Mathf.Max(_drawnRemaining - delta, 0f);
            _slash.Visible = false;
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        var sameAttack = previous.AttackInstanceId == current.AttackInstanceId;
        var time = Mathf.Lerp(sameAttack ? previous.MoveTick : 0f, current.MoveTick, alpha);

        _swing = SwingPose.Get(current.ActiveMove);
        var progress = _swing.GetProgress(move, time);
        _swordAngle = _swing.GetAngle(progress);
        _drawnRemaining = SheatheDelay;
        _windingUp = progress < 0f;
        _lean = _swing.GetLean(progress);

        // 刃先と弧の届く距離を、攻撃判定の先端に合わせる。X系はさらに大きく描いて重さを見せる。
        var reach = move.Hitbox.OffsetS + (move.Hitbox.Width * 0.5f);
        _swordScale = Mathf.Clamp(reach - SwingHandRadius, 1f, 1.5f) * _swing.SwordScale;

        // 振り切った後の弧は消えていくが、判定が続いている間は刃に沿って残し、まだ当たることを示す。
        var fade = 1f - Mathf.Clamp((time - _swing.GetSwingEnd(move)) / SlashFadeTicks, 0f, 1f);
        if (move.Hitbox.IsActiveAt(current.MoveTick))
        {
            fade = Mathf.Max(fade, _swing.HeldArc);
        }

        var from = Mathf.DegToRad(_swing.From);
        var span = Mathf.Min(Mathf.Abs(_swordAngle - from), _swing.ArcSpan) * fade;
        _slash.Basis = new Basis(Vector3.Forward, Mathf.DegToRad(_swing.RollDegrees));
        _slash.Draw(
            _swordAngle,
            _swordAngle + (Mathf.Sign(from - _swordAngle) * span),
            reach * _swing.ArcInner,
            reach,
            _swing.Color,
            progress >= 0f ? fade : 0f);
    }

    /// <summary>大剣を、振っている間は手元に、それ以外は背中に置く。</summary>
    private void UpdateSword()
    {
        if (_drawnRemaining <= 0f)
        {
            _sword.Transform = SheathedSword;
            return;
        }

        var plane = new Basis(Vector3.Forward, Mathf.DegToRad(_swing.RollDegrees));
        var blade = plane * new Vector3(0f, Mathf.Sin(_swordAngle), -Mathf.Cos(_swordAngle));
        var edge = plane * new Vector3(0f, Mathf.Cos(_swordAngle), Mathf.Sin(_swordAngle));
        var hand = (Vector3.Up * SwingCenterY) + (blade * SwingHandRadius);
        var basis = new Basis(edge, -blade, edge.Cross(-blade));
        _sword.Transform = new Transform3D(basis.Scaled(Vector3.One * _swordScale), hand + (blade * (SwordGripY * _swordScale)));

        // 両手で柄を握り、足を前後に開いて踏ん張る。
        _rightHand.Position = hand + (blade * 0.05f);
        _leftHand.Position = hand - (blade * 0.09f);
        _leftFoot.Position += Vector3.Forward * 0.13f;
        _rightFoot.Position += Vector3.Back * 0.13f;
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
        _sword = BuildSword(parent);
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

    /// <summary>体格に対して大きめの大剣。刃は -Y、柄は +Y。</summary>
    private static Node3D BuildSword(Node3D parent)
    {
        var steel = CreateMaterial("dfe7f2", 0.3f);
        var gold = CreateMaterial("ffcf4a", 0.3f);
        var sword = new Node3D { Name = "GreatSword", Transform = SheathedSword };
        parent.AddChild(sword);
        AddMesh(sword, "Blade", new BoxMesh { Size = new Vector3(0.25f, 0.66f, 0.06f) }, steel, new Vector3(0f, -0.06f, 0f));
        var tip = AddMesh(sword, "Tip", new PrismMesh { Size = new Vector3(0.25f, 0.15f, 0.06f) }, steel, new Vector3(0f, -0.465f, 0f));
        tip.RotationDegrees = new Vector3(0f, 0f, 180f);
        AddMesh(sword, "Guard", new BoxMesh { Size = new Vector3(0.4f, 0.09f, 0.12f) }, gold, new Vector3(0f, 0.31f, 0f));
        AddMesh(sword, "Grip", new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.035f, Height = 0.22f }, CreateMaterial("6b4531"), new Vector3(0f, 0.46f, 0f));
        AddEllipsoid(sword, "Pommel", Vector3.One * 0.1f, gold, new Vector3(0f, 0.59f, 0f));
        return sword;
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
}
