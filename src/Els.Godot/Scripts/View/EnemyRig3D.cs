using Els.Game.Character;
using Godot;

namespace Els.Game.View;

/// <summary>敵の体格と部品のメッシュ（不変）。長さは足元を原点とする座標（-Z が正面、+X が右手側）で表す。</summary>
internal sealed record EnemyBody
{
    // --- 骨格 ---
    public required float HipY { get; init; }
    public required float NeckY { get; init; }
    public required Vector3 Shoulder { get; init; }
    public required float UpperArmLength { get; init; }
    public required float LowerArmLength { get; init; }

    /// <summary>右脚の付け根。</summary>
    public required Vector3 LegRoot { get; init; }
    public required float ThighLength { get; init; }
    public required float ShinLength { get; init; }
    public required float AnkleY { get; init; }

    /// <summary>立っているときの右足の位置。</summary>
    public required Vector3 Foot { get; init; }

    /// <summary>何も持たない左手の位置。</summary>
    public required Vector3 LeftHand { get; init; }

    // --- 武器（刃が -Y、握りが原点） ---
    /// <summary>武器を振る円の中心と、そこから手までの距離。</summary>
    public required Vector3 SwingCenter { get; init; }
    public required float SwingRadius { get; init; }

    /// <summary>待機中の刃の角度（度）。正面が0、真上が90。</summary>
    public required float RestAngle { get; init; }
    public required float WeaponLength { get; init; }

    /// <summary>武器の倍率の上限。</summary>
    public required float MaxWeaponScale { get; init; }

    /// <summary>両手で武器を握るか。</summary>
    public bool TwoHanded { get; init; }

    // --- 動きと演出 ---
    public required float Stride { get; init; }

    /// <summary>歩く速さ(m/s)に対する、歩みの周期の速さ。</summary>
    public required float StepRate { get; init; }

    /// <summary>吹き飛びの回転中心の高さと、倒れたときに体を持ち上げる高さ。</summary>
    public required float CenterY { get; init; }
    public required float LyingHeight { get; init; }
    public required Vector3 AuraSize { get; init; }
    public required float ShadowSize { get; init; }

    /// <summary>スーパーアーマー中の赤い輪郭線の太さ(m)。大きな体は太くする。</summary>
    public float OutlineWidth { get; init; } = 0.026f;

    /// <summary>攻撃の溜めを大げさな姿勢と床の警告エリアで予告するか。</summary>
    public bool Telegraphs { get; init; }

    /// <summary>ラインの中心より奥へずらして描く距離(m)。足場より背の高い体が、足場に刺さって見えないようにする。</summary>
    public float LaneOffset { get; init; }

    /// <summary>露出すると眩しく明滅する、胸のコアの中心。弱点のコアを持たなければ null。</summary>
    public Vector3? CorePosition { get; init; }

    // --- メッシュ（胴・頭は足元が原点、手足は付け根から -Y へ伸びる） ---
    public required Mesh Torso { get; init; }
    public required Mesh Head { get; init; }
    public required Mesh Eyes { get; init; }
    public required Mesh UpperArm { get; init; }
    public required Mesh LowerArm { get; init; }
    public required Mesh Hand { get; init; }
    public required Mesh Thigh { get; init; }
    public required Mesh Shin { get; init; }
    public required Mesh FootMesh { get; init; }
    public required Mesh Weapon { get; init; }

    /// <summary>武器と体の、光る部分。なければ null。</summary>
    public Mesh? WeaponGlow { get; init; }
    public Mesh? TorsoGlow { get; init; }

    public required Color EyeColor { get; init; }
}

/// <summary>1フレーム分の敵の姿勢。</summary>
/// <param name="TorsoPitch">腰から上を倒す角度（ラジアン、負で前へかがむ）。</param>
/// <param name="Crouch">腰を落とす深さ(m)。</param>
/// <param name="Walk">歩みの周期（ラジアン）。</param>
/// <param name="WalkWeight">歩きの動きの強さ（0〜1）。</param>
/// <param name="Stance">足を前後に開いて踏ん張る度合い（0〜1）。</param>
/// <param name="Tuck">空中で脚を引き上げる度合い（0〜1）。</param>
/// <param name="Raise">武器と両腕を頭上へ掲げる度合い（0〜1）。</param>
internal readonly record struct EnemyPose(
    float TorsoPitch, float Crouch, float Walk, float WalkWeight, float Stance, float Tuck, float WeaponAngle, float WeaponRollDegrees, float WeaponScale,
    float Raise);

/// <summary>手足を関節で曲げる、ローポリの敵の体。大きさや形の違いはすべて <see cref="EnemyBody"/> が持つ。</summary>
public partial class EnemyRig3D : Node3D
{
    private readonly EnemyBody _body;
    private readonly ShaderMaterial _material = LowPolyShader.CreateMaterial(0.6f, dimExempt: true);
    private readonly StandardMaterial3D _glow = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>脚の付け根を載せる腰。上体を倒しても傾かない。</summary>
    private Node3D _hip = null!;
    private Node3D _torso = null!;
    private Node3D _head = null!;
    private Node3D _weapon = null!;
    private TwoBoneLimb _leftArm = null!;
    private TwoBoneLimb _rightArm = null!;
    private TwoBoneLimb _leftLeg = null!;
    private TwoBoneLimb _rightLeg = null!;
    private MeshInstance3D _leftHand = null!;
    private MeshInstance3D _rightHand = null!;
    private MeshInstance3D _leftFoot = null!;
    private MeshInstance3D _rightFoot = null!;
    private MeshInstance3D? _coreHalo;
    private float _breath;

    /// <summary>両腕を掲げたとき、武器を上げる高さと、左手を肩より上へ伸ばす長さ（腰の高さに対する割合）。</summary>
    private const float RaiseWeaponRatio = 0.4f / 0.72f;
    private const float RaiseHandRatio = 0.66f / 0.72f;

    /// <summary>露出したコアの光の色。この2色を行き来する。</summary>
    internal static readonly Color CoreCyan = new("3fe8ff");
    internal static readonly Color CoreGold = new("ffd24a");

    internal EnemyRig3D(EnemyBody body) => _body = body;

    /// <summary>Godotがスクリプトの再読み込みに使う。</summary>
    public EnemyRig3D()
        : this(EnemyMeshes.CreateMinion(0))
    {
    }

    public override void _Ready()
    {
        _hip = new Node3D { Name = "Hip" };
        AddChild(_hip);
        _torso = new Node3D { Name = "Torso" };
        AddChild(_torso);
        AddMesh(_torso, "Mesh", _body.Torso, _material).Position = Vector3.Down * _body.HipY;
        AddMesh(_torso, "Glow", _body.TorsoGlow, _glow).Position = Vector3.Down * _body.HipY;
        _head = new Node3D { Name = "Head" };
        _torso.AddChild(_head);
        AddMesh(_head, "Mesh", _body.Head, _material).Position = Vector3.Down * _body.NeckY;
        AddMesh(_head, "Eyes", _body.Eyes, _glow).Position = Vector3.Down * _body.NeckY;

        _leftArm = AddArm("LeftArm", -1);
        _rightArm = AddArm("RightArm", 1);
        _leftLeg = AddLeg("LeftLeg", -1);
        _rightLeg = AddLeg("RightLeg", 1);
        _leftHand = AddMesh(_torso, "LeftHand", _body.Hand, _material);
        _rightHand = AddMesh(_torso, "RightHand", _body.Hand, _material);
        _leftFoot = AddMesh(this, "LeftFoot", _body.FootMesh, _material);
        _rightFoot = AddMesh(this, "RightFoot", _body.FootMesh, _material);
        _weapon = new Node3D { Name = "Weapon" };
        AddChild(_weapon);
        AddMesh(_weapon, "Mesh", _body.Weapon, _material);
        AddMesh(_weapon, "Glow", _body.WeaponGlow, _glow);
        if (_body.CorePosition is { } core)
        {
            // 体のどの向きからも見えるよう、常にカメラを向く光を胸の手前に重ねる。
            var material = ViewParts.CreateGlowMaterial();
            material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
            material.BillboardKeepScale = true;
            material.NoDepthTest = true;
            _coreHalo = AddMesh(_torso, "CoreHalo", GlowMeshes.CreateDisc(), material);
            _coreHalo.Position = core + (Vector3.Down * _body.HipY) + (Vector3.Forward * 0.3f);
            _coreHalo.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            _coreHalo.Visible = false;
        }
    }

    internal void ApplyPose(in EnemyPose pose, float delta)
    {
        _breath = Mathf.PosMod(_breath + (delta * 2.2f), Mathf.Tau);
        var breath = Mathf.Sin(_breath);
        var (sin, cos) = Mathf.SinCos(pose.Walk);
        var bob = Mathf.Abs(sin) * _body.Stride * 0.14f * pose.WalkWeight;
        var hip = new Vector3(0f, _body.HipY - pose.Crouch + bob, 0f);
        var sway = cos * 0.07f * pose.WalkWeight;
        _torso.Transform = new Transform3D(
            Basis.FromEuler(new Vector3(pose.TorsoPitch, sway, sway * 0.6f)), hip + (Vector3.Up * (breath * _body.HipY * 0.012f)));
        _head.Transform = new Transform3D(
            Basis.FromEuler(new Vector3(-pose.TorsoPitch * 0.7f, -sway, -sway * 0.8f)), Vector3.Up * (_body.NeckY - _body.HipY));

        _hip.Position = hip;
        PlaceFoot(_leftLeg, _leftFoot, -1, cos, -sin, pose);
        PlaceFoot(_rightLeg, _rightFoot, 1, -cos, sin, pose);

        // 武器は体と一緒に沈み、手は柄に付いてくる。待機中は歩みに合わせて軽く揺らす。
        var center = _body.SwingCenter + (Vector3.Down * pose.Crouch) + (Vector3.Up * ((breath * 0.01f) + bob + (pose.Raise * RaiseWeaponRatio * _body.HipY)));
        _weapon.Transform = ViewParts.GetSwungWeapon(
            pose.WeaponAngle + (sway * 0.6f), pose.WeaponRollDegrees, center, _body.SwingRadius, 0f, pose.WeaponScale, out var grip, out var blade);

        var toTorso = _torso.Transform.AffineInverse();
        PlaceHand(_rightArm, _rightHand, toTorso * grip, 1);
        var left = _body.TwoHanded
            ? toTorso * (grip - (blade * (_body.SwingRadius * 0.5f)))
            : _body.LeftHand + (Vector3.Down * _body.HipY) + new Vector3(0f, breath * 0.01f, cos * _body.Stride * 0.5f * pose.WalkWeight);
        if (pose.Raise > 0f && !_body.TwoHanded)
        {
            var raised = (_body.Shoulder with { X = -_body.Shoulder.X }) + (Vector3.Up * ((RaiseHandRatio - 1f) * _body.HipY));
            left = left.Lerp(raised, pose.Raise);
        }

        PlaceHand(_leftArm, _leftHand, left, -1);
    }

    internal void SetGlow(Color heatColor, float heat, Color flashColor, float flash) =>
        LowPolyShader.SetGlow(_material, heatColor, heat, flashColor, flash);

    internal void SetOutline(float amount) => LowPolyShader.SetOutline(_material, amount, _body.OutlineWidth);

    /// <param name="rage">目と紋様を赤く染める度合い（0〜1）。</param>
    internal void SetRage(float rage) => _glow.AlbedoColor = _body.EyeColor.Lerp(new Color("ff3a22"), rage);

    /// <summary>胸のコアと目を、シアンと金に激しく明滅させる。<see cref="SetRage"/> の後に呼び、その色を上書きする。</summary>
    /// <param name="strength">露出の強さ（0〜1）。0 なら何もしない。</param>
    internal void SetCoreExposed(float strength, float seconds)
    {
        if (_coreHalo is null)
        {
            return;
        }

        _coreHalo.Visible = strength > 0.01f;
        if (!_coreHalo.Visible)
        {
            return;
        }

        var pulse = 0.5f + (0.5f * Mathf.Sin(seconds * 15f));
        var color = CoreCyan.Lerp(CoreGold, pulse);
        _glow.AlbedoColor = _glow.AlbedoColor.Lerp(color * (1.2f + (0.6f * pulse)), strength) with { A = 1f };
        _coreHalo.Scale = Vector3.One * ((0.95f + (0.3f * pulse)) * strength);
        ((StandardMaterial3D)_coreHalo.MaterialOverride).AlbedoColor = (color * 1.1f) with { A = strength * (0.4f + (0.25f * pulse)) };
    }

    /// <param name="forward">足を前へ出す割合（-1〜1）。</param>
    /// <param name="lift">足を上げる割合。負なら床に着けておく。</param>
    private void PlaceFoot(TwoBoneLimb leg, MeshInstance3D shoe, int side, float forward, float lift, in EnemyPose pose)
    {
        var foot = _body.Foot with { X = _body.Foot.X * side };
        foot.Z -= forward * _body.Stride * pose.WalkWeight;
        foot.Y += Mathf.Max(lift, 0f) * _body.Stride * 0.6f * pose.WalkWeight;

        // 踏ん張るときは左足を前、右足を後ろへ開く。
        foot.Z += side * _body.Stride * 0.8f * pose.Stance;
        foot.X *= 1f + (0.2f * pose.Stance);
        foot.Y += pose.Tuck * _body.HipY * 0.32f;
        var pitch = (Mathf.Max(lift, 0f) * -0.4f * pose.WalkWeight) - (pose.Tuck * 0.5f);
        var basis = new Basis(Vector3.Up, -0.25f * side) * new Basis(Vector3.Right, pitch);
        var ankle = basis * new Vector3(0f, _body.AnkleY, 0f);
        var reached = leg.Reach(foot + ankle - _hip.Position, new Vector3(side * 0.3f, 0.2f, -1f));

        // 脚が届かないときは、足のほうが脚に付いてくる。
        shoe.Transform = new Transform3D(basis, reached.Origin + _hip.Position - ankle);
    }

    private static void PlaceHand(TwoBoneLimb arm, MeshInstance3D hand, Vector3 target, int side) =>
        hand.Transform = arm.Reach(target, new Vector3(side * 0.8f, -0.4f, 0.5f));

    private TwoBoneLimb AddArm(string name, int side)
    {
        var limb = new TwoBoneLimb(
            _torso, name, "Elbow", (_body.Shoulder with { X = _body.Shoulder.X * side }) + (Vector3.Down * _body.HipY),
            _body.UpperArmLength, _body.LowerArmLength, bendsForward: false, _material);
        limb.Upper.Mesh = _body.UpperArm;
        limb.Lower.Mesh = _body.LowerArm;
        return limb;
    }

    private TwoBoneLimb AddLeg(string name, int side)
    {
        var limb = new TwoBoneLimb(
            _hip, name, "Knee", (_body.LegRoot with { X = _body.LegRoot.X * side }) + (Vector3.Down * _body.HipY),
            _body.ThighLength, _body.ShinLength, bendsForward: true, _material);
        limb.Upper.Mesh = _body.Thigh;
        limb.Lower.Mesh = _body.Shin;
        return limb;
    }

    private static MeshInstance3D AddMesh(Node3D parent, string name, Mesh? mesh, Material material)
    {
        var instance = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material };
        parent.AddChild(instance);
        return instance;
    }
}
