using Els.Game.Character;
using Els.Sim;
using Godot;
using static Els.Game.View.ViewParts;

namespace Els.Game.View;

/// <summary>
/// プレイヤーキャラの描画。Simの前回・現在状態を補間して表示するだけで、ゲームロジックには影響しない。
/// 体は <see cref="ChibiRig3D"/> が組み立て、ここでは姿勢・武器・演出を決める。
/// </summary>
[GlobalClass]
public partial class FighterView3D : Node3D
{
    private const float TurnSharpness = 28f;
    private const float PoseSharpness = 20f;
    private const float SquashRecoverySharpness = 14f;

    /// <summary>反転三角飛びの宙返り1周にかける秒数。前転斬りの着地で、残りを回り切る速さにも使う。</summary>
    private const float FlipDuration = 0.28f;

    /// <summary>宙返りの回転中心の高さ（体の中心）。</summary>
    private const float FlipPivotY = 0.75f;

    /// <summary>前転斬りで逆さになったとき、大きな頭が床に埋まらないよう体を持ち上げる高さ。</summary>
    private const float RollLift = 0.2f;

    /// <summary>真横では顔が隠れるため、常にこの角度だけカメラ側へ向ける。</summary>
    private const float TowardCameraDegrees = 28f;

    /// <summary>顔をさらにカメラ側へ向ける、首を振る割合。</summary>
    private const float HeadTurnRatio = 0.36f;

    /// <summary>地上で体を傾けるときの回転中心の高さ。腰の近くで傾け、足は床に残して膝で踏ん張らせる。</summary>
    private const float LeanPivotY = 0.47f;

    /// <summary>倒れている間、頭や背中が床に埋まらないよう体を持ち上げる高さ。</summary>
    private const float LyingLift = 0.17f;

    /// <summary>靴の原点からつま先・かかとまでの長さ。足を傾けるときの支点になる。</summary>
    private const float ToeLength = 0.19f;
    private const float HeelLength = 0.09f;

    /// <summary>大剣を振る円の中心（胸元）の高さと、そこから手までの距離。肘が曲がる余裕を残す。</summary>
    private const float SwingCenterY = 0.76f;
    private const float SwingHandRadius = 0.24f;

    /// <summary>大剣を大きく描く技でも、柄はこの倍率までに抑え、握る腕と手を隠さない。</summary>
    private const float MaxHiltScale = 1.1f;

    /// <summary>大剣を振る面を体の右へずらす距離。頭上を通る間は、大きな頭と帽子を避けてさらに外へ逃がす。</summary>
    private const float SwingSideOffset = 0.05f;
    private const float OverheadSideOffset = 0.24f;

    /// <summary>技が終わってから、武器を提げた持ち方へ戻し始めるまでの秒数と、戻す速さ。</summary>
    private const float ReadyDelay = 0.22f;
    private const float LowerSharpness = 16f;

    /// <summary>提げているときの大剣・弓の倍率。</summary>
    private const float HeldSwordScale = 1f;
    private const float HeldBowScale = 1.1f;

    /// <summary>手に持った武器の先を、床から離しておく高さ(m)。</summary>
    private const float GroundClearance = 0.07f;

    /// <summary>2段目へ溜め直すとき、振り切った刃を振りかぶりの位置まで運ぶティック数。</summary>
    private const float RecoverTicks = 8f;

    /// <summary>溜め切ったときに腰を落とす深さ(m)と、力んで刃が震える角度（ラジアン）。</summary>
    private const float ChargeCrouch = 0.09f;
    private const float ChargeTremble = 0.025f;

    /// <summary>着地で腰が沈む深さ(m)と、沈んで戻る速さ。急降下着地ほど深く、ゆっくり立ち上がる。</summary>
    private const float LandingCrouch = 0.21f;
    private const float FastLandingCrouch = 0.32f;

    /// <summary>走りの沈み込みと着地が重なっても、腰をこれより下げない深さ(m)。膝が折りたためる限界。</summary>
    private const float MaxHipDrop = 0.36f;
    private const float CrouchRate = 15f;
    private const float FastCrouchRate = 10f;

    private static readonly Color FastFallColor = new("ff5a3c");
    private static readonly Color HitColor = new("ff2a1a");
    private static readonly Color SuperArmorColor = new("ff2a18");
    private static readonly Color InvincibleColor = new("fff0c4");
    private static readonly Color MeditationColor = new("7fdcff");

    /// <summary>弓を構える腕の付け根の高さと、弓を持つ手・弦を引き切った手までの距離。</summary>
    private const float AimCenterY = 0.77f;
    private const float BowHandReach = 0.36f;

    /// <summary>構えている間、弓を大きく見せる倍率。</summary>
    private const float DrawnBowScale = 1.3f;
    private const float BowPullLength = 0.17f;

    /// <summary>杖を振る腕の長さと、殴る・唱える姿勢へ移る速さ。</summary>
    private const float StaffHandRadius = 0.27f;
    private const float ActionSharpness = 45f;

    /// <summary>名前を出す高さ。帽子の耳に重ならない位置にする。</summary>
    private const float NameTagHeight = 1.98f;
    private const float NameTagRowHeight = 0.27f;

    private Node3D _pose = null!;
    private ChibiRig3D _rig = null!;
    private Node3D _sword = null!;
    private MeshInstance3D _swordHilt = null!;
    private MeshInstance3D _swordBlade = null!;

    /// <summary>アルマゲドンブレードの効果中と、巨大化した剣で斬る間だけ、大剣に重ねて見せる光の剣。</summary>
    private PhantomBlade3D _phantomBlade = null!;
    private Node3D _bow = null!;
    private MeshInstance3D _bowMesh = null!;
    private MeshInstance3D _bowUpperString = null!;
    private MeshInstance3D _bowLowerString = null!;
    private MeshInstance3D _nockedArrow = null!;
    private Node3D _staff = null!;
    private MeshInstance3D _staffShaft = null!;
    private MeshInstance3D _staffHead = null!;

    /// <summary>今持っている武器の、溜めで光らせる部分。</summary>
    private MeshInstance3D _glowPart = null!;

    /// <summary>最後に出した技の体の動きと、まだその技の最中か。</summary>
    private ActionPose _action;
    private bool _acting;
    private SlashArc3D _slash = null!;

    /// <summary>2連斬りの2段目の間、1段目の軌跡を残して十字に見せる弧。</summary>
    private SlashArc3D _afterSlash = null!;
    private Aura3D _aura = null!;

    /// <summary>杖の集中モード中に、体を大きく包む淡い光。</summary>
    private Aura3D _meditationAura = null!;
    private AimGuide3D _aimGuide = null!;
    private SkillCharge3D _chargeView = null!;

    /// <summary>溜めと振り抜きの間、刃に重ねて光らせる。</summary>
    private readonly StandardMaterial3D _bladeGlowMaterial = CreateGlowMaterial();
    private float _bladeGlow;
    private DropShadow3D _shadow = null!;
    private CombatBoxView3D _boxes = null!;
    private Label3D _nameTag = null!;

    private float _yaw;
    private float _lean;
    private float _stretch = 1f;
    private float _impact;
    private readonly ShaderMaterial _steel = LowPolyShader.CreateMaterial(dimExempt: true);
    private float _heat;
    private float _flash;

    /// <summary>走りの1周期（左右2歩）の進み具合（0〜1）と、走り・ダッシュの姿勢の混ぜ具合。</summary>
    private float _runCycle;
    private float _runWeight;
    private float _dashWeight;

    /// <summary>立ち止まっている度合い（0〜1）。大きいほど、呼吸をはっきり見せる。</summary>
    private float _calm = 1f;

    /// <summary>走り以外の姿勢。状態ごとの姿勢へ滑らかに近づける。</summary>
    private BodyPose _body = BodyPose.Idle;

    /// <summary>着地の衝撃で腰が沈む深さ(m)と、その速さ・戻りの速さ。</summary>
    private float _crouch;
    private float _crouchSpeed;
    private float _crouchRate = CrouchRate;

    /// <summary>宙返りの残り秒数。0 なら回転していない。</summary>
    private float _flipRemaining;

    /// <summary>最後に出した技の振り方と、刃の角度（ラジアン）。</summary>
    private SwingPose _swing;
    private float _swordAngle;
    private float _swordRollDegrees;
    private float _swordScale = 1f;

    /// <summary>幻影の剣の、大剣を1としたときの倍率。提げている間は控えめにし、振る間は広がった判定の先端まで伸ばす。</summary>
    private const float HeldPhantomScale = 2.7f;
    private const float MaxPhantomScale = 5.4f;
    private float _phantomScale = HeldPhantomScale;

    /// <summary>幻影の剣が切れる前に、明滅させて知らせるティック数。</summary>
    private const int PhantomWarningTicks = 120;
    private static readonly Color PhantomColor = new("ffb63a");

    /// <summary>今振っている技が、剣を巨大化させて斬る段か。</summary>
    private bool _swingsPhantom;

    /// <summary>技の構えを続ける残り秒数。0 なら片手に提げている。</summary>
    private float _drawnRemaining;

    /// <summary>提げた武器の向き（体の前傾を除いた座標）と倍率。技の終わりの向きから、滑らかに持ち替える。</summary>
    private Quaternion _heldRotation = Quaternion.Identity;
    private float _heldScale = 1f;

    /// <summary>技の終わりの手の位置から、普段の手の位置までのずれ。時間とともに消える。</summary>
    private Vector3 _leftHandOffset;
    private Vector3 _rightHandOffset;

    private FighterLocomotionState _locomotion;
    private bool _grounded = true;

    /// <summary>まだ振り始めていない（構えている）か。</summary>
    private bool _windingUp;

    /// <summary>スキルの溜めの進み具合（0〜1）。溜めていなければ 0。</summary>
    public float Charge { get; private set; }

    /// <summary>今、手に持って見せている武器。別の職業のスキルを出している間だけ、そのスキルの武器になる。</summary>
    public WeaponKind Weapon { get; private set; }

    /// <summary><see cref="SetWeapon"/> で決めた、自分の職業の武器。</summary>
    private WeaponKind _ownWeapon;

    public bool BoxesVisible
    {
        get => _boxes.Visible;
        set => _boxes.Visible = value;
    }

    /// <summary>デジタル転送の乱れの強さ（0〜1）。0 なら通常の見た目。</summary>
    private float _glitch;

    /// <summary>体の向き（ラジアン）を外から決める。タイトルや準備エリアのメニューで、キャラを回して見せるときに使う。null なら Sim の向きに従う。</summary>
    public float? FixedYaw { get; set; }

    /// <summary>今の体の向き（ラジアン）。</summary>
    public float Yaw => _yaw;

    private WeaponSkin _weaponSkin;

    /// <summary>今の見た目。変更は <see cref="ApplyAppearance"/> で行う。</summary>
    public ChibiAppearance Appearance => _rig.Appearance;

    public override void _Ready()
    {
        _pose = new Node3D { Name = "Pose" };
        AddChild(_pose);
        _rig = new ChibiRig3D { Name = "Rig" };
        _pose.AddChild(_rig);
        _sword = new Node3D { Name = "GreatSword" };
        _pose.AddChild(_sword);
        _swordHilt = AddMesh(_sword, "Hilt", ChibiBodyMeshes.BuildSwordHilt(), _steel, Vector3.Zero);
        _swordBlade = AddMesh(_sword, "Blade", ChibiBodyMeshes.BuildSwordBlade(), _steel, Vector3.Zero);
        _phantomBlade = new PhantomBlade3D { Name = "PhantomBlade" };
        _sword.AddChild(_phantomBlade);
        _bladeGlowMaterial.VertexColorUseAsAlbedo = false;
        _bladeGlowMaterial.Grow = true;
        _bladeGlowMaterial.GrowAmount = 0.02f;
        _glowPart = _swordBlade;
        SetSwordScale(1f);
        AddBow();
        AddStaff();
        SetWeapon(WeaponKind.Greatsword);
        _slash = new SlashArc3D { Name = "SlashArc", Position = Vector3.Up * SwingCenterY };
        AddChild(_slash);
        _afterSlash = new SlashArc3D { Name = "AfterSlashArc", Position = _slash.Position };
        AddChild(_afterSlash);
        _aura = new Aura3D { Name = "Aura" };
        AddChild(_aura);
        _meditationAura = new Aura3D { Name = "MeditationAura", Size = new Vector3(1.75f, 2.1f, 1.75f), CenterY = 0.8f };
        AddChild(_meditationAura);
        _aimGuide = new AimGuide3D { Name = "AimGuide" };
        AddChild(_aimGuide);
        _chargeView = new SkillCharge3D { Name = "SkillCharge" };
        AddChild(_chargeView);
        _shadow = new DropShadow3D { Name = "DropShadow" };
        AddChild(_shadow);
        _boxes = new CombatBoxView3D { Name = "CombatBoxes", Visible = false };
        AddChild(_boxes);

        // 宙返りやダウンで傾かないよう、姿勢ではなくルートに付ける。
        _nameTag = new Label3D
        {
            Name = "NameTag",
            Position = Vector3.Up * NameTagHeight,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 44,
            OutlineSize = 14,
            PixelSize = 0.005f,
            Visible = false,
        };
        AddChild(_nameTag);
    }

    /// <summary>頭上に出すプレイヤーの名前。null なら何も出さない。</summary>
    /// <param name="row">何段目に出すか。並んで立っても名前が重ならないよう、プレイヤーごとにずらす。</param>
    public void SetNameTag(string? text, Color color, int row = 0)
    {
        _nameTag.Position = Vector3.Up * (NameTagHeight + (row * NameTagRowHeight));
        _nameTag.Visible = text is not null;
        _nameTag.Text = text ?? string.Empty;
        ViewParts.FitFocus(_nameTag);
        _nameTag.Modulate = color;
    }

    /// <summary>武器のモデルを持ち替える。出している途中の動きは打ち切る。</summary>
    public void SetWeapon(WeaponKind weapon)
    {
        _ownWeapon = weapon;
        ShowWeapon(weapon);
        _drawnRemaining = 0f;
        _bladeGlow = 0f;
        _action = default;
        _acting = false;

        // 一時停止中のオプション画面で持ち替えても、すぐ手に持った姿で見えるようにする。
        SnapHeldWeapon();
        UpdateRig(0f);
    }

    /// <summary>手に持って見せる武器だけを差し替える。体の動きは打ち切らない。</summary>
    private void ShowWeapon(WeaponKind weapon)
    {
        _glowPart.MaterialOverlay = null;
        Weapon = weapon;
        _glowPart = weapon switch
        {
            WeaponKind.Bow => _bowMesh,
            WeaponKind.Staff => _staffHead,
            _ => _swordBlade,
        };
        _sword.Visible = weapon == WeaponKind.Greatsword;
        _bow.Visible = weapon == WeaponKind.Bow;
        _staff.Visible = weapon == WeaponKind.Staff;
        _rig.SetWeaponGrip(HeldWeaponPose.GetSide(weapon), twoHanded: weapon != WeaponKind.Staff);

        // 前の武器の向きと大きさからは繋がらないので、提げた形へ直接移す。手の位置は滑らかに戻す。
        _heldRotation = GetHeldRotation();
        _heldScale = GetHeldScale();
    }

    /// <summary>
    /// 出している技に合う武器を見せる。別の職業のスキルの間はその職業の武器に持ち替え、構えを解いたら自分の武器へ戻す。
    /// 武器を提げたまま足で戦う技では持ち替えない。
    /// </summary>
    private void UpdateShownWeapon(MoveId activeMove)
    {
        var weapon = _acting && _action.Hold != WeaponHold.Carried && SkillTable.FindWeapon(activeMove) is { } skillWeapon ? skillWeapon : _ownWeapon;
        if (weapon != Weapon && (_acting || _drawnRemaining <= 0f))
        {
            ShowWeapon(weapon);
        }
    }

    private void AddBow()
    {
        _bow = new Node3D { Name = "Bow" };
        _pose.AddChild(_bow);
        _bowMesh = AddMesh(_bow, "Mesh", WeaponMeshes.BuildBow(), _steel, Vector3.Zero);
        var cord = WeaponMeshes.BuildBowString();
        _bowUpperString = AddMesh(_bow, "UpperString", cord, _steel, Vector3.Zero);
        _bowLowerString = AddMesh(_bow, "LowerString", cord, _steel, Vector3.Zero);
        _nockedArrow = AddMesh(_bow, "NockedArrow", WeaponMeshes.BuildArrow(new Color("dfe9f2"), new Color("7fd6a2")), _steel, Vector3.Zero);
        SetBowPull(0f);
    }

    private void AddStaff()
    {
        _staff = new Node3D { Name = "Staff" };
        _pose.AddChild(_staff);
        _staffShaft = AddMesh(_staff, "Shaft", WeaponMeshes.BuildStaffShaft(), _steel, Vector3.Zero);
        _staffHead = AddMesh(_staff, "Head", WeaponMeshes.BuildStaffHead(), _steel, Vector3.Zero);
    }

    /// <summary>着せ替える。動作の途中でも、姿勢を保ったまま見た目だけが変わる。</summary>
    public void ApplyAppearance(ChibiAppearance appearance)
    {
        _rig.ApplyAppearance(appearance);
        if (_drawnRemaining <= 0f)
        {
            // 手袋の大きさで、握る位置が変わる。
            PlaceHeldWeapon();
        }

        if (_weaponSkin == appearance.WeaponSkin)
        {
            return;
        }

        _weaponSkin = appearance.WeaponSkin;
        _swordHilt.Mesh = ChibiBodyMeshes.BuildSwordHilt(_weaponSkin);
        _swordBlade.Mesh = ChibiBodyMeshes.BuildSwordBlade(_weaponSkin);
        _bowMesh.Mesh = WeaponMeshes.BuildBow(_weaponSkin);
        _bowUpperString.Mesh = _bowLowerString.Mesh = WeaponMeshes.BuildBowString(_weaponSkin);
        _staffShaft.Mesh = WeaponMeshes.BuildStaffShaft(_weaponSkin);
        _staffHead.Mesh = WeaponMeshes.BuildStaffHead(_weaponSkin);
    }

    /// <summary>体と武器を、デジタル転送のように乱す。1 で完全に消え、0 で元に戻る。<see cref="Render"/> の後に呼ぶ。</summary>
    /// <param name="time">乱れを動かす時刻(秒)。</param>
    public void SetGlitch(float amount, float time)
    {
        if (amount <= 0f && _glitch <= 0f)
        {
            return;
        }

        _glitch = amount;
        _rig.SetGlitch(amount, time);
        LowPolyShader.SetGlitch(_steel, amount, time, _rig.GlobalPosition);

        // 体と一緒に消えない、足元の影と刃の光は先に引っ込める。
        _shadow.Visible = amount < 0.5f;
        if (amount > 0f)
        {
            _glowPart.MaterialOverlay = null;
        }
    }

    /// <summary>位置リセット時など、補間せずに見た目を初期化する。</summary>
    public void Snap(in FighterState state)
    {
        _yaw = GetFacingYaw(state.Facing, TowardCameraDegrees);
        _lean = 0f;
        _stretch = 1f;
        _impact = 0f;
        _heat = 0f;
        _flash = 0f;
        _runCycle = 0f;
        _runWeight = 0f;
        _dashWeight = 0f;
        _calm = 1f;
        _body = BodyPose.Idle;
        _crouch = 0f;
        _crouchSpeed = 0f;
        _flipRemaining = 0f;
        _drawnRemaining = 0f;
        _bladeGlow = 0f;
        _action = default;
        _acting = false;
        _locomotion = state.Locomotion;
        _grounded = state.Grounded;
        _swingsPhantom = false;
        _phantomScale = HeldPhantomScale;
        _phantomBlade.Clear();
        ShowWeapon(_ownWeapon);
        SnapHeldWeapon();
        Charge = 0f;
        _chargeView.Clear();
        _aimGuide.Clear();
        _rig.Snap();
    }

    /// <summary>Simの1ティックで起きた出来事を演出に反映する。</summary>
    public void OnEvents(FighterEvents events)
    {
        if ((events & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed)) != 0)
        {
            _flash = 1f;
        }

        // 着地と同時に跳び直しても、宙返りは必ず打ち切る。技を出したとき・被弾したときも同じ。
        if ((events & (FighterEvents.Landed | FighterEvents.AttackStarted | FighterEvents.HitReceived)) != 0)
        {
            _flipRemaining = 0f;
        }

        // 同じティックに重なったときは、三角飛び > ジャンプ > 着地 > ダッシュ の順に優先する。
        if ((events & FighterEvents.Landed) != 0)
        {
            // 着地した瞬間に足を床へ着け、腰の沈み込みを膝で受け止めさせる。
            _body = BodyPose.Lerp(_body, BodyPose.Idle, 0.65f);
        }

        if ((events & FighterEvents.ReverseJumped) != 0)
        {
            _impact = 0.25f;
            _flipRemaining = FlipDuration;
        }
        else if ((events & FighterEvents.Jumped) != 0)
        {
            _impact = 0.22f;
        }
        else if ((events & FighterEvents.FastFallLanded) != 0)
        {
            // 急降下中の縦伸びが残っていると潰れが打ち消されるので、伸びごと潰れた形へ切り替える。
            _stretch = 0.96f;
            _impact = -0.22f;
            StartCrouch(FastLandingCrouch, FastCrouchRate);
        }
        else if ((events & FighterEvents.Landed) != 0)
        {
            _impact = -0.16f;
            StartCrouch(LandingCrouch, CrouchRate);
        }
        else if ((events & FighterEvents.DashStarted) != 0)
        {
            _impact = 0.11f;
        }
    }

    /// <summary>腰を沈ませ始める。膝が最も深く曲がったとき、ちょうど <paramref name="depth"/> だけ下がる。</summary>
    private void StartCrouch(float depth, float rate)
    {
        _crouchRate = rate;
        _crouchSpeed = (depth - (_crouch * 0.5f)) * Mathf.E * rate;
    }

    public void Render(in FighterState previous, in FighterState current, float alpha, Stage3D stage, FighterSpec spec, float delta)
    {
        var s = Mathf.Lerp(previous.S, current.S, alpha);
        var y = Mathf.Lerp(previous.Y, current.Y, alpha);

        UpdatePose(current, spec, delta);
        UpdateSwing(previous, current, alpha, spec, delta);
        UpdateShownWeapon(current.ActiveMove);
        UpdatePhantomBlade(current, delta);
        UpdateGlow(current, delta);
        UpdateCharge(current, spec, delta);
        UpdateAimGuide(previous, current, alpha, spec, delta);

        // 常に +s 向きを基準に置き、振り向きはカメラ側を通るヨー回転で表す。
        Transform = stage.SampleTransform(s, y, 1, current.DepthLane);
        var scaleY = Mathf.Max(_stretch + _impact, 0.3f);
        var scaleXZ = 1f / Mathf.Sqrt(scaleY);
        var upright = new Basis(Vector3.Up, _yaw + _action.Spin) * new Basis(Vector3.Right, _lean);
        var flip = GetFlipAngle() + _action.Flip;
        var rotation = upright * new Basis(Vector3.Right, flip);
        var rollLift = _action.RollsOut && (_acting || current.Grounded) ? RollLift * (1f - Mathf.Cos(flip)) * 0.5f : 0f;

        // 原点は足元なので、宙返り中は体の中心が動かないように位置をずらす。
        var pivot = Vector3.Up * (FlipPivotY * scaleY);
        var leanPivot = Vector3.Up * (LeanPivotY * _body.Plant * scaleY);
        var origin = leanPivot - (upright * leanPivot) + (upright * pivot) - (rotation * pivot)
            + (Vector3.Up * ((LyingLift * _body.Lying) + _action.Lift + rollLift))
            + GetHitstopShake(current, current.IsReacting ? 0.07f : 0.015f);
        _pose.Transform = new Transform3D(rotation.ScaledLocal(new Vector3(scaleXZ, scaleY, scaleXZ)), origin);
        if (current.ActiveMove == MoveId.SkillGrandCross)
        {
            var lineYaw = new Basis(Vector3.Up, current.Facing < 0 ? Mathf.Pi : 0f);
            var slashLean = _afterSlash.Visible ? new Basis(Vector3.Right, _lean) : Basis.Identity;
            _slash.Transform = new Transform3D(lineYaw * slashLean * _slash.Basis, Vector3.Up * SwingCenterY);
            _afterSlash.Transform = new Transform3D(lineYaw * _afterSlash.Basis, Vector3.Up * SwingCenterY);
        }
        else
        {
            _slash.Transform = _pose.Transform * new Transform3D(_slash.Basis, Vector3.Up * SwingCenterY);
            _afterSlash.Transform = _pose.Transform * new Transform3D(_afterSlash.Basis, Vector3.Up * SwingCenterY);
        }

        UpdateRig(delta);
        _rig.UpdateExpression(current.ActiveMove != MoveId.None, current.IsReacting, delta);
        _shadow.Update(stage, s, y, current.DepthLane);
        _boxes.Update(current, spec);
    }

    /// <summary>急降下・被弾を体の発光で、スーパーアーマーを赤い輪郭線とオーラで、無敵をオーラで示す。</summary>
    private void UpdateGlow(in FighterState state, float delta)
    {
        _flash = Mathf.Lerp(_flash, 0f, Damp(12f, delta));
        var superArmor = state.IsSuperArmor;

        // カウンター判定中は水色のアウトラインで示す。
        var countering = state.ActiveMove == MoveId.SkillCounter && state.MoveTick is >= 7 and <= 36 && !state.CounterTriggered;
        _rig.SetGlow(FastFallColor, _heat, HitColor, _flash);
        var outline = superArmor || countering ? 1f : 0f;
        var outlineColor = countering ? new Color("5ae0ff") : (Color?)null;
        _rig.SetOutline(outline, outlineColor);
        LowPolyShader.SetOutline(_steel, outline, color: outlineColor);

        // SA・無敵の球体オーラは出さない。SAは赤い輪郭線だけで示す。
        _aura.Render(SuperArmorColor, 0f, delta);
        _meditationAura.Render(MeditationColor, state.IsMeditating ? 0.6f : 0f, delta);
    }

    /// <summary>幻影の剣を、効果が続く間だけ大剣に重ねる。切れる前は明滅させる。</summary>
    private void UpdatePhantomBlade(in FighterState state, float delta)
    {
        if (!_acting)
        {
            _swingsPhantom = false;
            _phantomScale = Mathf.Lerp(_phantomScale, HeldPhantomScale, Damp(LowerSharpness, delta));
        }

        var fading = !_swingsPhantom && state.PhantomBladeTimer is > 0 and < PhantomWarningTicks;
        var strength = fading ? 0.6f + (0.4f * Mathf.Sin(state.PhantomBladeTimer * 0.45f)) : 1f;
        _phantomBlade.Render(_swingsPhantom || state.HasPhantomBlade, strength, _swingsPhantom ? _swing.Color : PhantomColor, delta);
    }

    /// <summary>レールスティンガーを引き絞っている間だけ、矢の飛ぶ向きを線で示す。</summary>
    private void UpdateAimGuide(in FighterState previous, in FighterState current, float alpha, FighterSpec spec, float delta)
    {
        // 溜めのティック数は放った後も残るので、技が溜めの位置を過ぎたら消す。
        var move = current.ActiveMove == MoveId.BowSkillRailStinger ? spec.Moves[current.ActiveMove] : null;
        var aiming = move is not null && current.ChargeTicks > 0 && current.MoveTick <= move.ChargeHoldTick;
        var origin = move?.Projectile is { } shot ? new Vector3(0f, shot.OffsetY, -current.Facing * shot.OffsetS) : Vector3.Zero;
        _aimGuide.Render(aiming, origin, current.Facing, GetAimDegrees(previous, current, alpha), _swing.Color, delta);
    }

    private static float GetAimDegrees(in FighterState previous, in FighterState current, float alpha) =>
        previous.AttackInstanceId == current.AttackInstanceId
            ? Mathf.Lerp(previous.AimAngleDeg, current.AimAngleDeg, alpha)
            : current.AimAngleDeg;

    /// <summary>溜めの光と、溜めてから振り切るまでの刃の光を出す。</summary>
    private void UpdateCharge(in FighterState state, FighterSpec spec, float delta)
    {
        _chargeView.Render(_swing.Color, Charge, delta);

        var charged = state.ActiveMove != MoveId.None
            && spec.Moves[state.ActiveMove] is { SkillFreezeTicks: > 0 } move
            && state.MoveTick <= (move.SecondHitbox ?? move.Hitbox).EndTick;
        var target = Charge > 0f ? 0.2f + (0.6f * Charge) : charged ? 0.8f : 0f;
        _bladeGlow = Mathf.Lerp(_bladeGlow, target, Damp(18f, delta));
        var glowing = _bladeGlow > 0.02f;
        _glowPart.MaterialOverlay = glowing ? _bladeGlowMaterial : null;
        if (glowing)
        {
            _bladeGlowMaterial.AlbedoColor = _swing.Color with { A = _bladeGlow };
        }
    }

    /// <summary>進行方向への前宙の角度。勢いよく回り始め、ちょうど1周して 0 に戻る。</summary>
    private float GetFlipAngle()
    {
        var remaining = _flipRemaining / FlipDuration;
        return remaining > 0f ? -Mathf.Tau * (1f - (remaining * remaining)) : 0f;
    }

    private void UpdatePose(in FighterState state, FighterSpec spec, float delta)
    {
        _locomotion = state.Locomotion;
        _grounded = state.Grounded;
        var diving = state.ActiveMove != MoveId.None && spec.Moves[state.ActiveMove].IsDivingAt(state.MoveTick);
        var (leanDegrees, stretch) = state.Locomotion switch
        {
            FighterLocomotionState.Walk => (-10f, 1f),
            FighterLocomotionState.Dash => (-25f, 1f),
            FighterLocomotionState.Jump => (-6f, 1.12f),
            FighterLocomotionState.DashJump => (-28f, 1.12f),
            FighterLocomotionState.AirDash => (-38f, 1.08f),
            FighterLocomotionState.Fall => (state.DashMomentum ? -10f : 0f, 1.03f),
            FighterLocomotionState.FastFall => (state.DashMomentum ? -8f : 0f, 1.2f),
            FighterLocomotionState.Landing => (-4f, 0.97f),
            FighterLocomotionState.Attack when diving => (0f, 1.12f), // 傾きは UpdateSwing が決める。
            FighterLocomotionState.Hitstun => (34f, 0.92f),
            FighterLocomotionState.Launch => (65f, 1f),
            FighterLocomotionState.Down => (88f, 1f),
            FighterLocomotionState.Wakeup => (-20f, 0.96f),
            FighterLocomotionState.Roll => (40f, 0.92f),
            _ => (0f, 1f),
        };

        var pose = Damp(PoseSharpness, delta);
        _lean = Mathf.Lerp(_lean, Mathf.DegToRad(leanDegrees), pose);
        _stretch = Mathf.Lerp(_stretch, stretch, pose);
        _heat = Mathf.Lerp(_heat, state.IsFastFalling || diving ? 1f : 0f, pose);
        _impact = Mathf.Lerp(_impact, 0f, Damp(SquashRecoverySharpness, delta));
        _yaw = FixedYaw ?? Mathf.Lerp(_yaw, GetFacingYaw(state.Facing, TowardCameraDegrees), Damp(TurnSharpness, delta));

        _calm = Mathf.Lerp(_calm, state.Locomotion == FighterLocomotionState.Idle ? 1f : 0f, Damp(8f, delta));

        _flipRemaining = Mathf.Max(_flipRemaining - delta, 0f);

        // 宙返りは着地で打ち切るので、床の上で回っているのは前転斬りの続きだけ。回り切るまで足を床へ着けない。
        var rollingOut = _flipRemaining > 0f && state.Grounded;
        UpdateRun(state, rollingOut, delta);
        if (!_acting || _action.Body is null)
        {
            _body = BodyPose.Lerp(_body, rollingOut ? BodyPose.Tuck : BodyPose.Get(state), pose);
        }

        // 臨界減衰のばね。フレームレートによらず同じ深さまで沈んで戻る。
        var decay = Mathf.Exp(-_crouchRate * delta);
        var push = (_crouchSpeed + (_crouchRate * _crouch)) * delta;
        _crouchSpeed = (_crouchSpeed - (_crouchRate * push)) * decay;
        _crouch = (_crouch + push) * decay;
    }

    private void UpdateRun(in FighterState state, bool rollingOut, float delta)
    {
        var running = !rollingOut && state.Locomotion is FighterLocomotionState.Walk or FighterLocomotionState.Dash && state.VelS != 0f;
        if (running)
        {
            // 立ち止まった状態からは、片足がちょうど振り出される位置から始める。
            _runCycle = _runWeight < 0.02f ? 0.75f : Mathf.PosMod(_runCycle + (Mathf.Abs(state.VelS) * 0.35f * delta), 1f);
            _dashWeight = Mathf.Lerp(_dashWeight, state.Locomotion == FighterLocomotionState.Dash ? 1f : 0f, _runWeight < 0.02f ? 1f : Damp(PoseSharpness, delta));
        }

        // 跳んだとき・技を出したときは走りの脚をすぐ消し、立ち止まるときは一歩ぶん余韻を残す。
        var sharpness = running ? 24f : state.Locomotion == FighterLocomotionState.Idle ? 14f : 30f;
        _runWeight = Mathf.Lerp(_runWeight, running ? 1f : 0f, Damp(sharpness, delta));
    }

    /// <summary>技の経過ティックから、大剣の角度・体の傾き・斬撃の弧を決める。</summary>
    private void UpdateSwing(in FighterState previous, in FighterState current, float alpha, FighterSpec spec, float delta)
    {
        if (current.ActiveMove == MoveId.None)
        {
            // 構えの途中で技が打ち切られたら（台への着地・段差からの落下など）、後ろへ引いた刃を残さずすぐ提げ直す。
            _drawnRemaining = _windingUp ? 0f : Mathf.Max(_drawnRemaining - delta, 0f);
            _slash.Visible = false;
            _afterSlash.Visible = false;
            Charge = 0f;
            if (_acting && _action.RollsOut && current is { Grounded: true, IsReacting: false })
            {
                RollOut();
            }

            _acting = false;
            _action = _action with { Spin = 0f, Flip = 0f, Lift = 0f, Pull = 0f };
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        var sameAttack = previous.AttackInstanceId == current.AttackInstanceId;
        var time = Mathf.Lerp(sameAttack ? previous.MoveTick : 0f, current.MoveTick, alpha);

        // 1段目の判定が消えたら、2段目の構えへ移る。
        var secondSwing = move.SecondHitbox is not null && time > move.Hitbox.EndTick;
        var hitbox = secondSwing ? move.SecondHitbox!.Value : move.Hitbox;
        _swing = SwingPose.Get(move, secondSwing ? 1 : 0);
        var progress = _swing.GetProgress(hitbox, time, secondSwing ? move.Hitbox.EndTick : 0f);
        _swordAngle = _swing.GetAngle(progress);
        _swordRollDegrees = _swing.RollDegrees;
        Charge = MoveCue.GetCharge(move, time);
        if (secondSwing)
        {
            // 1段目を振り切った位置から、頭上を通して大上段へ担ぎ直す。
            var opening = SwingPose.Get(move);
            var recover = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((time - move.Hitbox.EndTick) / RecoverTicks, 0f, 1f));
            _swordAngle = Mathf.Lerp(opening.GetAngle(1f), _swordAngle, recover);
            _swordRollDegrees = Mathf.Lerp(opening.RollDegrees, _swordRollDegrees, recover);
        }

        _swordAngle += Mathf.Sin(Time.GetTicksMsec() * 0.09f) * ChargeTremble * Charge;
        _acting = true;
        var elapsed = Mathf.Lerp(sameAttack ? previous.StateTicks + 1 : 0f, current.StateTicks + 1, alpha);
        _action = ActionPose.Get(move, time, elapsed, progress, secondSwing ? 1 : 0, current.Grounded);
        _action = _action with { Aim = _action.Aim + Mathf.DegToRad(GetAimDegrees(previous, current, alpha)) };
        if (_action.Body is { } body)
        {
            _body = BodyPose.Lerp(_body, body, Damp(ActionSharpness, delta));
        }

        _drawnRemaining = _action.Hold == WeaponHold.Carried ? 0f : ReadyDelay;
        _windingUp = progress < 0f;
        _lean = _swing.GetLean(progress);

        // 刃先と弧の届く距離を、攻撃判定の先端に合わせる。X系とスキルはさらに大きく描いて重さを見せる。
        _swordScale = Mathf.Clamp(SwingPose.GetReach(hitbox) - SwingHandRadius, 1f, 1.5f) * _swing.SwordScale;

        // 幻影の剣は、広がった判定の先端まで伸ばす。斬撃の弧も同じ大きさで描く。
        var arcHitbox = current.HasPhantomBlade ? CombatBox.ApplyPhantomBlade(hitbox) : hitbox;
        _swingsPhantom = secondSwing && move.Evolution == SkillEvolution.GiganticSlash;
        if (_swingsPhantom || current.HasPhantomBlade)
        {
            _phantomScale = Mathf.Clamp(SwingPose.GetReach(arcHitbox) - SwingHandRadius, HeldPhantomScale, MaxPhantomScale);
        }

        if (_swing.ShowsArc)
        {
            // 判定は切っ先より先まで届くが、弧まで伸ばすと剣から離れて見えるので、幻影の剣の切っ先で止める。
            var arc = current.HasPhantomBlade ? _swing with { MaxArcReach = Mathf.Min(_swing.MaxArcReach, SwingHandRadius + _phantomScale) } : _swing;
            arc.DrawArc(_slash, arcHitbox, time, progress, hitbox.IsActiveAt(current.MoveTick));
        }
        else
        {
            _slash.Visible = false;
        }

        var showsCross = secondSwing && MoveCue.HasRecharge(move) && current.MoveTick <= hitbox.EndTick;
        _afterSlash.Visible = showsCross;
        if (showsCross)
        {
            // 溜めている間は1段目の残光を細く残し、溜まるにつれて再び燃え上がらせる。
            var opening = SwingPose.Get(move);
            var ember = Charge > 0f ? 0.3f + (0.4f * Charge) : opening.HeldArc;
            (opening with { HeldArc = ember }).DrawArc(_afterSlash, move.Hitbox, time, 1f, hitActive: true);
        }
    }

    /// <summary>前転斬りで着地したとき、今の向きから続けて1周の残りを回り切らせる。</summary>
    private void RollOut()
    {
        // GetFlipAngle の角度が、今の角度とちょうど繋がる残り秒数にする。
        var turned = Mathf.PosMod(-_action.Flip, Mathf.Tau) / Mathf.Tau;
        _flipRemaining = FlipDuration * Mathf.Sqrt(1f - turned);
        _body = BodyPose.Tuck;
    }

    /// <summary>手足・頭の姿勢を決めてリグへ渡す。武器は、技の間は振りに手を合わせ、それ以外は手に武器を合わせる。</summary>
    private void UpdateRig(float delta)
    {
        var resting = GetLocomotionPose();
        if (_acting)
        {
            resting = resting with { TorsoTwist = _action.Twist };
        }

        if (_drawnRemaining > 0f)
        {
            _rig.ApplyPose(
                Weapon switch
                {
                    WeaponKind.Bow => AimBow(resting),
                    WeaponKind.Staff => SwingStaff(resting),
                    _ => SwingSword(resting),
                },
                delta);

            _rig.AlignGrip(HeldWeapon.Basis.Y);

            // 提げ直すときに飛ばないよう、今の手と武器の向きを覚えておく。
            _leftHandOffset = _rig.GetRestingHand(-1) - resting.LeftHand;
            _rightHandOffset = _rig.GetRestingHand(1) - resting.RightHand;
            _heldRotation = NormalizeSafely((new Basis(Vector3.Right, _lean) * HeldWeapon.Basis.Orthonormalized()).GetRotationQuaternion());
            _heldScale = Weapon == WeaponKind.Greatsword ? _swordScale : HeldWeapon.Scale.X;
            return;
        }

        var lower = Damp(LowerSharpness, delta);
        _leftHandOffset = _leftHandOffset.Lerp(Vector3.Zero, lower);
        _rightHandOffset = _rightHandOffset.Lerp(Vector3.Zero, lower);
        _heldRotation = NormalizeSafely(NormalizeSafely(_heldRotation).Slerp(GetHeldRotation(), lower));
        _heldScale = Mathf.Lerp(_heldScale, GetHeldScale(), lower);
        _rig.ApplyPose(
            resting with { LeftHand = resting.LeftHand + _leftHandOffset, RightHand = resting.RightHand + _rightHandOffset }, delta);
        PlaceHeldWeapon();
        _rig.AlignGrip(HeldWeapon.Basis.Y);
    }

    private Node3D HeldWeapon => Weapon switch
    {
        WeaponKind.Bow => _bow,
        WeaponKind.Staff => _staff,
        _ => _sword,
    };

    private float GetHeldScale() => Weapon switch
    {
        WeaponKind.Bow => HeldBowScale,
        WeaponKind.Staff => 1f,
        _ => HeldSwordScale,
    };

    /// <summary>提げた武器の向き。走っている間は、腕の振りと腰の弾みに合わせて揺らす。</summary>
    private Quaternion GetHeldRotation()
    {
        var held = FixedYaw is null ? HeldWeaponPose.Get(Weapon, _locomotion) : HeldWeaponPose.GetShowcase(Weapon);
        var swing = Mathf.Cos(_runCycle * Mathf.Tau) * HeldWeaponPose.GetSide(Weapon);
        var bounce = Mathf.Sin(_runCycle * 2f * Mathf.Tau);
        var sway = _runWeight * ((swing * Mathf.Lerp(7f, 13f, _dashWeight)) + (bounce * Mathf.Lerp(3f, 5f, _dashWeight)));
        return NormalizeSafely((held with { Degrees = held.Degrees + sway }).ToBasis(Weapon).GetRotationQuaternion());
    }

    /// <summary>
    /// 長さを1に揃える。<see cref="Quaternion.Slerp"/> は、わずかな誤差でも長さが1から外れていると例外を投げる。
    /// 長さがほぼ 0 か、数値が壊れていて向きが決まらなければ、回転なしにする。
    /// </summary>
    private static Quaternion NormalizeSafely(Quaternion rotation)
    {
        var lengthSquared = rotation.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > 1e-8f ? rotation.Normalized() : Quaternion.Identity;
    }

    /// <summary>補間せずに、武器を提げた持ち方へ切り替える。</summary>
    private void SnapHeldWeapon()
    {
        _heldRotation = GetHeldRotation();
        _heldScale = GetHeldScale();
        _leftHandOffset = Vector3.Zero;
        _rightHandOffset = Vector3.Zero;
    }

    /// <summary>提げた武器の握りを、手のひらの中心に合わせる。</summary>
    private void PlaceHeldWeapon()
    {
        var palm = _rig.GetPalm(HeldWeaponPose.GetSide(Weapon));
        var basis = new Basis(Vector3.Right, -_lean) * new Basis(_heldRotation);

        // 握りから -Y の端・+Y の端までの長さ。
        var (gripY, tip, butt) = Weapon switch
        {
            WeaponKind.Bow => (0f, 0.53f, 0.53f),
            WeaponKind.Staff => (WeaponMeshes.StaffGripY, 0.78f, 0.32f),
            _ => (ChibiBodyMeshes.SwordGripY, ChibiBodyMeshes.SwordGripY - ChibiBodyMeshes.SwordTipY, 0f),
        };
        if (_grounded || _flipRemaining <= 0f)
        {
            // 幻影の剣を纏っている間は、その切っ先が床へ埋まらない角度まで起こす。
            var reach = Weapon == WeaponKind.Greatsword ? Mathf.Lerp(_heldScale, Mathf.Max(_phantomScale, _heldScale), _phantomBlade.Power) : _heldScale;
            basis = LiftOffGround(basis, palm, tip * reach, butt * _heldScale);
        }

        HeldWeapon.Transform = new Transform3D(basis.Scaled(Vector3.One * _heldScale), palm - (basis.Y * (gripY * _heldScale)));
        if (Weapon == WeaponKind.Bow)
        {
            SetBowPull(0f);
        }
        else if (Weapon == WeaponKind.Greatsword)
        {
            SetSwordScale(_heldScale);
        }
    }

    /// <summary>武器の端が床へめり込むときだけ、握りを支点に、床へ触れない角度まで起こす。</summary>
    private Basis LiftOffGround(Basis basis, Vector3 palm, float tip, float butt)
    {
        var toWorld = _pose.Transform.Basis.Orthonormalized();
        // 大剣は、刃の面が立っているほど下の刃先が低くなる。
        var halfWidth = Weapon == WeaponKind.Greatsword ? 0.12f * _heldScale * Mathf.Abs((toWorld * basis.X).Y) : 0f;
        var height = Mathf.Max((_pose.Transform * palm).Y - GroundClearance - halfWidth, 0f);
        var axis = toWorld * -basis.Y;
        var lowest = axis.Y < 0f ? -height / tip : height / Mathf.Max(butt, 0.01f);
        if (Mathf.Abs(axis.Y) <= Mathf.Abs(lowest))
        {
            return basis;
        }

        // 真下を向いているときも前後へ急に跳ねないよう、体の外側へ逃がす。
        var side = HeldWeaponPose.GetSide(Weapon) * Mathf.Sign(-axis.Y);
        var outward = (toWorld * (Vector3.Right * side)) with { Y = 0f };
        var flat = ((axis with { Y = 0f }) + (outward * 0.3f * (Mathf.Abs(axis.Y) - Mathf.Abs(lowest)))).Normalized();
        var lifted = (flat * Mathf.Sqrt(1f - (lowest * lowest))) + (Vector3.Up * lowest);
        var turn = new Basis(new Quaternion(axis.Normalized(), lifted.Normalized()));
        return toWorld.Transposed() * turn * toWorld * basis;
    }

    /// <summary>大剣を両手で振る姿勢。</summary>
    private ChibiPose SwingSword(in ChibiPose pose)
    {
        var overhead = Mathf.Max(Mathf.Sin(_swordAngle), 0f);
        var center = new Vector3(SwingSideOffset + (OverheadSideOffset * overhead), SwingCenterY, 0f);
        _sword.Transform = GetSwungWeapon(
            _swordAngle, _swordRollDegrees, center, SwingHandRadius, ChibiBodyMeshes.SwordGripY, _swordScale, out var hand, out var blade);

        SetSwordScale(_swordScale);

        // 両手で柄を握る。上半身は、手のある側へひねる。足の踏ん張りは BodyPose が決める。
        return pose with
        {
            RightHand = hand + (blade * 0.05f),
            LeftHand = hand - (blade * 0.06f),
            Gripping = true,
            TorsoTwist = Mathf.Clamp(-hand.Z, -0.25f, 0.25f) * 1.5f,
        };
    }

    /// <summary>杖を右手で振る姿勢。唱えている間は、空いた左手も前へかざす。</summary>
    private ChibiPose SwingStaff(in ChibiPose pose)
    {
        // 頭上を通る間は、大きな頭と帽子を避けて外へ逃がす。
        var overhead = Mathf.Max(Mathf.Sin(_swordAngle), 0f);
        var center = new Vector3(0.09f + (0.17f * overhead), 0.79f, 0f);
        _staff.Transform = GetSwungWeapon(
            _swordAngle, _swordRollDegrees, center, StaffHandRadius, WeaponMeshes.StaffGripY, 1f, out var hand, out _);
        return pose with
        {
            RightHand = hand,
            LeftHand = _swing.ShowsArc ? new Vector3(-0.2f, 0.78f, -0.12f) : new Vector3(-0.13f, 0.84f, -0.24f),
            Gripping = true,
            TorsoTwist = Mathf.Clamp(-hand.Z, -0.25f, 0.25f) * 2f,
        };
    }

    /// <summary>左手で弓を狙う向きへ突き出し、右手で弦を引く姿勢。</summary>
    private ChibiPose AimBow(in ChibiPose pose)
    {
        var direction = new Vector3(0f, Mathf.Sin(_action.Aim), -Mathf.Cos(_action.Aim));
        var center = new Vector3(0.02f, AimCenterY, -0.02f);
        var bowHand = center + (direction * BowHandReach);
        _bow.Transform = new Transform3D(
            new Basis(Vector3.Right, (-direction).Cross(Vector3.Right), -direction).Scaled(Vector3.One * DrawnBowScale), bowHand);
        SetBowPull(_action.Pull);

        // 放した瞬間は、弦を引いていた手が反動で後ろへ流れる。
        var pullHand = _action.Pull > 0f
            ? bowHand - (direction * ((WeaponMeshes.BowTip.Z + (BowPullLength * _action.Pull)) * DrawnBowScale))
            : center - (direction * 0.1f) + new Vector3(0.14f, 0f, 0f);
        return pose with { LeftHand = bowHand, RightHand = pullHand, Gripping = true, TorsoTwist = -0.55f };
    }

    /// <summary>弦を引いた形にする。引いている間だけ、つがえた矢を見せる。</summary>
    private void SetBowPull(float pull)
    {
        var tip = WeaponMeshes.BowTip;
        var nock = new Vector3(0f, 0f, tip.Z + (BowPullLength * pull));
        StretchString(_bowUpperString, tip, nock);
        StretchString(_bowLowerString, tip with { Y = -tip.Y }, nock);
        _nockedArrow.Visible = pull > 0.02f;
        _nockedArrow.Position = nock;

        static void StretchString(MeshInstance3D cord, Vector3 from, Vector3 to)
        {
            var along = to - from;
            cord.Transform = new Transform3D(new Basis(Vector3.Right, along, Vector3.Right.Cross(along.Normalized())), from);
        }
    }

    /// <summary>大剣全体の倍率に対して、柄だけを握れる太さに抑える。余った長さは刃が受け持ち、切っ先の位置は変えない。</summary>
    private void SetSwordScale(float scale)
    {
        const float GripToGuard = ChibiBodyMeshes.SwordGripY - ChibiBodyMeshes.SwordGuardY;
        const float GuardToTip = ChibiBodyMeshes.SwordGuardY - ChibiBodyMeshes.SwordTipY;
        var hilt = Mathf.Min(MaxHiltScale / scale, 1f);
        var guard = ChibiBodyMeshes.SwordGripY - (GripToGuard * hilt);
        _swordHilt.Transform = new Transform3D(Basis.FromScale(Vector3.One * hilt), Vector3.Up * ChibiBodyMeshes.SwordGripY);
        _swordBlade.Transform = new Transform3D(
            Basis.FromScale(Vector3.One * ((guard - ChibiBodyMeshes.SwordTipY) / GuardToTip)), Vector3.Up * guard);

        // 幻影の剣は、大剣と同じ鍔から生やし、全体の倍率によらず決めた長さまで伸ばす。
        var phantomTip = ChibiBodyMeshes.SwordGripY - ((GripToGuard + GuardToTip) * _phantomScale / scale);
        _phantomBlade.Transform = new Transform3D(Basis.FromScale(Vector3.One * ((guard - phantomTip) / GuardToTip)), Vector3.Up * guard);
    }

    /// <summary>状態ごとの姿勢に走りの動きと着地の沈み込みを重ね、床に着けた足をリグの座標へ直す。</summary>
    private ChibiPose GetLocomotionPose()
    {
        var run = GetRunPose();
        var body = BodyPose.Lerp(_body, run, _runWeight);

        // 着地と溜めでは、腰を真下へ落として膝で受け止め、上体を前へかがめて両手を広げる。
        var crouch = (_crouch + (ChargeCrouch * Charge)) * _body.Plant;
        var hip = body.Hip + new Vector3(0f, -crouch, crouch * 0.25f);
        hip.Y = Mathf.Max(hip.Y, -MaxHipDrop);
        var arms = crouch * new Vector3(0.35f, 0.25f, -0.2f);
        var spread = crouch * 0.18f;

        return new ChibiPose(
            Hip: hip,
            // 走りの前傾に重なるときは、頭が床へ着かないようかがみを弱める。
            TorsoPitch: body.TorsoPitch - (crouch * Mathf.Lerp(1.5f, 0.5f, _runWeight)),
            TorsoTwist: _runWeight * Mathf.Cos(_runCycle * Mathf.Tau) * Mathf.Lerp(0.26f, 0.48f, _dashWeight),
            LeftHand: body.LeftHand + hip + (arms with { X = -arms.X }),
            RightHand: body.RightHand + hip + arms,
            Gripping: false,
            LeftFoot: ToRig(body.LeftFoot + (Vector3.Left * spread), body.LeftFootPitch, body.Plant),
            RightFoot: ToRig(body.RightFoot + (Vector3.Right * spread), body.RightFootPitch, body.Plant),
            LeftFootPitch: body.LeftFootPitch - (_lean * body.Plant),
            RightFootPitch: body.RightFootPitch - (_lean * body.Plant),
            ToeOut: body.ToeOut,

            // 体が前傾しても顔は進行方向を向かせ、さらに首を振ってカメラへ顔を見せる。
            HeadPitch: -_lean * (_lean < 0f ? 0.82f : 0.75f),
            HeadYaw: FixedYaw is null ? Mathf.AngleDifference(_yaw, -Mathf.Pi * 0.5f) * HeadTurnRatio : 0f,
            Breath: _calm);
    }

    /// <summary>
    /// 足の位置をリグの座標にする。<paramref name="plant"/> が 1 なら、体の傾きや潰れによらず床の上に残す。
    /// </summary>
    private Vector3 ToRig(Vector3 foot, float pitch, float plant)
    {
        // つま先立ち・かかと立ちでは、床に着いている端を支点にして足を傾ける。
        var length = pitch < 0f ? -ToeLength : HeelLength;
        var tip = new Vector3(0f, 0f, length);
        var planted = foot + tip - (new Basis(Vector3.Right, pitch) * tip);
        var onGround = _pose.Transform.AffineInverse() * (new Basis(Vector3.Up, _yaw + _action.Spin) * planted);
        return foot.Lerp(onGround, plant);
    }

    /// <summary>走りの姿勢。接地した足を後ろへ送り、蹴った足はかかとを引き上げてから、膝を高く上げて前へ振り出す。</summary>
    private BodyPose GetRunPose()
    {
        var dash = _dashWeight;
        var (leftFoot, leftPitch) = GetRunFoot(-1, _runCycle);
        var (rightFoot, rightPitch) = GetRunFoot(1, Mathf.PosMod(_runCycle + 0.5f, 1f));

        // 腕は反対側の足と揃えて振る。腰は接地で深く沈み、蹴り出しで高く弾む。
        // 最も高くなるのは、両足が床を離れている間の真ん中。そこから次の足へ、軽く落ちて着く。
        var swing = Mathf.Cos(_runCycle * Mathf.Tau);
        var bounce = Mathf.Cos((_runCycle - Mathf.Lerp(0.43f, 0.395f, dash)) * 2f * Mathf.Tau);
        return new BodyPose
        {
            // 左右は、体重の乗っている足の側へ寄せる。
            Hip = new Vector3(
                -Mathf.Sin(_runCycle * Mathf.Tau) * Mathf.Lerp(0.014f, 0.01f, dash),
                Mathf.Lerp(-0.045f, -0.055f, dash) + (bounce * Mathf.Lerp(0.038f, 0.075f, dash)),
                0f),
            TorsoPitch = Mathf.Lerp(-0.05f, -0.1f, dash),
            LeftHand = GetRunHand(-1, -swing),
            RightHand = GetRunHand(1, swing),
            LeftFoot = leftFoot,
            RightFoot = rightFoot,
            LeftFootPitch = leftPitch,
            RightFootPitch = rightPitch,
            Plant = 1f,
        };
    }

    /// <param name="cycle">0 で前に着地し、1周して再び着地するまでの進み具合。</param>
    private (Vector3 Foot, float Pitch) GetRunFoot(int side, float cycle)
    {
        var dash = _dashWeight;
        var front = Mathf.Lerp(-0.25f, -0.36f, dash);
        var back = Mathf.Lerp(0.26f, 0.38f, dash);
        var stance = Mathf.Lerp(0.5f, 0.29f, dash);
        var x = side * Mathf.Lerp(0.138f, 0.132f, dash);
        if (cycle < stance)
        {
            var t = cycle / stance;
            return (new Vector3(x, 0f, Mathf.Lerp(front, back, t)), Mathf.Lerp(0.2f, Mathf.Lerp(-0.45f, -0.7f, dash), Mathf.SmoothStep(0f, 1f, t)));
        }

        var u = (cycle - stance) / (1f - stance);
        var height = Mathf.Lerp(0.16f, 0.28f, dash) * Mathf.Sin(Mathf.Pi * Mathf.Pow(u, 0.72f));
        var z = Mathf.Lerp(back, front, Mathf.SmoothStep(0f, 1f, u)) + (Mathf.Sin(u * Mathf.Pi) * (1f - u) * 0.08f * dash);
        var kick = Mathf.Lerp(-0.95f, -1.55f, dash);
        var pitch = u < 0.25f
            ? Mathf.Lerp(Mathf.Lerp(-0.45f, -0.7f, dash), kick, u / 0.25f)
            : Mathf.Lerp(kick, 0.2f, Mathf.SmoothStep(0.25f, 1f, u));
        return (new Vector3(x, height, z), pitch);
    }

    /// <summary>肘を曲げたまま振る手。前では拳を胸から顔の前へ振り上げ、後ろでは肘を背中側へ高く引く。腕が伸びきらない距離に収める。</summary>
    /// <param name="swing">1 で最も前、-1 で最も後ろ。</param>
    private Vector3 GetRunHand(int side, float swing)
    {
        var t = (swing + 1f) * 0.5f;
        var (back, front) = side == HeldWeaponPose.GetSide(Weapon)
            // 武器を持つ手は、武器が体や脚に当たらないよう外側で振る。
            ? (new Vector3(0.21f, 0.73f, 0.12f).Lerp(new Vector3(0.22f, 0.8f, 0.15f), _dashWeight),
                new Vector3(0.2f, 0.79f, -0.18f).Lerp(new Vector3(0.2f, 0.87f, -0.2f), _dashWeight))
            // 空いた手は思い切り振る。
            : (new Vector3(0.18f, 0.74f, 0.17f).Lerp(new Vector3(0.18f, 0.85f, 0.21f), _dashWeight),
                new Vector3(0.13f, 0.84f, -0.23f).Lerp(new Vector3(0.1f, 0.96f, -0.24f), _dashWeight));
        if (Weapon == WeaponKind.Staff && side > 0)
        {
            // 杖は前へ掲げるので、手を後ろまで引くと星の飾りが顔に重なる。
            back = new Vector3(0.21f, 0.71f, -0.02f);
        }

        var hand = back.Lerp(front, t) + new Vector3(Mathf.Sin(t * Mathf.Pi) * 0.02f, Mathf.Sin(t * Mathf.Pi) * -0.02f, 0f);
        return hand with { X = hand.X * side };
    }
}
