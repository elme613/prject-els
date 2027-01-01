using System.Linq;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 敵1体の描画。体は <see cref="EnemyRig3D"/> が組み立て、ここでは姿勢・武器の振り・発光と、雑魚の頭上のゲージを決める。
/// 雑魚とボスの違いは、渡された <see cref="EnemyBody"/> だけで表す。
/// </summary>
public partial class EnemyView3D : Node3D
{
    private const float PoseSharpness = 18f;

    /// <summary>顔が見えるよう、常にこの角度だけカメラ側へ向ける。攻撃中は、振りの軌道が読めるよう真横に近づける。</summary>
    private const float TowardCameraDegrees = 42f;
    private const float AttackTowardCameraDegrees = 26f;

    private const float SpinSpeed = 4.5f;
    private const float KnockdownSpinSpeed = 13f;

    /// <summary>撃破されて倒れた後、消える直前に薄れていくティック数。</summary>
    private const float VanishFadeTicks = 18f;

    /// <summary>出現時に大きくなりきるまでの秒数。</summary>
    private const float AppearSeconds = 0.28f;

    /// <summary>溜めがこの割合を過ぎると、力を込めて震え、赤く光り始める。</summary>
    private const float StrainStart = 0.55f;
    private const float StrainShake = 0.035f;

    /// <summary>突進の溜めで、足を踏み鳴らす速さ（ラジアン/秒）。</summary>
    private const float StompRate = 15f;

    private const float BarWidth = 1f;
    private const float BarHeight = 0.11f;

    /// <summary>KDバーからHPバーまでの高さ。</summary>
    private const float HpBarOffsetY = 0.16f;

    private static readonly Color HitColor = new("ff2a1a");
    private static readonly Color InvincibleColor = new("bfe6ff");
    private static readonly Color SuperArmorColor = new("ff1a10");
    private static readonly Color HpColor = new("ff3b3b");
    private static readonly Color BarLowColor = new("ffd83a");
    private static readonly Color BarHighColor = new("ff3224");

    private readonly EnemyBody _body;
    private readonly StandardMaterial3D _barMaterial = CreateBarMaterial(BarLowColor, 1);

    private Node3D _pose = null!;
    private EnemyRig3D _rig = null!;
    private MeshInstance3D[] _meshes = [];
    private DropShadow3D _shadow = null!;
    private CombatBoxView3D _boxes = null!;
    private SlashArc3D _slash = null!;
    private Aura3D _aura = null!;
    private BossTelegraph3D? _telegraph;
    private Node3D? _status;
    private MeshInstance3D _barFill = null!;
    private MeshInstance3D _hpFill = null!;
    private Label3D _label = null!;

    private float _yaw;

    /// <summary>s-y 平面内の、体ごとの傾き。正が +s の逆側へ倒れる向き。</summary>
    private float _tilt;
    private float _lean;
    private float _crouch;
    private float _walk;
    private float _walkWeight;
    private float _stance;
    private float _tuck;
    private float _raise;

    /// <summary>補間後の技の経過ティックと、判定が出るまでの溜めの進み具合（0〜1）。溜め中でなければ 0。</summary>
    private float _moveTime;
    private float _windup;
    private float _weaponAngle;
    private float _weaponRoll;
    private float _weaponScale = 1f;
    private float _flash;
    private float _squash;
    private float _appear = 1f;
    private float _rage;

    /// <summary>コアが露出している見た目の強さ（0〜1）。</summary>
    private float _coreExposed;
    private Label3D? _chance;
    private float _transparency;
    private float _shownKd;
    private float _shownHp;
    private (int Hp, int Kd, bool Invincible, bool SuperArmor, FighterLocomotionState Locomotion) _shownLabel = (-1, 0, false, false, default);

    internal EnemyView3D(EnemyBody body) => _body = body;

    /// <summary>Godotがスクリプトの再読み込みに使う。</summary>
    public EnemyView3D()
        : this(EnemyMeshes.CreateMinion(0))
    {
    }

    /// <summary>足元から KD バーまでの高さ。並んだ敵の表示が重ならないよう、個体ごとにずらす。0 なら頭上に何も出さない。</summary>
    public float StatusHeight { get; init; }

    public bool BoxesVisible
    {
        get => _boxes.Visible;
        set
        {
            _boxes.Visible = value;
            if (_status is not null)
            {
                _label.Visible = value;
            }
        }
    }

    public override void _Ready()
    {
        _pose = new Node3D { Name = "Pose" };
        AddChild(_pose);
        _rig = new EnemyRig3D(_body) { Name = "Rig" };
        _pose.AddChild(_rig);
        _meshes = [.. _rig.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).Cast<MeshInstance3D>()];
        _slash = new SlashArc3D { Name = "SlashArc", Position = _body.SwingCenter };
        _pose.AddChild(_slash);

        // 体と一緒に奥へずらす物は、ここへまとめる。ルートの +X がカメラ側。
        var back = new Node3D { Name = "LaneOffset", Position = Vector3.Left * _body.LaneOffset };
        AddChild(back);
        _aura = new Aura3D { Name = "Aura", Size = _body.AuraSize, CenterY = _body.AuraSize.Y * 0.4f };
        back.AddChild(_aura);
        _shadow = new DropShadow3D { Name = "DropShadow", Size = _body.ShadowSize };
        back.AddChild(_shadow);
        if (_body.CorePosition is { } core)
        {
            _chance = new Label3D
            {
                Name = "Chance",
                Text = "CHANCE!!",
                FontSize = 96,
                OutlineSize = 30,
                PixelSize = 0.0062f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                RenderPriority = 3,
                OutlineRenderPriority = 2,
                Visible = false,
                Position = Vector3.Up * (core.Y + 1f),
            };
            back.AddChild(_chance);
            ViewParts.FitFocus(_chance);
        }

        _boxes = new CombatBoxView3D { Name = "CombatBoxes", Visible = false };
        AddChild(_boxes);
        if (_body.Telegraphs)
        {
            _telegraph = new BossTelegraph3D { Name = "Telegraph" };
            AddChild(_telegraph);
        }

        if (StatusHeight > 0f)
        {
            BuildStatus();
        }

        Visible = false;
    }

    public void Snap(in FighterState state)
    {
        _yaw = ViewParts.GetFacingYaw(state.Facing, TowardCameraDegrees);
        _tilt = 0f;
        _lean = 0f;
        _crouch = 0f;
        _walkWeight = 0f;
        _stance = 0f;
        _tuck = 0f;
        _raise = 0f;
        _windup = 0f;
        _telegraph?.Clear();
        _weaponAngle = Mathf.DegToRad(_body.RestAngle);
        _weaponRoll = 0f;
        _weaponScale = 1f;
        _flash = 0f;
        _squash = 0f;
        _rage = 0f;
        _coreExposed = 0f;
        _shownKd = state.Kd;
        _shownHp = state.Hp;
        _appear = 1f;
    }

    /// <summary>その場に現れる演出を始める。</summary>
    public void Appear(in FighterState state)
    {
        Snap(state);
        _appear = 0f;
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
            _squash = -0.16f;
        }
    }

    /// <param name="enraged">怒って、赤いオーラをまとっているか。</param>
    /// <param name="entranceY">登場演出で、実際の位置より上に描く高さ(m)。</param>
    public void Render(
        in FighterState previous, in FighterState current, float alpha, Stage3D stage, FighterSpec spec, float delta, bool enraged = false, float entranceY = 0f)
    {
        Visible = !current.IsVanished;
        if (!Visible)
        {
            _telegraph?.Clear();
            return;
        }

        var s = Mathf.Lerp(previous.S, current.S, alpha);
        var y = Mathf.Lerp(previous.Y, current.Y, alpha);
        Transform = stage.SampleTransform(s, y + entranceY, 1, current.DepthLane);
        _appear = Mathf.Min(_appear + (delta / AppearSeconds), 1f);
        _rage = Mathf.Lerp(_rage, enraged ? 1f : 0f, ViewParts.Damp(4f, delta));
        _coreExposed = Mathf.MoveToward(_coreExposed, current.IsCoreExposed && !current.IsDefeated ? 1f : 0f, delta * 6f);

        UpdateSwing(previous, current, alpha, spec, delta);
        UpdateBody(current, spec, delta, airborne: entranceY > 0.05f);
        UpdateRoot(current, spec, delta);
        UpdateGlow(current, delta);
        UpdateStatus(current, spec, delta);
        _shadow.Update(stage, s, y + entranceY, current.DepthLane);
        _telegraph?.Render(stage, current, spec, s, y, _moveTime, delta);
        _boxes.Update(current, spec);
    }

    /// <summary>技の経過ティックから、武器の角度・上体の傾き・斬撃の弧を決める。技が終われば構えへ滑らかに戻す。</summary>
    private void UpdateSwing(in FighterState previous, in FighterState current, float alpha, FighterSpec spec, float delta)
    {
        if (current.ActiveMove == MoveId.None)
        {
            var settle = ViewParts.Damp(11f, delta);
            _weaponAngle = Mathf.Lerp(_weaponAngle, Mathf.DegToRad(_body.RestAngle), settle);
            _weaponRoll = Mathf.Lerp(_weaponRoll, 0f, settle);
            _weaponScale = Mathf.Lerp(_weaponScale, 1f, settle);
            _raise = Mathf.Lerp(_raise, 0f, settle);
            _moveTime = 0f;
            _windup = 0f;
            _slash.Visible = false;
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        var from = previous.AttackInstanceId == current.AttackInstanceId ? previous.MoveTick : 0f;
        var time = Mathf.Lerp(from, current.MoveTick, alpha);
        var swing = SwingPose.Get(current.ActiveMove);
        var progress = swing.GetProgress(move.Hitbox, time);
        _moveTime = time;
        _windup = _body.Telegraphs && time < move.Hitbox.StartTick ? time / move.Hitbox.StartTick : 0f;

        // 構え始めは、直前の構えから素早くつなぐ。振り始めたら軌道どおりに動かす。
        var follow = progress < 0f ? ViewParts.Damp(22f, delta) : 1f;
        var reach = (SwingPose.GetReach(move.Hitbox) - _body.SwingRadius) / _body.WeaponLength;
        _weaponAngle = Mathf.Lerp(_weaponAngle, swing.GetAngle(progress), follow);
        _weaponRoll = Mathf.Lerp(_weaponRoll, swing.RollDegrees, follow);
        _weaponScale = Mathf.Lerp(_weaponScale, Mathf.Clamp(reach, 1f, _body.MaxWeaponScale), follow);
        _lean = Mathf.Lerp(_lean, swing.GetLean(progress), follow);

        // 叩きつけは両腕ごと頭上へ掲げ、振り下ろしと一緒に下ろす。
        var raise = current.ActiveMove is not (MoveId.BossQuake or MoveId.LargeBossSlam) ? 0f : progress < 0f ? 1f - (progress * progress) : 1f - progress;
        _raise = Mathf.Lerp(_raise, raise, follow);
        swing.DrawArc(_slash, move.Hitbox, time, progress, move.Hitbox.IsActiveAt(current.MoveTick));
    }

    private void UpdateBody(in FighterState state, FighterSpec spec, float delta, bool airborne)
    {
        var blend = ViewParts.Damp(PoseSharpness, delta);
        var walking = state.Locomotion is FighterLocomotionState.Walk or FighterLocomotionState.Dash && state.VelS != 0f;
        var attacking = state.Locomotion == FighterLocomotionState.Attack;
        if (walking)
        {
            _walk = Mathf.PosMod(_walk + (Mathf.Abs(state.VelS) * _body.StepRate * delta), Mathf.Tau);
        }

        // 突進の溜めでは、その場で地面を踏みしめる。
        var stomping = _windup > 0f && state.ActiveMove == MoveId.BossCharge;
        if (stomping)
        {
            _walk = Mathf.PosMod(_walk + (StompRate * delta), Mathf.Tau);
        }

        _walkWeight = Mathf.Lerp(_walkWeight, walking ? 1f : stomping ? 0.55f : 0f, blend);
        _stance = Mathf.Lerp(_stance, attacking && state.Grounded ? 1f : 0f, blend);
        var inAir = airborne || (!state.Grounded && !state.IsReacting);
        _tuck = Mathf.Lerp(_tuck, inAir ? 1f : 0f, blend);

        // 跳び上がる技は、深くかがんで溜め、着地で再び沈み込む。
        var leap = attacking ? spec.Moves[state.ActiveMove] : null;
        var crouch = _windup > 0f && state.Grounded ? GetWindupCrouch(state.ActiveMove, _windup)
            : leap is { GroundLeapVelY: > 0f } && state.Grounded ? 0.3f
            : attacking ? 0.12f
            : state.Locomotion is FighterLocomotionState.Landing ? 0.22f
            : state.Locomotion is FighterLocomotionState.Wakeup ? 0.3f
            : 0.34f * _coreExposed;
        _crouch = Mathf.Lerp(_crouch, crouch * _body.HipY, blend);
        if (!attacking)
        {
            var lean = state.Locomotion switch
            {
                FighterLocomotionState.Walk => -0.14f,
                FighterLocomotionState.Dash => -0.38f,
                FighterLocomotionState.Hitstun => 0.42f,
                FighterLocomotionState.Launch => 0.25f,
                FighterLocomotionState.Wakeup => -0.35f,
                _ => -0.03f - (0.3f * _coreExposed),
            };
            _lean = Mathf.Lerp(_lean, lean, blend);
        }

        _rig.ApplyPose(new EnemyPose(_lean, _crouch, _walk, _walkWeight, _stance, _tuck, _weaponAngle, _weaponRoll, _weaponScale, _raise), delta);
    }

    /// <summary>溜めの間に腰を落とす深さ（腰の高さに対する割合）。突進は最も低く構える。</summary>
    private static float GetWindupCrouch(MoveId id, float windup) => id switch
    {
        MoveId.BossCharge => Mathf.Lerp(0.2f, 0.42f, Mathf.Min(windup * 2f, 1f)),
        MoveId.BossQuake => Mathf.Lerp(0.1f, 0.4f, Mathf.Min(windup * 1.6f, 1f)),

        // 両腕を高く掲げて伸び上がり、振り下ろす直前に沈み込む。
        MoveId.LargeBossSlam => Mathf.Lerp(0f, 0.3f, Mathf.SmoothStep(0.55f, 1f, windup)),
        _ => Mathf.Lerp(0.12f, 0.26f, windup),
    };

    /// <summary>溜めの終盤の力み（0〜1）。</summary>
    private float GetStrain() => Mathf.Clamp((_windup - StrainStart) / (1f - StrainStart), 0f, 1f);

    /// <summary>体ごとの向き・回転・潰れを決める。</summary>
    private void UpdateRoot(in FighterState state, FighterSpec spec, float delta)
    {
        var frozen = state.HitstopTimer > 0;
        var blend = ViewParts.Damp(PoseSharpness, delta);
        var attacking = state.Locomotion == FighterLocomotionState.Attack;
        _yaw = Mathf.Lerp(_yaw, ViewParts.GetFacingYaw(state.Facing, attacking ? AttackTowardCameraDegrees : TowardCameraDegrees), blend);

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
                FighterLocomotionState.Down => back,
                FighterLocomotionState.Wakeup => back * Mathf.SmoothStep(0f, 1f, (float)state.WakeupTimer / spec.WakeupFrames),
                _ => 0f,
            };

            // 何回転していても、近い側から目標の姿勢へ戻す。
            _tilt = Mathf.LerpAngle(_tilt, target, state.Locomotion == FighterLocomotionState.Down ? ViewParts.Damp(30f, delta) : blend);
        }

        if (!frozen)
        {
            _squash = Mathf.Lerp(_squash, 0f, ViewParts.Damp(12f, delta));
        }

        var scaleY = 1f + _squash;
        var scaleXZ = 1f / Mathf.Sqrt(scaleY);
        var rotation = new Basis(Vector3.Right, _tilt) * new Basis(Vector3.Up, _yaw);

        // 空中では体の中心、地上では足元を軸にして傾ける。
        var pivot = Vector3.Up * _body.CenterY;
        var origin = state.Locomotion == FighterLocomotionState.Launch
            ? pivot - (rotation * pivot)
            : Vector3.Up * (Mathf.Abs(Mathf.Sin(_tilt)) * _body.LyingHeight);
        origin += ViewParts.GetHitstopShake(state, 0.07f) + (Vector3.Left * _body.LaneOffset);
        origin += Vector3.Forward * (Mathf.Sin(_moveTime * 2.4f) * StrainShake * GetStrain());

        // 現れるときは少し行き過ぎてから戻り、弾むように見せる。
        var appear = Mathf.Max(_appear + (Mathf.Sin(_appear * Mathf.Pi) * 0.22f), 0.01f);
        _pose.Transform = new Transform3D(rotation.ScaledLocal(new Vector3(scaleXZ, scaleY, scaleXZ) * appear), origin);
    }

    private void UpdateGlow(in FighterState state, float delta)
    {
        if (state.HitstopTimer == 0)
        {
            _flash = Mathf.Max(_flash - (delta * 5.4f), state.Locomotion == FighterLocomotionState.Hitstun ? 0.25f : 0f);
        }

        // 無敵中は半透明＋白青の点滅、スーパーアーマー中は赤い輪郭線で示す。
        var seconds = Time.GetTicksMsec() * 0.001f;
        var superArmor = state.IsSuperArmor && !state.IsDefeated;
        var invincible = state.IsInvincible;
        if (invincible)
        {
            _rig.SetGlow(InvincibleColor, Mathf.PosMod(seconds, 0.16f) < 0.08f ? 0.9f : 0.25f, HitColor, _flash);
        }
        else
        {
            var strain = GetStrain() * (0.4f + (0.15f * Mathf.Sin(_moveTime * 1.2f)));
            _rig.SetGlow(SuperArmorColor, Mathf.Max(_rage * 0.16f * (1f - _coreExposed), strain), HitColor, _flash);
        }

        _rig.SetOutline(superArmor ? 1f : 0f);
        _rig.SetRage(superArmor ? 1f : _rage);
        _rig.SetCoreExposed(_coreExposed, seconds);
        var chanceColor = EnemyRig3D.CoreCyan.Lerp(EnemyRig3D.CoreGold, 0.5f + (0.5f * Mathf.Sin(seconds * 15f)));
        if (_coreExposed > 0f)
        {
            // 攻撃を待つ赤いオーラの代わりに、好機を示す光で包む。
            _aura.Render(chanceColor, 0.3f * _coreExposed, delta);
        }
        else
        {
            _aura.Render(SuperArmorColor, superArmor ? 0.38f : _rage * 0.38f, delta);
        }

        if (_chance is not null)
        {
            _chance.Visible = _coreExposed > 0f;
            _chance.Modulate = chanceColor.Lerp(Colors.White, 0.35f) with { A = _coreExposed };
            _chance.Scale = Vector3.One * (1f + (0.08f * Mathf.Sin(seconds * 15f)));
        }

        var fade = state.IsDefeated && state.Locomotion == FighterLocomotionState.Down
            ? 1f - Mathf.Clamp(state.DownTimer / VanishFadeTicks, 0f, 1f)
            : 0f;
        var transparency = Mathf.Max(fade, invincible ? 0.3f : 0f);
        if (transparency != _transparency)
        {
            _transparency = transparency;
            foreach (var mesh in _meshes)
            {
                mesh.Transparency = transparency;
            }
        }
    }

    private void UpdateStatus(in FighterState state, FighterSpec spec, float delta)
    {
        if (_status is null)
        {
            return;
        }

        _status.Visible = !state.IsDefeated;
        _shownKd = Mathf.Lerp(_shownKd, state.Kd, ViewParts.Damp(20f, delta));
        _shownHp = Mathf.Lerp(_shownHp, state.Hp, ViewParts.Damp(16f, delta));
        var ratio = Mathf.Clamp(_shownKd / spec.KdMax, 0f, 1f);
        SetFill(_barFill, ratio, 0f);
        SetFill(_hpFill, Mathf.Clamp(_shownHp / spec.MaxHp, 0f, 1f), HpBarOffsetY);
        _barMaterial.AlbedoColor = state.IsInvincible ? InvincibleColor : BarLowColor.Lerp(BarHighColor, ratio);

        // 数値は、判定ボックス(F1)と一緒に出すデバッグ表示。
        var label = (state.Hp, Mathf.RoundToInt(state.Kd), state.IsInvincible, state.IsSuperArmor, state.Locomotion);
        if (!_label.Visible || label == _shownLabel)
        {
            return;
        }

        _shownLabel = label;
        var action = state.IsReacting ? $"{state.Locomotion}  " : string.Empty;
        _label.Text = state.IsInvincible ? $"{action}INVINCIBLE"
            : state.IsSuperArmor ? $"SUPER ARMOR  HP {state.Hp}"
            : $"{action}HP {state.Hp}  KD {label.Item2}";
        ViewParts.FitFocus(_label);
        _label.Modulate = state.IsInvincible ? InvincibleColor
            : state.IsSuperArmor ? new Color("ff7a66")
            : Colors.White;
    }

    private static void SetFill(MeshInstance3D fill, float ratio, float y)
    {
        fill.Visible = ratio > 0.005f;
        fill.Scale = new Vector3(Mathf.Max(ratio, 0.005f), 1f, 1f);
        fill.Position = new Vector3((ratio - 1f) * BarWidth * 0.5f, y, 0.01f);
    }

    private void BuildStatus()
    {
        // カーブや見下ろしの角度によらず、枠・ゲージ・文字をまとめて画面の正面へ向ける。最初の向きは、ルートのカメラ側（+X）にしておく。
        var root = new CameraFacing3D { Name = "Status", Position = new Vector3(0f, StatusHeight, 0f), RotationDegrees = new Vector3(0f, 90f, 0f) };
        AddChild(root);
        _status = root;
        var size = new Vector2(BarWidth, BarHeight);
        var backMesh = new QuadMesh { Size = size + (Vector2.One * 0.05f) };
        var backMaterial = CreateBarMaterial(new Color("20242c"), 0);
        backMaterial.NextPass = ViewParts.CreateFocusMaterial();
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
            Visible = false,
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
}
