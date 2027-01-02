using System;
using Godot;

namespace Els.Game.Character;

/// <summary>1フレーム分の姿勢。手足の位置は足元を原点とするリグの座標で渡す（-Z が正面）。</summary>
/// <param name="Hip">立ち姿勢からの腰のずれ。下げると、足を残したまま膝が曲がる。</param>
/// <param name="TorsoPitch">腰から上を倒す角度（ラジアン、負で前へかがむ）。</param>
/// <param name="TorsoTwist">上半身をひねる角度（正で体の左を向く）。</param>
/// <param name="LeftHand">手首の位置。<paramref name="Gripping"/> のときは手のひらの中心。</param>
/// <param name="LeftFoot">靴底の位置。</param>
/// <param name="LeftFootPitch">つま先を上げる角度（ラジアン）。</param>
/// <param name="ToeOut">つま先を外へ開く角度（ラジアン）。</param>
/// <param name="HeadPitch">うなずきの角度（正で上を向く）。</param>
/// <param name="HeadYaw">首を振る角度（正で体の左を向く）。</param>
/// <param name="Breath">呼吸の大きさ（0〜1）。立ち止まっている間だけ 1 にして、肩と腰をはっきり上下させる。</param>
internal readonly record struct ChibiPose(
    Vector3 Hip,
    float TorsoPitch,
    float TorsoTwist,
    Vector3 LeftHand,
    Vector3 RightHand,
    bool Gripping,
    Vector3 LeftFoot,
    Vector3 RightFoot,
    float LeftFootPitch,
    float RightFootPitch,
    float ToeOut,
    float HeadPitch,
    float HeadYaw,
    float Breath);

/// <summary>
/// 約3.5頭身の着せ替えキャラ。<see cref="ChibiAppearance"/> から全部品のメッシュを作り、関節の階層に組み立てる。
/// 原点が足元、-Z が正面。帽子とアホ毛を除く頭頂は約1.32m、あごは約0.95m（腰を落とした待機の姿勢では約1.28m と約0.91m）。
/// </summary>
public partial class ChibiRig3D : Node3D
{
    /// <summary>立ち姿勢の腰の高さ。</summary>
    public const float HipY = 0.675f;

    private const float HipX = 0.06f;
    private const float ShoulderX = 0.07f;
    private const float ShoulderY = 0.213f;
    private const float NeckY = 0.257f;

    /// <summary>首の付け根から頭の中心まで。</summary>
    private const float HeadCenterY = 0.178f;

    /// <summary>頭・髪・帽子の拡大率。頭のメッシュは、あごから髪の頭頂まで約35cmで作ってある。</summary>
    private const float HeadScale = 1.04f;

    private const float BlinkDuration = 0.13f;

    private readonly ShaderMaterial _material = LowPolyShader.CreateMaterial(dimExempt: true);
    private readonly Random _random = new();
    private readonly HairSway _leftSway = new();
    private readonly HairSway _rightSway = new();

    private Node3D _hip = null!;
    private Node3D _torso = null!;
    private Node3D _head = null!;
    private Node3D _hatMount = null!;
    private MeshInstance3D _torsoMesh = null!;
    private MeshInstance3D _headMesh = null!;
    private MeshInstance3D _facePlate = null!;
    private MeshInstance3D _hatMesh = null!;
    private MeshInstance3D _hairLeft = null!;
    private MeshInstance3D _hairRight = null!;
    private Node3D _skirt = null!;
    private MeshInstance3D _skirtMesh = null!;
    private TwoBoneLimb _leftArm = null!;
    private TwoBoneLimb _rightArm = null!;
    private TwoBoneLimb _leftLeg = null!;
    private TwoBoneLimb _rightLeg = null!;
    private MeshInstance3D _leftHand = null!;
    private MeshInstance3D _rightHand = null!;
    private MeshInstance3D _leftShoe = null!;
    private MeshInstance3D _rightShoe = null!;

    /// <summary>開いた手と、武器を握った手のメッシュ。左手、右手の順。</summary>
    private readonly ArrayMesh[] _openHands = new ArrayMesh[2];
    private readonly ArrayMesh[] _fists = new ArrayMesh[2];
    private int _weaponSide;
    private bool _twoHanded;
    private bool _gripping;

    private FaceExpression? _shownExpression;
    private float _untilBlink = 3f;
    private float _breath;

    /// <summary>今の手のひらの中心（リグの座標）。腕が届かなかったときも、実際の手の位置を返す。持った物の柄をここに合わせる。</summary>
    /// <param name="side">左手は -1、右手は 1。</param>
    internal Vector3 GetPalm(int side) =>
        GetHand(side) * (Vector3.Down * ChibiBodyMeshes.GetPalmDistance(Appearance.Glove));

    /// <summary>今の手の位置を、<see cref="ChibiPose.LeftHand"/>・<see cref="ChibiPose.RightHand"/>（両手で握っていないとき）の値に直したもの。</summary>
    internal Vector3 GetRestingHand(int side) =>
        GetHand(side).Origin - (Vector3.Right * (side * ChibiBodyMeshes.GetHandClearance(Appearance.Glove)));

    private Transform3D GetHand(int side) => _hip.Transform * _torso.Transform * (side < 0 ? _leftHand : _rightHand).Transform;

    public ChibiAppearance Appearance { get; private set; } = ChibiPresets.Default;

    public override void _Ready()
    {
        FaceTextureGenerator.Preload();
        _hip = AddJoint(this, "Hip", new Vector3(0f, HipY, 0f));
        _torso = AddJoint(_hip, "Torso", Vector3.Zero);
        _torsoMesh = AddMesh(_torso, "Mesh");
        _head = AddJoint(_torso, "Head", new Vector3(0f, NeckY, 0f));
        var skull = AddJoint(_head, "Skull", new Vector3(0f, HeadCenterY, 0f));
        skull.Scale = Vector3.One * HeadScale;
        _headMesh = AddMesh(skull, "Mesh");
        _facePlate = AddMesh(skull, "FacePlate");
        _hairLeft = AddMesh(skull, "HairLeft");
        _hairRight = AddMesh(skull, "HairRight");
        _hatMount = AddJoint(skull, "HatMount", Vector3.Zero);
        _hatMesh = AddMesh(_hatMount, "Mesh");

        var waist = ChibiBodyMeshes.WaistY * ChibiBodyMeshes.TorsoScale.Y;
        _skirt = AddJoint(_torso, "Skirt", new Vector3(0f, waist, 0f));
        _skirtMesh = AddMesh(_skirt, "Mesh");
        _skirtMesh.Position = Vector3.Down * waist;

        _leftArm = AddArm("LeftShoulder", "LeftElbow", -1);
        _rightArm = AddArm("RightShoulder", "RightElbow", 1);
        _leftLeg = AddLeg("LeftHip", "LeftKnee", -1);
        _rightLeg = AddLeg("RightHip", "RightKnee", 1);
        _leftHand = AddMesh(_torso, "LeftHand");
        _rightHand = AddMesh(_torso, "RightHand");
        _leftShoe = AddMesh(this, "LeftFoot");
        _rightShoe = AddMesh(this, "RightFoot");
        ApplyAppearance(Appearance);
    }

    /// <summary>見た目を差し替える。姿勢はそのままで、メッシュだけを作り直す。</summary>
    public void ApplyAppearance(ChibiAppearance appearance)
    {
        Appearance = appearance;
        if (_hip is null)
        {
            return;
        }

        _torsoMesh.Mesh = ChibiBodyMeshes.BuildTorso(appearance);
        _skirtMesh.Mesh = ChibiBodyMeshes.BuildSkirt(appearance);
        foreach (var (side, arm, leg, shoe) in (ReadOnlySpan<(int, TwoBoneLimb, TwoBoneLimb, MeshInstance3D)>)
            [(-1, _leftArm, _leftLeg, _leftShoe), (1, _rightArm, _rightLeg, _rightShoe)])
        {
            arm.Upper.Mesh = ChibiBodyMeshes.BuildUpperArm(appearance, side);
            arm.Joint.Mesh = ChibiBodyMeshes.BuildElbow(appearance, side);
            arm.Lower.Mesh = ChibiBodyMeshes.BuildLowerArm(appearance, side);
            var index = side < 0 ? 0 : 1;
            _openHands[index] = ChibiBodyMeshes.BuildHand(appearance, side);
            _fists[index] = ChibiBodyMeshes.BuildFist(appearance, side) ?? _openHands[index];
            leg.Upper.Mesh = ChibiBodyMeshes.BuildUpperLeg(appearance, side);
            leg.Joint.Mesh = ChibiBodyMeshes.BuildKnee(appearance, side);
            leg.Lower.Mesh = ChibiBodyMeshes.BuildLowerLeg(appearance, side);
            shoe.Mesh = ChibiBodyMeshes.BuildShoe(appearance, side);
        }

        ShowHands();
        _headMesh.Mesh = ChibiHeadMeshes.BuildHead(appearance);
        _facePlate.Mesh = ChibiHeadMeshes.BuildFacePlate(appearance.SkinColor);
        _hairLeft.Mesh = ChibiHeadMeshes.BuildTail(appearance, -1);
        _hairRight.Mesh = ChibiHeadMeshes.BuildTail(appearance, 1);
        _hairLeft.Position = ChibiHeadMeshes.GetTailRoot(appearance.Hair, -1);
        _hairRight.Position = ChibiHeadMeshes.GetTailRoot(appearance.Hair, 1);
        _hatMesh.Mesh = ChibiHeadMeshes.BuildHat(appearance);
        _hatMount.Transform = ChibiHeadMeshes.GetHatMount(appearance.Hat);

        var shown = _shownExpression ?? FaceExpression.Normal;
        _shownExpression = null;
        ShowExpression(shown);
    }

    /// <summary>武器を握る手を決める。</summary>
    /// <param name="side">普段から武器を持つ手。左手は -1、右手は 1。</param>
    /// <param name="twoHanded">技の間は、もう片方の手でも武器を握るか。</param>
    internal void SetWeaponGrip(int side, bool twoHanded)
    {
        (_weaponSide, _twoHanded) = (side, twoHanded);
        ShowHands();
    }

    private void ShowHands()
    {
        _leftHand.Mesh = (IsHolding(-1) ? _fists : _openHands)[0];
        _rightHand.Mesh = (IsHolding(1) ? _fists : _openHands)[1];
    }

    private bool IsHolding(int side) => side == _weaponSide || (_gripping && _twoHanded);

    /// <summary>武器を握る手を前腕の軸まわりにひねり、柄が手のひらを横切る向きに合わせる。手のひらの中心は動かない。</summary>
    /// <param name="axis">柄の向き（リグの座標）。</param>
    internal void AlignGrip(Vector3 axis)
    {
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            if (!IsHolding(side))
            {
                continue;
            }

            var hand = side < 0 ? _leftHand : _rightHand;
            var local = (GetHand(side).Basis.Inverse() * axis).Normalized();

            // 柄は表裏を問わないので、ひねりの少ないほうへ回す。柄が前腕と平行に近いときは、向きが定まらないのでひねらない。
            var (x, z) = local.X < 0f ? (-local.X, -local.Z) : (local.X, local.Z);
            var weight = Mathf.SmoothStep(0.15f, 0.5f, new Vector2(x, z).Length());
            hand.Basis *= new Basis(Vector3.Up, Mathf.Atan2(-z, x) * weight);
        }
    }

    /// <summary>位置を飛ばしたときに、髪の揺れとまばたきを初期化する。</summary>
    public void Snap()
    {
        _leftSway.Reset();
        _rightSway.Reset();
        _untilBlink = NextBlink();
    }

    /// <summary>手足・頭を姿勢に合わせ、髪を揺らす。</summary>
    internal void ApplyPose(in ChibiPose pose, float delta)
    {
        // 呼吸で上下させる。立ち止まっている間は、遠目にも見える大きさにして、頭と手を少し遅らせて付いてこさせる。
        _breath = Mathf.PosMod(_breath + (delta * 2.6f), Mathf.Tau);
        var breath = Mathf.Sin(_breath);
        var follow = Mathf.Sin(_breath - 0.7f) * pose.Breath;

        // 脚が伸びきらないよう、腰は立ち姿勢から下へだけ動かす。
        _hip.Position = new Vector3(0f, HipY + ((breath - 1f) * 0.006f * pose.Breath), 0f) + pose.Hip;
        _torso.Transform = new Transform3D(
            Basis.FromEuler(new Vector3(pose.TorsoPitch + (breath * 0.025f * pose.Breath), pose.TorsoTwist, 0f)),
            new Vector3(0f, breath * Mathf.Lerp(0.0025f, 0.008f, pose.Breath), 0f));
        _head.Transform = new Transform3D(
            Basis.FromEuler(new Vector3(pose.HeadPitch - pose.TorsoPitch + (follow * 0.03f), pose.HeadYaw - pose.TorsoTwist, 0f)),
            new Vector3(0f, NeckY + (breath * 0.002f), 0f));

        if (_gripping != pose.Gripping)
        {
            _gripping = pose.Gripping;
            ShowHands();
        }

        var toTorso = (_hip.Transform * _torso.Transform).AffineInverse();
        var palm = pose.Gripping ? ChibiBodyMeshes.GetPalmDistance(Appearance.Glove) : 0f;
        var clearance = Vector3.Right * (pose.Gripping ? 0f : ChibiBodyMeshes.GetHandClearance(Appearance.Glove));

        // 武器を握っている手は、柄から離れないよう動かさない。
        var handBreath = pose.Gripping ? Vector3.Zero : new Vector3(0.008f, 0.012f, 0f) * follow;
        PlaceHand(_leftArm, _leftHand, toTorso * (pose.LeftHand - clearance + (handBreath with { X = -handBreath.X })), palm, -1);
        PlaceHand(_rightArm, _rightHand, toTorso * (pose.RightHand + clearance + handBreath), palm, 1);
        PlaceFoot(_leftLeg, _leftShoe, pose.LeftFoot, pose.LeftFootPitch, pose.ToeOut, -1);
        PlaceFoot(_rightLeg, _rightShoe, pose.RightFoot, pose.RightFootPitch, pose.ToeOut, 1);
        SwaySkirt();

        // 天使の輪は、呼吸に合わせてふわふわ浮かせる。
        _hatMesh.Position = Appearance.Hat == HatStyle.Halo ? new Vector3(0f, breath * 0.014f, 0f) : Vector3.Zero;

        var weight = Appearance.Hair switch { HairStyle.TwinTails => 1f, HairStyle.TwinBraids => 0.9f, HairStyle.TwinBuns => 0.3f, HairStyle.Bob => 0.35f, _ => 0.3f };
        _hairLeft.Basis = _leftSway.Update(_hairLeft, _head.GlobalBasis, -1, weight, delta);
        _hairRight.Basis = _rightSway.Update(_hairRight, _head.GlobalBasis, 1, weight, delta);
    }

    /// <summary>戦闘の状態に合わせて表情を選ぶ。どちらでもなければ、時々まばたきする。</summary>
    internal void UpdateExpression(bool acting, bool hurt, float delta)
    {
        _untilBlink -= delta;
        if (_untilBlink < -BlinkDuration)
        {
            _untilBlink = NextBlink();
        }

        ShowExpression(hurt ? FaceExpression.Hurt
            : acting ? FaceExpression.Action
            : _untilBlink < 0f ? FaceExpression.Blink
            : FaceExpression.Normal);
    }

    internal void SetGlow(Color heatColor, float heat, Color flashColor, float flash) =>
        LowPolyShader.SetGlow(_material, heatColor, heat, flashColor, flash);

    internal void SetOutline(float amount, Color? color = null) => LowPolyShader.SetOutline(_material, amount, color: color);

    /// <param name="amount">デジタル転送の乱れの強さ（0〜1）。1 で完全に消える。</param>
    internal void SetGlitch(float amount, float time) => LowPolyShader.SetGlitch(_material, amount, time, GlobalPosition);

    private float NextBlink() => Mathf.Lerp(2.5f, 4.5f, _random.NextSingle());

    private void ShowExpression(FaceExpression expression)
    {
        if (_shownExpression == expression)
        {
            return;
        }

        _shownExpression = expression;
        LowPolyShader.SetFace(_material, FaceTextureGenerator.Get(Appearance.Face, expression));
    }

    private static void PlaceHand(TwoBoneLimb arm, MeshInstance3D hand, Vector3 target, float palm, int side)
    {
        var offset = target - arm.RootPosition;

        // 手のひらは手首より先にあるので、手首はその分だけ肩側へ寄せる。
        offset -= offset.Normalized() * Mathf.Min(palm, offset.Length() * 0.5f);

        // 肘は後ろ・やや外側へ曲げる。腕を上げるほど、頭に当たらないよう外側へ開く。
        var raised = Mathf.Clamp((offset.Normalized().Y * 0.6f) + 0.3f, 0f, 1f);
        // 武器を握るときも、わきを開いて構える。
        var open = palm > 0f ? Mathf.Max(raised, 0.7f) : raised;
        var pole = new Vector3(side * Mathf.Lerp(0.4f, 0.9f, open), -0.35f, Mathf.Lerp(0.85f, 0.15f, open));
        hand.Transform = arm.Reach(arm.RootPosition + offset, pole);

        // 肘が曲がると、手のひらは肩と目標を結ぶ線から外れる。前腕の実際の向きから手首を置き直し、手のひらを柄の中心へ寄せる。
        // 肩に近すぎて届かない目標では、かえって離れることがあるので、近づいたときだけ採用する。
        for (var i = 0; palm > 0f && i < 4; i++)
        {
            var miss = target - (hand.Transform * (Vector3.Down * palm));
            var next = offset + (miss * 0.7f);
            var moved = arm.Reach(arm.RootPosition + next, pole);
            if ((moved * (Vector3.Down * palm)).DistanceSquaredTo(target) >= miss.LengthSquared())
            {
                hand.Transform = arm.Reach(arm.RootPosition + offset, pole);
                break;
            }

            (offset, hand.Transform) = (next, moved);
        }
    }

    private void PlaceFoot(TwoBoneLimb leg, MeshInstance3D shoe, Vector3 foot, float pitch, float toeOut, int side)
    {
        var basis = new Basis(Vector3.Up, -toeOut * side) * new Basis(Vector3.Right, pitch);
        var ankle = basis * new Vector3(0f, ChibiBodyMeshes.AnkleY, 0f);
        var reached = leg.Reach(foot + ankle - _hip.Position, new Vector3(side * 0.12f, 0.25f, -1f));

        // 脚が届かないときは、足のほうが脚に付いてくる。
        shoe.Transform = new Transform3D(basis, reached.Origin + _hip.Position - ankle);
    }

    /// <summary>高く上げた太ももに合わせてスカートの前をめくり上げ、裾をふくらませる。</summary>
    private void SwaySkirt()
    {
        var left = GetThighRaise(_leftLeg);
        var right = GetThighRaise(_rightLeg);
        var front = Mathf.Clamp(Mathf.Max(left, right), 0f, 1.4f);
        var back = Mathf.Clamp(-Mathf.Min(left, right), 0f, 0.8f);
        var spread = Mathf.Clamp(front + back, 0f, 1.6f);
        _skirt.Basis = new Basis(Vector3.Right, (front * 0.3f) - (back * 0.12f))
            * Basis.FromScale(new Vector3(1f + (spread * 0.1f), 1f - (spread * 0.14f), 1f + (spread * 0.2f)));
    }

    /// <summary>太ももが真下から前へ上がった角度（ラジアン）。</summary>
    private static float GetThighRaise(TwoBoneLimb leg) => Mathf.Atan2(-leg.UpperDirection.Z, -leg.UpperDirection.Y);

    private static Node3D AddJoint(Node3D parent, string name, Vector3 position)
    {
        var joint = new Node3D { Name = name, Position = position };
        parent.AddChild(joint);
        return joint;
    }

    private MeshInstance3D AddMesh(Node3D parent, string name)
    {
        var instance = new MeshInstance3D { Name = name, MaterialOverride = _material };
        parent.AddChild(instance);
        return instance;
    }

    private TwoBoneLimb AddArm(string name, string elbowName, int side) => new(
        _torso, name, elbowName, new Vector3(side * ShoulderX, ShoulderY, 0f),
        ChibiBodyMeshes.UpperArmLength, ChibiBodyMeshes.LowerArmLength, bendsForward: false, _material);

    private TwoBoneLimb AddLeg(string name, string kneeName, int side) => new(
        _hip, name, kneeName, new Vector3(side * HipX, -0.012f, 0f),
        ChibiBodyMeshes.UpperLegLength, ChibiBodyMeshes.LowerLegLength, bendsForward: true, _material);

    /// <summary>付け根の動きに遅れてついてくる、ばねで揺れる髪。</summary>
    private sealed class HairSway
    {
        private const float Stiffness = 130f;
        private const float Damping = 10f;

        /// <summary>前後(X軸回り)と左右(Z軸回り)の角度（ラジアン）と、その速さ。</summary>
        private Vector2 _angle;
        private Vector2 _speed;
        private Vector3? _lastPosition;

        public void Reset()
        {
            _angle = Vector2.Zero;
            _speed = Vector2.Zero;
            _lastPosition = null;
        }

        public Basis Update(Node3D root, Basis frame, int side, float weight, float delta)
        {
            var position = root.GlobalPosition;
            var step = Mathf.Min(delta, 0.05f);
            if (_lastPosition is { } last && step > 0f)
            {
                // 速く動くほど、進む向きの反対へなびく。落下中は風で持ち上がる。
                var velocity = ((position - last) / delta).LimitLength(16f);
                var local = frame.Orthonormalized().Inverse() * velocity;
                var fall = Mathf.Clamp(-local.Y * 0.05f, -0.15f, 0.9f);
                var target = new Vector2(Mathf.Clamp(local.Z * 0.09f, -1f, 1f), (side * fall) - Mathf.Clamp(local.X * 0.05f, -0.6f, 0.6f)) * weight;
                for (var i = 0; i < 4; i++)
                {
                    _speed += (((target - _angle) * Stiffness) - (_speed * Damping)) * (step / 4f);
                    _angle += _speed * (step / 4f);
                }
            }

            _lastPosition = position;

            // 内側へは、頭に食い込まない程度までしか振れない。
            var roll = Mathf.Max(_angle.Y * side, -0.06f) * side;
            return Basis.FromEuler(new Vector3(Mathf.Clamp(_angle.X, -1.2f, 1.2f), 0f, Mathf.Clamp(roll, -1.4f, 1.4f)));
        }
    }
}
