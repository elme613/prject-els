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

    private static readonly StringName ToggleAiAction = "toggle_ai";
    private static readonly StringName ToggleDebugHudAction = "toggle_debug_hud";
    private static readonly StringName ToggleCustomizerAction = "toggle_customizer";
    private static readonly StringName ResetCooldownsAction = "reset_cooldowns";
    private static readonly StringName ToggleInfiniteResourcesAction = "toggle_infinite_resources";

    /// <summary>プレイヤーの番号。1番以降はすべて敵。</summary>
    private const int Player = 0;

    private static readonly StringName RespawnDummyAction = "respawn_dummy";

    private FighterSpec _spec = FighterSpec.Default;
    private FighterSpec[] _specs = [];
    private FighterState[] _previous = [];
    private FighterState[] _current = [];
    private InputFrame[] _inputs = [];
    private FighterEvents[] _events = [];
    private EnemyAiState[] _ai = [];
    private WorldState _world = new();
    private DummyView3D[] _dummies = [];
    private HitSparks3D _sparks = null!;
    private Shockwaves3D _shockwaves = null!;

    [Export] public Stage3D Stage { get; set; } = null!;
    [Export] public FighterView3D Fighter { get; set; } = null!;
    [Export] public LineCameraRig CameraRig { get; set; } = null!;
    [Export] public DebugHud Hud { get; set; } = null!;
    [Export] public BattleHud BattleHud { get; set; } = null!;
    [Export] public CharacterCustomizerHud Customizer { get; set; } = null!;
    [Export] public BattleAudio Audio { get; set; } = null!;

    /// <summary>移動・戦闘性能。未設定なら <see cref="FighterSpec.Default"/> を使う。</summary>
    [Export] public FighterSpecResource? Spec { get; set; }

    [Export] public float SpawnS { get; set; } = 10f;

    /// <summary>敵が自分で動くか。false なら動かない練習用のカカシになる。</summary>
    [Export] public bool EnemyAiEnabled { get; set; } = true;

    /// <summary>デバッグ用に、プレイヤーのHPとMPを毎ティック最大まで戻すか。</summary>
    [Export] public bool InfiniteHpMp { get; set; } = false;

    /// <summary>敵の初期位置(s)。撃破後もここへ復帰する。打ち上げた相手が低い足場に乗らない場所に置く。</summary>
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
        Array.Fill(_specs, FighterSpec.EnemyDefault);
        _specs[Player] = _spec;
        _ai = new EnemyAiState[dummyCount];

        _dummies = new DummyView3D[dummyCount];
        for (var i = 0; i < dummyCount; i++)
        {
            _dummies[i] = new DummyView3D { Name = $"Dummy{i + 1}", StatusHeight = 1.62f + (i % 2 * 0.72f) };
            Stage.AddChild(_dummies[i]);
        }

        _sparks = new HitSparks3D { Name = "HitSparks" };
        Stage.AddChild(_sparks);
        _shockwaves = new Shockwaves3D { Name = "Shockwaves" };
        Stage.AddChild(_shockwaves);
        BattleHud.Setup(_spec);
        Customizer.Setup(Fighter.Appearance);
        Customizer.AppearanceChanged += Fighter.ApplyAppearance;
        Hud.Setup(Audio.BgmVolume, Audio.SeVolume);
        Hud.BgmVolumeChanged += volume => Audio.BgmVolume = volume;
        Hud.SeVolumeChanged += volume => Audio.SeVolume = volume;
        Hud.MuteToggled += ToggleMute;
        Hud.CooldownResetRequested += ResetCooldowns;
        Hud.InfiniteHpMpToggled += ToggleInfiniteHpMp;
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

        if (Input.IsActionJustPressed(ResetCooldownsAction))
        {
            ResetCooldowns();
        }

        // 更新の前にも戻し、ONにしたティックからスキルを出せるようにする。
        RefillPlayerIfInfinite();

        _current.CopyTo(_previous, 0);
        _inputs[Player] = ReadInput();
        for (var i = 0; i < _ai.Length; i++)
        {
            _inputs[i + 1] = EnemyAiEnabled
                ? EnemyAi.DecideInput(_current[i + 1], _current[Player], _world, ref _ai[i])
                : InputFrame.Empty;
        }

        CombatWorld.Step(_current, _inputs, _specs, Stage.Map, _events, ref _world);
        RefillPlayerIfInfinite();
        PlayEvents();
    }

    private void ToggleMute() => Audio.Muted = !Audio.Muted;

    private void ToggleInfiniteHpMp() => InfiniteHpMp = !InfiniteHpMp;

    private void ResetCooldowns() => _current[Player].ResetSkillCooldowns();

    private void RefillPlayerIfInfinite()
    {
        if (InfiniteHpMp)
        {
            _current[Player].RefillResources(_spec);
        }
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
            ToggleMute();
        }

        if (Input.IsActionJustPressed(ToggleAiAction))
        {
            EnemyAiEnabled = !EnemyAiEnabled;
        }

        if (Input.IsActionJustPressed(ToggleInfiniteResourcesAction))
        {
            ToggleInfiniteHpMp();
        }

        if (Input.IsActionJustPressed(ToggleDebugHudAction))
        {
            Hud.Visible = !Hud.Visible;
        }

        if (Input.IsActionJustPressed(ToggleCustomizerAction))
        {
            Customizer.Visible = !Customizer.Visible;
        }

        var alpha = (float)Engine.GetPhysicsInterpolationFraction();
        var dt = (float)delta;
        ref readonly var previous = ref _previous[Player];
        ref readonly var current = ref _current[Player];
        Fighter.Render(previous, current, alpha, Stage, _spec, dt);
        for (var i = 0; i < _dummies.Length; i++)
        {
            // 暗転中は、時間の止まった敵の姿勢の補間も止める。
            _dummies[i].Render(
                _previous[i + 1], _current[i + 1], alpha, Stage, _specs[i + 1], _world.IsTimeStopped(i + 1) ? 0f : dt);
        }

        CameraRig.Follow(
            Stage,
            Mathf.Lerp(previous.S, current.S, alpha),
            Mathf.Lerp(previous.Y, current.Y, alpha),
            Mathf.Clamp(current.VelS / _spec.AirDashSpeed, -1f, 1f),
            _world.IsSkillFreezing,
            dt);
        Hud.Render(current, _spec, FindNearestDummy(), _world, Audio.Muted, InfiniteHpMp);
        BattleHud.Render(current, _spec, _world, EnemyAiEnabled, dt);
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

        for (var i = 0; i < _current.Length; i++)
        {
            if ((_events[i] & FighterEvents.Respawned) != 0)
            {
                // 倒れた位置から復帰位置まで滑って見えないよう、補間せずに移す。
                _previous[i] = _current[i];
                SnapView(i);
            }
        }

        PlaySkillEffects();

        Audio.BeginTick();
        for (var i = 0; i < _current.Length; i++)
        {
            Audio.OnFighterTick(_previous[i], _current[i], _events[i], _specs[i]);
            if ((_events[i] & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed)) == 0)
            {
                continue;
            }

            var contact = FindContact(i, out var hitstop);
            _sparks.Spawn(Stage, contact.CenterS, contact.CenterY, hitstop);
            CameraRig.AddHitShake(hitstop);
        }
    }

    /// <summary>プレイヤーのスキルの、カットインと炸裂の衝撃波を出す。</summary>
    private void PlaySkillEffects()
    {
        ref readonly var player = ref _current[Player];
        if (player.ActiveMove == MoveId.None)
        {
            return;
        }

        var move = _spec.Moves[player.ActiveMove];
        if (move.SkillFreezeTicks == 0)
        {
            return;
        }

        if ((_events[Player] & FighterEvents.SkillActivated) != 0 && _spec.Skills.Find(move.Id) is { } skill)
        {
            BattleHud.ShowCutIn(skill);
        }

        if (_world.IsSkillFreezing)
        {
            BattleHud.HoldCutIn();
        }

        if (MoveCue.Reached(_previous[Player], player, MoveCue.GetBurstTick(move)))
        {
            var hitbox = move.SecondHitbox ?? move.Hitbox;
            _shockwaves.Spawn(
                Stage, player.S + (player.Facing * hitbox.OffsetS), player.Y, hitbox.Width * 0.75f, SwingPose.Get(move.Id).Color);
            CameraRig.AddHitShake(hitbox.EffectiveTargetHitstopTicks);
        }
    }

    /// <summary>攻撃を受けたファイターの、当たった場所と重さを求める。重さはSAで短くなる前の、技の被弾側の値を使う。</summary>
    private CombatBox FindContact(int target, out int hitstop)
    {
        ref readonly var state = ref _current[target];
        var hurtbox = CombatBox.GetHurtbox(state, _specs[target]);
        hitstop = state.HitstopTimer;
        for (var i = 0; i < _current.Length; i++)
        {
            if (_current[i].Team != state.Team
                && (_events[i] & FighterEvents.HitLanded) != 0
                && CombatBox.TryGetHitbox(_current[i], _specs[i], out var hitbox, out var def, out _)
                && hitbox.Overlaps(hurtbox))
            {
                hitstop = Math.Max(hitstop, def.EffectiveTargetHitstopTicks);
                return hurtbox.Intersect(hitbox);
            }
        }

        return hurtbox;
    }

    private void SnapView(int index)
    {
        if (index == Player)
        {
            Fighter.Snap(_current[Player]);
            CameraRig.Snap(Stage, _current[Player].S, _current[Player].Y);
        }
        else
        {
            _dummies[index - 1].Snap(_current[index]);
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
        _world = new WorldState();
        _current[Player] = FighterState.CreateGrounded(Stage.Map, SpawnS, _spec);
        SnapView(Player);
        for (var i = 0; i < _dummies.Length; i++)
        {
            PlaceDummy(i, DummySpawns[i], Stage.Map.GroundY);
        }

        _current.CopyTo(_previous, 0);
        _sparks.Clear();
        _shockwaves.Clear();
        BattleHud.Clear();
    }

    /// <summary>敵を新品の状態で、プレイヤーと同じ床の目の前に並べ直す。</summary>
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
        var facing = s >= _current[Player].S ? -1 : 1;
        var state = FighterState.CreateGrounded(map, s, _specs[index + 1], facing, FighterState.EnemyTeam);
        state.Y = state.SpawnY = map.GetFloorBelow(state.S, maxY);
        _current[index + 1] = state;
        _ai[index] = EnemyAiState.Create(index);
        SnapView(index + 1);
    }
}
