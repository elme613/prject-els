using Els.Game.Character;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトルと拠点の背景。森の遺跡に今の自キャラを立たせ、カメラの位置を画面ごとに変える。</summary>
public partial class Showcase3D : Node3D
{
    /// <summary>キャラの立つ位置(s)。足場が頭上に重ならず、奥に遺跡が見える場所。</summary>
    private const float CharacterS = 20.5f;

    /// <summary>カメラへまっすぐ向く角度（ラジアン）。</summary>
    private const float FrontYaw = -Mathf.Pi * 0.5f;

    private const float TurnSharpness = 9f;

    private Stage3D _stage = null!;
    private FighterView3D _fighter = null!;
    private Camera3D _camera = null!;
    private CameraAttributesPractical _lens = null!;
    private FighterState _state;
    private FighterSpec _spec = FighterSpec.Default;
    private float _yaw = FrontYaw;
    private float _targetYaw = FrontYaw;

    public override void _Ready()
    {
        // 戦闘の暗転の明るさを持ち込まない。タイトルと拠点は常に通常の明るさ。
        RenderingServer.GlobalShaderParameterSet("freeze_dim", 1f);
        AddChild(new WorldEnvironment { Name = "WorldEnvironment", Environment = ResourceLoader.Load<Godot.Environment>("res://Scenes/ForestEnvironment.tres") });
        AddChild(new DirectionalLight3D
        {
            // 戦闘ステージ（PrototypeStage.tscn の Sun）と同じ光にする。影の範囲だけ、寄ったカメラに合わせて狭める。
            Name = "Sun", RotationDegrees = new Vector3(-44f, 40f, 0f),
            LightColor = new Color(1f, 0.925f, 0.78f), LightEnergy = 1.2f, LightAngularDistance = 0.6f,
            ShadowEnabled = true, ShadowBlur = 1.3f, DirectionalShadowBlendSplits = true, DirectionalShadowMaxDistance = 34f,
        });
        _stage = new Stage3D { Name = "Stage3D" };
        AddChild(_stage);
        _fighter = new FighterView3D { Name = "Fighter", FixedYaw = _yaw };
        _stage.AddChild(_fighter);
        _lens = (CameraAttributesPractical)ResourceLoader.Load<CameraAttributesPractical>("res://Scenes/ForestCamera.tres").Duplicate();
        _camera = new Camera3D { Name = "Camera", Fov = 30f, Far = 200f, Current = true, Attributes = _lens };
        AddChild(_camera);
        _state = FighterState.CreateGrounded(_stage.Map, CharacterS, _spec);
        _fighter.Snap(_state);
    }

    public void SetAppearance(ChibiAppearance look) => _fighter.ApplyAppearance(look);

    public void SetWeapon(WeaponKind weapon)
    {
        _spec = FighterSpec.ForWeapon(weapon);
        _fighter.SetWeapon(weapon);
    }

    /// <summary>カメラを置く。</summary>
    /// <param name="screenX">キャラを映す横の位置。画面の中央が 0、右端が 1。</param>
    /// <param name="distance">キャラからの距離(m)。</param>
    /// <param name="focusHeight">画面の中央に来る高さ(m)。</param>
    public void SetView(float screenX, float distance, float focusHeight)
    {
        var frame = _stage.SampleFrame(CharacterS);

        // 寄った分だけピントも手前へ移し、キャラのすぐ奥の遺跡から先をぼかす。
        _lens.DofBlurFarDistance = distance + 3.2f;
        _lens.DofBlurFarTransition = 9f;

        // 横にずらした分だけ注視点も動かし、向きは真正面のまま保つ。
        var size = GetViewport().GetVisibleRect().Size;
        var halfWidth = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f)) * distance * (size.X / size.Y);
        var focus = frame.Position + (Vector3.Up * focusHeight) - (frame.Tangent * (screenX * halfWidth));
        _camera.LookAtFromPosition(focus + (frame.Lateral * distance) + (Vector3.Up * (distance * 0.1f)), focus, Vector3.Up);
    }

    /// <summary>正面から何度回して見せるか。滑らかに回る。</summary>
    public void Face(float degrees) => _targetYaw = FrontYaw + Mathf.DegToRad(degrees);

    /// <summary>今の向きから回す。マウスのドラッグに使う。</summary>
    public void Turn(float degrees) => _targetYaw += Mathf.DegToRad(degrees);

    public override void _Process(double delta)
    {
        _yaw = Mathf.Lerp(_yaw, _targetYaw, ViewParts.Damp(TurnSharpness, (float)delta));
        _fighter.FixedYaw = _yaw;
        _fighter.Render(_state, _state, 0f, _stage, _spec, (float)delta);
    }
}
