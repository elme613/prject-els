using System;
using Els.Game.Audio;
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
    private static readonly StringName ToggleMuteAction = "toggle_mute";
    private static readonly StringName ResetAction = "reset_pos";

    /// <summary>プレイヤーの番号。1番以降はすべてカカシ。</summary>
    private const int Player = 0;

    private static readonly StringName RespawnDummyAction = "respawn_dummy";

    private FighterSpec _spec = FighterSpec.Default;
    private FighterSpec[] _specs = [];
    private FighterState[] _previous = [];
    private FighterState[] _current = [];
    private InputFrame[] _inputs = [];
    private FighterEvents[] _events = [];
    private DummyView3D[] _dummies = [];
    private HitSparks3D _sparks = null!;

    [Export] public Stage3D Stage { get; set; } = null!;
    [Export] public FighterView3D Fighter { get; set; } = null!;
    [Export] public LineCameraRig CameraRig { get; set; } = null!;
    [Export] public DebugHud Hud { get; set; } = null!;
    [Export] public BattleAudio Audio { get; set; } = null!;

    /// <summary>移動・戦闘性能。未設定なら <see cref="FighterSpec.Default"/> を使う。</summary>
    [Export] public FighterSpecResource? Spec { get; set; }

    [Export] public float SpawnS { get; set; } = 10f;

    /// <summary>カカシの初期位置(s)。打ち上げた相手が低い足場に乗らない場所に置く。</summary>
    [Export] public float[] DummySpawns { get; set; } = [15.5f, 17.5f];

    public override void _Ready()
    {
        if (Engine.PhysicsTicksPerSecond != FighterSim.TicksPerSecond)
        {
            GD.PushWarning($"physics_ticks_per_second を {FighterSim.TicksPerSecond} に補正しました。");
            Engine.PhysicsTicksPerSecond = FighterSim.TicksPerSecond;
        }

        _spec = Spec?.ToSpec() ?? FighterSpec.Default;
        var dummyCount = Math.Min(DummySpawns.Length, CombatWorld.MaxFighters - 1);
        var count = dummyCount + 1;
        _previous = new FighterState[count];
        _current = new FighterState[count];
        _inputs = new InputFrame[count];
        _events = new FighterEvents[count];
        _specs = new FighterSpec[count];
        Array.Fill(_specs, _spec);

        _dummies = new DummyView3D[dummyCount];
        for (var i = 0; i < dummyCount; i++)
        {
            _dummies[i] = new DummyView3D { Name = $"Dummy{i + 1}", StatusHeight = 1.62f + (i % 2 * 0.62f) };
            Stage.AddChild(_dummies[i]);
        }

        _sparks = new HitSparks3D { Name = "HitSparks" };
        Stage.AddChild(_sparks);
        ResetAll();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Input.IsActionJustPressed(ResetAction))
        {
            ResetAll();
        }
        else if (Input.IsActionJustPressed(RespawnDummyAction))
        {
            RespawnDummiesInFront();
        }

        _current.CopyTo(_previous, 0);
        _inputs[Player] = ReadInput();
        CombatWorld.Step(_current, _inputs, _specs, Stage.Map, _events);
        PlayEvents();
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed(ToggleDebugAction))
        {
            Fighter.BoxesVisible = !Fighter.BoxesVisible;
            foreach (var dummy in _dummies)
            {
                dummy.BoxesVisible = Fighter.BoxesVisible;
            }
        }

        if (Input.IsActionJustPressed(ToggleMuteAction))
        {
            Audio.Muted = !Audio.Muted;
        }

        var alpha = (float)Engine.GetPhysicsInterpolationFraction();
        var dt = (float)delta;
        ref readonly var previous = ref _previous[Player];
        ref readonly var current = ref _current[Player];
        Fighter.Render(previous, current, alpha, Stage, _spec, dt);
        for (var i = 0; i < _dummies.Length; i++)
        {
            _dummies[i].Render(_previous[i + 1], _current[i + 1], alpha, Stage, _spec, dt);
        }

        CameraRig.Follow(
            Stage,
            Mathf.Lerp(previous.S, current.S, alpha),
            Mathf.Lerp(previous.Y, current.Y, alpha),
            Mathf.Clamp(current.VelS / _spec.AirDashSpeed, -1f, 1f),
            dt);
        Hud.Render(current, _spec, FindNearestDummy(), Audio.Muted);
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

    /// <summary>このティックの出来事を、各Viewとカメラ・ヒット演出・効果音へ伝える。</summary>
    private void PlayEvents()
    {
        Fighter.OnEvents(_events[Player]);
        for (var i = 0; i < _dummies.Length; i++)
        {
            _dummies[i].OnEvents(_events[i + 1]);
        }

        Audio.BeginTick();
        for (var i = 0; i < _current.Length; i++)
        {
            Audio.OnFighterTick(_previous[i], _current[i], _events[i], _specs[i]);
            if ((_events[i] & FighterEvents.HitReceived) == 0)
            {
                continue;
            }

            ref readonly var target = ref _current[i];
            var contact = CombatBox.GetHurtbox(target, _spec);
            if (i != Player && CombatBox.TryGetHitbox(_current[Player], _spec, out var hitbox))
            {
                contact = contact.Intersect(hitbox);
            }

            _sparks.Spawn(Stage, contact.CenterS, contact.CenterY, target.HitstopTimer);
            CameraRig.AddHitShake(target.HitstopTimer);
        }
    }

    private FighterState? FindNearestDummy()
    {
        FighterState? nearest = null;
        var nearestDistance = float.MaxValue;
        for (var i = Player + 1; i < _current.Length; i++)
        {
            var distance = Mathf.Abs(_current[i].S - _current[Player].S);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = _current[i];
            }
        }

        return nearest;
    }

    private void ResetAll()
    {
        _current[Player] = FighterState.CreateGrounded(Stage.Map, SpawnS);
        Fighter.Snap(_current[Player]);
        for (var i = 0; i < _dummies.Length; i++)
        {
            PlaceDummy(i, DummySpawns[i], Stage.Map.GroundY);
        }

        _current.CopyTo(_previous, 0);
        _sparks.Clear();
        CameraRig.Snap(Stage, _current[Player].S, _current[Player].Y);
    }

    /// <summary>カカシを新品の状態で、プレイヤーと同じ床の目の前に並べ直す。</summary>
    private void RespawnDummiesInFront()
    {
        ref readonly var player = ref _current[Player];
        var floorY = Stage.Map.GetFloorBelow(player.S, player.Y);
        for (var i = 0; i < _dummies.Length; i++)
        {
            PlaceDummy(i, player.S + (player.Facing * (1.6f + (i * 1.3f))), floorY);
        }
    }

    /// <param name="maxY">これ以下で最も高い床に立たせる。</param>
    private void PlaceDummy(int index, float s, float maxY)
    {
        var map = Stage.Map;
        var state = FighterState.CreateGrounded(map, s, s >= _current[Player].S ? -1 : 1);
        state.Y = map.GetFloorBelow(state.S, maxY);
        _current[index + 1] = state;
        _dummies[index].Snap(state);
    }
}
