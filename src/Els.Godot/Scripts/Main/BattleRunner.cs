using Els.Game.Data;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>
/// 入力収集 → 60Hz固定のSim更新 → 補間描画、の順に全体を駆動する。
/// Simの状態を持つのはこのクラスだけで、各Viewは渡された状態を表示するだけにする。
/// </summary>
[GlobalClass]
public partial class BattleRunner : Node3D
{
    private static readonly (StringName Action, InputButtons Button)[] Bindings =
    [
        ("move_left", InputButtons.Left),
        ("move_right", InputButtons.Right),
        ("move_up", InputButtons.Up),
        ("move_down", InputButtons.Down),
        ("jump", InputButtons.Jump),
        ("attack_z", InputButtons.AttackZ),
        ("attack_x", InputButtons.AttackX),
        ("skill_1", InputButtons.Skill1),
        ("skill_2", InputButtons.Skill2),
        ("skill_3", InputButtons.Skill3),
        ("skill_4", InputButtons.Skill4),
    ];

    private static readonly StringName ToggleDebugAction = "toggle_debug";
    private static readonly StringName ResetAction = "reset_pos";

    private FighterSpec _spec = FighterSpec.Default;
    private FighterState _previous;
    private FighterState _current;

    [Export] public Stage3D Stage { get; set; } = null!;
    [Export] public FighterView3D Fighter { get; set; } = null!;
    [Export] public LineCameraRig CameraRig { get; set; } = null!;
    [Export] public DebugHud Hud { get; set; } = null!;

    /// <summary>移動性能。未設定なら <see cref="FighterSpec.Default"/> を使う。</summary>
    [Export] public FighterSpecResource? Spec { get; set; }

    [Export] public float SpawnS { get; set; } = 4f;

    public override void _Ready()
    {
        if (Engine.PhysicsTicksPerSecond != FighterSim.TicksPerSecond)
        {
            GD.PushWarning($"physics_ticks_per_second を {FighterSim.TicksPerSecond} に補正しました。");
            Engine.PhysicsTicksPerSecond = FighterSim.TicksPerSecond;
        }

        _spec = Spec?.ToSpec() ?? FighterSpec.Default;
        ResetFighter();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Input.IsActionJustPressed(ResetAction))
        {
            ResetFighter();
        }

        _previous = _current;
        _current = FighterSim.Step(_previous, ReadInput(), _spec, Stage.Map, out var events);
        Fighter.OnEvents(events);
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed(ToggleDebugAction))
        {
            Fighter.HurtboxVisible = !Fighter.HurtboxVisible;
        }

        var alpha = (float)Engine.GetPhysicsInterpolationFraction();
        var dt = (float)delta;
        Fighter.Render(_previous, _current, alpha, Stage, _spec, dt);
        CameraRig.Follow(
            Stage,
            Mathf.Lerp(_previous.S, _current.S, alpha),
            Mathf.Lerp(_previous.Y, _current.Y, alpha),
            Mathf.Clamp(_current.VelS / _spec.AirDashSpeed, -1f, 1f),
            dt);
        Hud.Render(_current);
    }

    private static InputFrame ReadInput()
    {
        var buttons = InputButtons.None;
        foreach (var (action, button) in Bindings)
        {
            // JustPressed も見ることで、1ティック未満で押して離した入力も取りこぼさない。
            if (Input.IsActionPressed(action) || Input.IsActionJustPressed(action))
            {
                buttons |= button;
            }
        }

        return new InputFrame(buttons);
    }

    private void ResetFighter()
    {
        _current = FighterState.CreateGrounded(Stage.Map, SpawnS);
        _previous = _current;
        Fighter.Snap(_current);
        CameraRig.Snap(Stage, _current.S, _current.Y);
    }
}
