using System;
using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>木製カカシの敵。頭上にHP・ダウン値のバーと状態を表示し、こん棒を振って攻撃する。</summary>
public partial class DummyView3D : Node3D
{
    private const float PoseSharpness = 18f;

    /// <summary>丸い顔と横木が見えるよう、プレイヤーより大きくカメラ側へ向ける。</summary>
    private const float TowardCameraDegrees = 48f;

    /// <summary>吹き飛びの回転中心の高さ（体の中心）。</summary>
    private const float SpinPivotY = 0.6f;

    private const float SpinSpeed = 4.5f;
    private const float KnockdownSpinSpeed = 13f;

    /// <summary>倒れたとき、頭と横木が床へめり込まない高さ。</summary>
    private const float LyingHeight = 0.2f;

    private const float BarWidth = 1f;
    private const float BarHeight = 0.11f;

    /// <summary>KDバーからHPバーまでの高さ。</summary>
    private const float HpBarOffsetY = 0.16f;

    /// <summary>攻撃中は、振りの軌道が読めるよう真横に近い向きにする。</summary>
    private const float AttackTowardCameraDegrees = 26f;

    private const float SwingCenterY = 0.53f;
    private const float SwingHandRadius = 0.32f;
    private const float ClubGripY = 0.42f;

    private static readonly Color HitColor = new("ff2a1a");
    private static readonly Color InvincibleColor = new("bfe6ff");
    private static readonly Color SuperArmorColor = new("ff1a10");
    private static readonly Color HpColor = new("ff3b3b");

    /// <summary>右腕に立てて持つ、待機中のこん棒。</summary>
    private static readonly Transform3D RestingClub = new(
        Basis.FromEuler(new Vector3(Mathf.DegToRad(200f), 0f, 0f)), new Vector3(0.47f, 0.82f, -0.1f));
    private static readonly Color BarLowColor = new("ffd83a");
    private static readonly Color BarHighColor = new("ff3224");

    private readonly StandardMaterial3D _overlay = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = Colors.Transparent,
    };

    private readonly StandardMaterial3D _barMaterial = CreateBarMaterial(BarLowColor, 1);

    private Node3D _pose = null!;
    private MeshInstance3D[] _meshes = [];
    private DropShadow3D _shadow = null!;
    private CombatBoxView3D _boxes = null!;
    private MeshInstance3D _barFill = null!;
    private MeshInstance3D _hpFill = null!;
    private Node3D _club = null!;
    private SlashArc3D _slash = null!;
    private Aura3D _aura = null!;
    private Label3D _label = null!;

    private float _yaw;

    /// <summary>s-y 平面内の傾き。正が +s の逆側へ倒れる向き。</summary>
    private float _tilt;

    private float _flash;
    private float _squash;
    private float _shownKd;
    private float _shownHp;
    private float _attackLean;
    private (int Hp, int Kd, bool Invincible, bool SuperArmor, FighterLocomotionState Locomotion) _shownLabel = (-1, 0, false, false, default);

    /// <summary>足元から KD バーまでの高さ。並んだカカシの表示が重ならないよう、個体ごとにずらす。</summary>
    public float StatusHeight { get; init; } = 1.62f;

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
        _club = BuildClub(_pose);
        _meshes = _pose.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).Cast<MeshInstance3D>().ToArray();
        foreach (var mesh in _meshes)
        {
            mesh.MaterialOverlay = _overlay;
        }

        _slash = new SlashArc3D { Name = "SlashArc", Position = Vector3.Up * SwingCenterY };
        _pose.AddChild(_slash);
        _aura = new Aura3D { Name = "Aura" };
        AddChild(_aura);
        _shadow = new DropShadow3D { Name = "DropShadow" };
        AddChild(_shadow);
        _boxes = new CombatBoxView3D { Name = "CombatBoxes", Visible = false };
        AddChild(_boxes);
        BuildStatus();
    }

    public void Snap(in FighterState state)
    {
        _yaw = ViewParts.GetFacingYaw(state.Facing, TowardCameraDegrees);
        _tilt = 0f;
        _flash = 0f;
        _squash = 0f;
        _shownKd = state.Kd;
        _shownHp = state.Hp;
        _attackLean = 0f;
    }

    public void OnEvents(FighterEvents events)
    {
        if ((events & FighterEvents.HitReceived) != 0)
        {
            _flash = 1f;
            _squash = 0.16f;
        }
        else if ((events & FighterEvents.SuperArmorAbsorbed) != 0)
        {
            // のけぞらないので、体は動かさず強く光らせる。
            _flash = 1f;
        }
        else if ((events & FighterEvents.Landed) != 0)
        {
            _squash = -0.2f;
        }
    }

    public void Render(in FighterState previous, in FighterState current, float alpha, Stage3D stage, FighterSpec spec, float delta)
    {
        var s = Mathf.Lerp(previous.S, current.S, alpha);
        var y = Mathf.Lerp(previous.Y, current.Y, alpha);
        Transform = stage.SampleTransform(s, y, 1);

        UpdateSwing(previous, current, alpha, spec);
        UpdatePose(current, spec, delta);
        UpdateTint(current, delta);
        UpdateStatus(current, spec, delta);
        _shadow.Update(stage, s, y);
        _boxes.Update(current, spec);
    }

    /// <summary>技の経過ティックから、こん棒の角度・体の傾き・斬撃の弧を決める。</summary>
    private void UpdateSwing(in FighterState previous, in FighterState current, float alpha, FighterSpec spec)
    {
        if (current.ActiveMove == MoveId.None)
        {
            _club.Transform = RestingClub;
            _slash.Visible = false;
            _attackLean = 0f;
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        var from = previous.AttackInstanceId == current.AttackInstanceId ? previous.MoveTick : 0f;
        var time = Mathf.Lerp(from, current.MoveTick, alpha);
        var swing = SwingPose.Get(current.ActiveMove);
        var progress = swing.GetProgress(move.Hitbox, time);
        _club.Transform = ViewParts.GetSwungWeapon(
            swing.GetAngle(progress), swing.RollDegrees, Vector3.Up * SwingCenterY, SwingHandRadius, ClubGripY, swing.SwordScale * 1.15f, out _, out _);
        _attackLean = swing.GetLean(progress);
        swing.DrawArc(_slash, move.Hitbox, time, progress, move.Hitbox.IsActiveAt(current.MoveTick));
    }

    private void UpdatePose(in FighterState state, FighterSpec spec, float delta)
    {
        var frozen = state.HitstopTimer > 0;
        var pose = ViewParts.Damp(PoseSharpness, delta);
        var attacking = state.Locomotion == FighterLocomotionState.Attack;
        _yaw = Mathf.Lerp(_yaw, ViewParts.GetFacingYaw(state.Facing, attacking ? AttackTowardCameraDegrees : TowardCameraDegrees), pose);

        // 被弾時は必ず攻撃者を向くので、後ろへ倒れる向きは Facing で決まる。
        var back = Mathf.Pi * 0.5f * state.Facing;
        if (state.Locomotion == FighterLocomotionState.Launch)
        {
            if (!frozen)
            {
                _tilt += state.Facing * (state.WillKnockdown ? KnockdownSpinSpeed : SpinSpeed) * delta;
            }
        }
        else
        {
            var target = state.Locomotion switch
            {
                FighterLocomotionState.Hitstun => back * 0.3f,
                FighterLocomotionState.Down => back,
                FighterLocomotionState.Wakeup => back * Mathf.SmoothStep(0f, 1f, (float)state.WakeupTimer / spec.WakeupFrames),
                FighterLocomotionState.Attack => _attackLean * state.Facing,

                // 前のめりに体を揺らして歩く。
                FighterLocomotionState.Walk or FighterLocomotionState.Dash =>
                    state.Facing * (-0.12f + (Mathf.Sin(state.StateTicks * 0.35f) * 0.1f)),
                _ => 0f,
            };

            // 何回転していても、近い側から目標の姿勢へ戻す。
            _tilt = Mathf.LerpAngle(_tilt, target, state.Locomotion == FighterLocomotionState.Down ? ViewParts.Damp(30f, delta) : pose);
        }

        if (!frozen)
        {
            _squash = Mathf.Lerp(_squash, 0f, ViewParts.Damp(12f, delta));
        }

        var scaleY = 1f + _squash;
        var scaleXZ = 1f / Mathf.Sqrt(scaleY);
        var rotation = new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Up, _yaw);

        // 空中では体の中心、地上では足元を軸にして傾ける。
        var origin = state.Locomotion == FighterLocomotionState.Launch
            ? (Vector3.Up * SpinPivotY) - (rotation * (Vector3.Up * SpinPivotY))
            : Vector3.Up * (Mathf.Abs(Mathf.Sin(_tilt)) * LyingHeight);
        origin += ViewParts.GetHitstopShake(state, 0.07f);
        _pose.Transform = new Transform3D(rotation.ScaledLocal(new Vector3(scaleXZ, scaleY, scaleXZ)), origin);
    }

    private void UpdateTint(in FighterState state, float delta)
    {
        if (state.HitstopTimer == 0)
        {
            _flash = Mathf.Max(_flash - 0.09f, state.Locomotion == FighterLocomotionState.Hitstun ? 0.25f : 0f);
        }

        // 無敵中は半透明＋白青の点滅にして、攻撃が通らないことを示す。
        var invincible = state.IsInvincible;
        var superArmor = state.IsSuperArmor;
        var blink = Mathf.PosMod(Time.GetTicksMsec() * 0.001f, 0.16f) < 0.08f;
        _overlay.AlbedoColor = invincible
            ? InvincibleColor with { A = blink ? 0.6f : 0.15f }
            : superArmor ? SuperArmorColor.Lerp(Colors.White, _flash * 0.8f) with { A = 0.42f + (Mathf.Sin(Time.GetTicksMsec() * 0.025f) * 0.14f) }
            : HitColor with { A = _flash * 0.65f };
        _aura.Render(SuperArmorColor, superArmor ? 1f : 0f, delta);
        foreach (var mesh in _meshes)
        {
            mesh.Transparency = invincible ? 0.45f : 0f;
        }
    }

    private void UpdateStatus(in FighterState state, FighterSpec spec, float delta)
    {
        _shownKd = Mathf.Lerp(_shownKd, state.Kd, ViewParts.Damp(20f, delta));
        var ratio = Mathf.Clamp(_shownKd / spec.KdMax, 0f, 1f);
        _barFill.Visible = ratio > 0.005f;
        _barFill.Scale = new Vector3(Mathf.Max(ratio, 0.005f), 1f, 1f);
        _barFill.Position = new Vector3((ratio - 1f) * BarWidth * 0.5f, 0f, 0.01f);
        _shownHp = Mathf.Lerp(_shownHp, state.Hp, ViewParts.Damp(16f, delta));
        var hpRatio = Mathf.Clamp(_shownHp / spec.MaxHp, 0f, 1f);
        _hpFill.Visible = hpRatio > 0.005f;
        _hpFill.Scale = new Vector3(Mathf.Max(hpRatio, 0.005f), 1f, 1f);
        _hpFill.Position = new Vector3((hpRatio - 1f) * BarWidth * 0.5f, HpBarOffsetY, 0.01f);
        _barMaterial.AlbedoColor = state.IsInvincible ? InvincibleColor : BarLowColor.Lerp(BarHighColor, ratio);

        var label = (state.Hp, Mathf.RoundToInt(state.Kd), state.IsInvincible, state.IsSuperArmor, state.Locomotion);
        if (label != _shownLabel)
        {
            _shownLabel = label;
            var action = state.IsReacting ? $"{state.Locomotion}  " : string.Empty;
            _label.Text = state.IsDefeated ? "DEFEATED"
                : state.IsInvincible ? $"{action}INVINCIBLE"
                : state.IsSuperArmor ? $"SUPER ARMOR  HP {state.Hp}"
                : $"{action}HP {state.Hp}  KD {label.Item2}";
            _label.Modulate = state.IsDefeated ? new Color("a0a0a0")
                : state.IsInvincible ? InvincibleColor
                : state.IsSuperArmor ? new Color("ff7a66")
                : Colors.White;
        }
    }

    private void BuildStatus()
    {
        // ルートの +X がカメラ側なので、板の表(+Z)をそちらへ向ける。板の +X は画面右になる。
        var root = new Node3D { Name = "Status", Position = new Vector3(0f, StatusHeight, 0f), RotationDegrees = new Vector3(0f, 90f, 0f) };
        AddChild(root);
        var size = new Vector2(BarWidth, BarHeight);
        var backMesh = new QuadMesh { Size = size + (Vector2.One * 0.05f) };
        var backMaterial = CreateBarMaterial(new Color("20242c"), 0);
        var frame = ViewParts.AddMesh(root, "BarBack", backMesh, backMaterial, Vector3.Zero);
        var hpFrame = ViewParts.AddMesh(root, "HpBack", backMesh, backMaterial, Vector3.Up * HpBarOffsetY);
        _hpFill = ViewParts.AddMesh(root, "HpFill", new QuadMesh { Size = size }, CreateBarMaterial(HpColor, 1), Vector3.Zero);
        _barFill = ViewParts.AddMesh(root, "BarFill", new QuadMesh { Size = size }, _barMaterial, Vector3.Zero);
        frame.CastShadow = hpFrame.CastShadow = _hpFill.CastShadow = _barFill.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        _label = new Label3D
        {
            Name = "StatusLabel",
            FontSize = 48,
            OutlineSize = 14,
            PixelSize = 0.0042f,
            NoDepthTest = true,
            RenderPriority = 3,
            OutlineRenderPriority = 2,
            VerticalAlignment = VerticalAlignment.Bottom,
            Position = new Vector3(0f, HpBarOffsetY + 0.1f, 0.02f),
        };
        root.AddChild(_label);
    }

    private static StandardMaterial3D CreateBarMaterial(Color color, int priority) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        RenderPriority = priority,

        // 足場の陰でも読めるよう、常に手前へ描く。
        NoDepthTest = true,
    };

    /// <summary>全高約1.3m・2頭身のカカシ。-Z が正面、原点が足元。</summary>
    private static void BuildBody(Node3D parent)
    {
        var wood = ViewParts.CreateMaterial("9a6a3e");
        var sack = ViewParts.CreateMaterial("e2bd86");
        var straw = ViewParts.CreateMaterial("f2cf57");
        var scarf = ViewParts.CreateMaterial("e23b3b");
        var button = ViewParts.CreateMaterial("33241c");
        var thread = ViewParts.CreateMaterial("7a4a2c");
        var patch = ViewParts.CreateMaterial("6fa3d8");
        var cheek = ViewParts.CreateMaterial("f59a86");

        // 木の支柱と、十字に組んだ台座・横木。
        ViewParts.AddMesh(parent, "Pole", new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 0.8f }, wood, new Vector3(0f, 0.42f, 0f));
        ViewParts.AddMesh(parent, "BaseX", new BoxMesh { Size = new Vector3(0.5f, 0.07f, 0.11f) }, wood, new Vector3(0f, 0.035f, 0f));
        ViewParts.AddMesh(parent, "BaseZ", new BoxMesh { Size = new Vector3(0.11f, 0.07f, 0.5f) }, wood, new Vector3(0f, 0.04f, 0f));
        var arm = ViewParts.AddMesh(parent, "CrossBar", new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 0.86f }, wood, new Vector3(0f, 0.53f, 0f));
        arm.RotationDegrees = new Vector3(0f, 0f, 90f);

        // わらを詰めた麻袋の胴。
        ViewParts.AddEllipsoid(parent, "Torso", new Vector3(0.38f, 0.42f, 0.34f), sack, new Vector3(0f, 0.45f, 0f));
        ViewParts.AddMesh(parent, "Patch", new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.03f) }, patch, new Vector3(0.06f, 0.42f, -0.16f))
            .RotationDegrees = new Vector3(0f, -18f, 12f);
        AddStrawTuft(parent, "WaistStraw", new Vector3(0f, 0.27f, 0f), Vector3.Zero, 0.17f, straw);
        AddStrawTuft(parent, "LeftStraw", new Vector3(-0.45f, 0.53f, 0f), new Vector3(0f, 0f, -90f), 0.09f, straw);
        AddStrawTuft(parent, "RightStraw", new Vector3(0.45f, 0.53f, 0f), new Vector3(0f, 0f, 90f), 0.09f, straw);

        // 赤いスカーフ。
        ViewParts.AddMesh(parent, "Scarf", new TorusMesh { InnerRadius = 0.1f, OuterRadius = 0.23f }, scarf, new Vector3(0f, 0.66f, 0f));
        ViewParts.AddMesh(parent, "ScarfTail", new BoxMesh { Size = new Vector3(0.12f, 0.27f, 0.04f) }, scarf, new Vector3(0.13f, 0.54f, -0.19f))
            .RotationDegrees = new Vector3(-8f, 0f, 14f);

        var head = new Node3D { Name = "Head", Position = new Vector3(0f, 0.9f, 0f) };
        parent.AddChild(head);
        ViewParts.AddEllipsoid(head, "Sack", new Vector3(0.58f, 0.52f, 0.56f), sack, Vector3.Zero);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var eye = ViewParts.AddMesh(
                head, side < 0 ? "LeftEye" : "RightEye", new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 0.03f }, button, new Vector3(side * 0.115f, 0.01f, -0.265f));
            eye.RotationDegrees = new Vector3(90f, side * -22f, 0f);
            ViewParts.AddEllipsoid(eye, "Shine", new Vector3(0.028f, 0.012f, 0.028f), sack, new Vector3(0.014f, -0.016f, -0.016f));
            ViewParts.AddEllipsoid(head, side < 0 ? "LeftCheek" : "RightCheek", new Vector3(0.09f, 0.05f, 0.03f), cheek, new Vector3(side * 0.19f, -0.08f, -0.212f))
                .RotationDegrees = new Vector3(0f, side * -40f, 0f);
        }

        // 縫い目の口。
        ViewParts.AddMesh(head, "Mouth", new BoxMesh { Size = new Vector3(0.15f, 0.016f, 0.02f) }, thread, new Vector3(0f, -0.105f, -0.258f));
        for (var i = -1; i <= 1; i++)
        {
            ViewParts.AddMesh(head, "Stitch", new BoxMesh { Size = new Vector3(0.014f, 0.05f, 0.02f) }, thread, new Vector3(i * 0.05f, -0.105f, -0.262f));
        }

        // 少し傾けた麦わら帽子。
        var hat = new Node3D { Name = "Hat", Position = new Vector3(0f, 0.17f, 0.02f), RotationDegrees = new Vector3(8f, 0f, -9f) };
        head.AddChild(hat);
        ViewParts.AddMesh(hat, "Brim", new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.39f, Height = 0.035f }, straw, Vector3.Zero);
        ViewParts.AddMesh(hat, "Crown", new CylinderMesh { TopRadius = 0.13f, BottomRadius = 0.22f, Height = 0.2f }, straw, new Vector3(0f, 0.1f, 0f));
        ViewParts.AddMesh(hat, "Band", new CylinderMesh { TopRadius = 0.212f, BottomRadius = 0.228f, Height = 0.05f }, scarf, new Vector3(0f, 0.035f, 0f));
    }

    /// <summary>金具を巻いたこん棒。太い側が -Y、柄が +Y。</summary>
    private static Node3D BuildClub(Node3D parent)
    {
        var wood = ViewParts.CreateMaterial("7b4a26");
        var iron = ViewParts.CreateMaterial("5a606c", 0.6f);
        var club = new Node3D { Name = "Club", Transform = RestingClub };
        parent.AddChild(club);
        ViewParts.AddMesh(club, "Head", new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.13f, Height = 0.6f }, wood, new Vector3(0f, -0.1f, 0f));
        ViewParts.AddEllipsoid(club, "Tip", new Vector3(0.26f, 0.14f, 0.26f), wood, new Vector3(0f, -0.4f, 0f));
        ViewParts.AddMesh(club, "Grip", new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.05f, Height = 0.32f }, wood, new Vector3(0f, 0.34f, 0f));
        ViewParts.AddMesh(club, "UpperBand", new CylinderMesh { TopRadius = 0.107f, BottomRadius = 0.115f, Height = 0.05f }, iron, new Vector3(0f, -0.12f, 0f));
        ViewParts.AddMesh(club, "LowerBand", new CylinderMesh { TopRadius = 0.133f, BottomRadius = 0.14f, Height = 0.05f }, iron, new Vector3(0f, -0.32f, 0f));
        return club;
    }

    /// <summary>根元から -Y 方向へ広がるわらの束。</summary>
    private static void AddStrawTuft(Node3D parent, string name, Vector3 position, Vector3 rotationDegrees, float radius, Material material)
    {
        var root = new Node3D { Name = name, Position = position, RotationDegrees = rotationDegrees };
        parent.AddChild(root);
        const int count = 7;
        for (var i = 0; i < count; i++)
        {
            var angle = Mathf.Tau * i / count;
            var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var blade = ViewParts.AddMesh(
                root, "Straw", new CylinderMesh { TopRadius = 0.028f, BottomRadius = 0.006f, Height = 0.16f }, material, (direction * radius * 0.7f) + (Vector3.Down * 0.06f));
            blade.Basis = new Basis(direction.Cross(Vector3.Down).Normalized(), -0.45f);
        }
    }
}
