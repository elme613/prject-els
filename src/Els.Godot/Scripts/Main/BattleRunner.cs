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
    private static readonly StringName ToggleControlsAction = "toggle_controls";

    private const int Player = DungeonRules.Player;
    private const int Boss = DungeonRules.Boss;

    /// <summary>ボスが登場演出で空から降りてくる高さ(m)と、着地するまでのティック数。</summary>
    private const float BossEntranceHeight = 9f;
    private const int BossLandingTick = 24;

    /// <summary>ボスの突進中、土煙を残す間隔のティック数。</summary>
    private const int ChargeTrailInterval = 3;

    /// <summary>ボスの大技の、画面の揺れの強さ（ヒットストップのティック数に換算）。</summary>
    private const int BossQuakeShake = 20;
    private const int BossLandingShake = 26;

    private static readonly Color MinionArrivalColor = new("9be06a");
    private static readonly Color BossArrivalColor = new("ffb04a");

    private static readonly StringName RespawnDummyAction = "respawn_dummy";

    private readonly KeyBindings _keyBindings = new();
    private OptionsHud _options = null!;

    private FighterSpec _spec = FighterSpec.Default;
    private DungeonRules _rules = null!;
    private readonly FighterState[] _previous = new FighterState[DungeonRules.FighterCount];
    private readonly FighterState[] _current = new FighterState[DungeonRules.FighterCount];
    private readonly FighterEvents[] _events = new FighterEvents[DungeonRules.FighterCount];
    private readonly EnemyAiState[] _ai = new EnemyAiState[DungeonRules.MinionCount];
    private BossAiState _bossAi;
    private WorldState _world = new();
    private DungeonState _dungeon;

    /// <summary>敵の表示。並びは <see cref="_current"/> からプレイヤーを除いたもの。</summary>
    private readonly EnemyView3D[] _enemies = new EnemyView3D[DungeonRules.FighterCount - 1];
    private AreaBarrier3D[] _barriers = [];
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

    [Export] public float SpawnS { get; set; } = 4.5f;

    /// <summary>敵が自分で動くか。false なら動かない練習用のカカシになる。</summary>
    [Export] public bool EnemyAiEnabled { get; set; } = true;

    /// <summary>デバッグ用に、プレイヤーのHPとMPを毎ティック最大まで戻すか。</summary>
    [Export] public bool InfiniteHpMp { get; set; } = false;

    public override void _Ready()
    {
        if (Engine.PhysicsTicksPerSecond != FighterSim.TicksPerSecond)
        {
            GD.PushWarning($"physics_ticks_per_second を {FighterSim.TicksPerSecond} に補正しました。");
            Engine.PhysicsTicksPerSecond = FighterSim.TicksPerSecond;
        }

        _keyBindings.Changed += ShowKeyBindings;
        _keyBindings.Load();
        ShowKeyBindings();

        _spec = Spec?.ToSpec() ?? FighterSpec.Default;
        for (var i = 0; i < DungeonRules.MinionCount; i++)
        {
            _enemies[i] = new EnemyView3D(EnemyMeshes.CreateMinion(i)) { Name = $"Minion{i + 1}", StatusHeight = 1.6f + (i % 2 * 0.42f) };
        }

        _enemies[Boss - 1] = new EnemyView3D(BossMeshes.Create()) { Name = "Boss" };
        _barriers =
        [
            new AreaBarrier3D { Name = "Area1Exit", S = DungeonRules.Area1MaxS },
            new AreaBarrier3D { Name = "Area2Entrance", S = DungeonRules.Area2MinS, Outward = -1 },
            new AreaBarrier3D { Name = "Area2Exit", S = DungeonRules.Area2MaxS },
            new AreaBarrier3D { Name = "BossEntrance", S = DungeonRules.BossAreaMinS, Outward = -1 },
        ];
        foreach (var node in (ReadOnlySpan<Node3D>)[.. _enemies, .. _barriers])
        {
            Stage.AddChild(node);
        }

        _sparks = new HitSparks3D { Name = "HitSparks" };
        Stage.AddChild(_sparks);
        _shockwaves = new Shockwaves3D { Name = "Shockwaves" };
        Stage.AddChild(_shockwaves);
        BattleHud.Setup(_spec);
        Customizer.Setup(Fighter.Appearance);
        Customizer.AppearanceChanged += Fighter.ApplyAppearance;
        Hud.CooldownResetRequested += ResetCooldowns;
        Hud.InfiniteHpMpToggled += ToggleInfiniteHpMp;
        AddOptions();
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
            PlaceEnemiesInFront();
        }

        if (Input.IsActionJustPressed(ResetCooldownsAction))
        {
            ResetCooldowns();
        }

        // 更新の前にも戻し、ONにしたティックからスキルを出せるようにする。
        RefillPlayerIfInfinite();

        _current.CopyTo(_previous, 0);
        DungeonSim.Step(_rules, ReadInput(), EnemyAiEnabled, _current, _ai, ref _bossAi, _events, ref _world, ref _dungeon);
        RefillPlayerIfInfinite();
        PlayEvents();
    }

    /// <summary>オプションウインドウを作る。開いている間はツリーごと一時停止し、Simも演出も効果音も止める。</summary>
    private void AddOptions()
    {
        _options = new OptionsHud { Name = "OptionsHud" };
        AddChild(_options);
        _options.Setup(_keyBindings, Audio.BgmVolume, Audio.SeVolume, Audio.Muted);
        _options.BgmVolumeChanged += volume => Audio.BgmVolume = volume;
        _options.SeVolumeChanged += volume => Audio.SeVolume = volume;
        _options.MuteToggled += ToggleMute;
        _options.OpenChanged += open => GetTree().Paused = open;
    }

    /// <summary>今のキー割り当てを、戦闘HUDの表示へ反映する。</summary>
    private void ShowKeyBindings() => BattleHud.SetKeyLabels(
        [_keyBindings.GetLabel("skill_1"), _keyBindings.GetLabel("skill_2"), _keyBindings.GetLabel("skill_3"), _keyBindings.GetLabel("skill_4")],
        _keyBindings.SchemeName);

    private void ToggleMute()
    {
        Audio.Muted = !Audio.Muted;
        _options.SetMuted(Audio.Muted);
    }

    private void ToggleInfiniteHpMp() => InfiniteHpMp = !InfiniteHpMp;

    private void ResetCooldowns() => _current[Player].ResetSkillCooldowns();

    private void RefillPlayerIfInfinite()
    {
        if (InfiniteHpMp && !_dungeon.IsFinished)
        {
            _current[Player].RefillResources(_spec);
        }
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed(ToggleDebugAction))
        {
            Fighter.BoxesVisible = !Fighter.BoxesVisible;
            foreach (var enemy in _enemies)
            {
                enemy.BoxesVisible = Fighter.BoxesVisible;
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

        if (Input.IsActionJustPressed(ToggleControlsAction))
        {
            _keyBindings.ToggleScheme();
        }

        var alpha = (float)Engine.GetPhysicsInterpolationFraction();
        var dt = (float)delta;
        ref readonly var previous = ref _previous[Player];
        ref readonly var current = ref _current[Player];
        Fighter.Render(previous, current, alpha, Stage, _spec, dt);
        for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
        {
            // 暗転中は、時間の止まった敵の姿勢の補間も止める。
            _enemies[i - 1].Render(
                _previous[i], _current[i], alpha, Stage, _rules.Specs[i], _world.IsTimeStopped(i) ? 0f : dt,
                enraged: i == Boss && _dungeon.IsBossEnraged,
                entranceY: i == Boss ? GetBossEntranceHeight(alpha) : 0f);
        }

        foreach (var barrier in _barriers)
        {
            barrier.Render(Stage, barrier.S == (barrier.Outward > 0 ? _dungeon.ActiveMaxS : _dungeon.ActiveMinS), dt);
        }

        var skillFocus = _world.IsSkillFreezing ? 1f
            : current.ActiveMove != MoveId.None ? MoveCue.GetRechargeFocus(_spec.Moves[current.ActiveMove], current.MoveTick)
            : 0f;
        CameraRig.Follow(
            Stage,
            Mathf.Lerp(previous.S, current.S, alpha),
            Mathf.Lerp(previous.Y, current.Y, alpha),
            Mathf.Clamp(current.VelS / _spec.AirDashSpeed, -1f, 1f),
            skillFocus,
            Fighter.Charge,
            dt);
        Hud.Render(current, _spec, FindNearestEnemy(), _world, InfiniteHpMp);
        BattleHud.Render(current, _spec, skillFocus, EnemyAiEnabled, dt);
        BattleHud.Dungeon.Render(_dungeon, _current[Boss], _rules.Specs[Boss], dt);
    }

    /// <summary>登場演出中のボスを、実際の位置よりどれだけ上に描くか。加速しながら落ちてくる。</summary>
    private float GetBossEntranceHeight(float alpha)
    {
        if (_dungeon.Phase != DungeonPhase.BossIntro)
        {
            return 0f;
        }

        var t = Mathf.Min((_dungeon.PhaseTicks + alpha) / BossLandingTick, 1f);
        return BossEntranceHeight * (1f - (t * t));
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
        for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
        {
            _enemies[i - 1].OnEvents(_events[i]);
            if (_previous[i].IsVanished && !_current[i].IsVanished)
            {
                ShowArrival(i);
            }
        }

        PlaySkillEffects();

        Audio.BeginTick();
        for (var i = 0; i < _current.Length; i++)
        {
            Audio.OnFighterTick(_previous[i], _current[i], _events[i], _rules.Specs[i]);
            if ((_events[i] & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed)) == 0)
            {
                continue;
            }

            var contact = FindContact(i, out var hitstop);
            _sparks.Spawn(Stage, contact.CenterS, contact.CenterY, hitstop);
            CameraRig.AddHitShake(hitstop);
        }

        PlayBossEffects();
    }

    /// <summary>敵が現れた瞬間の演出。前の位置から滑って見えないよう、補間せずに移す。</summary>
    private void ShowArrival(int index)
    {
        _previous[index] = _current[index];
        ref readonly var state = ref _current[index];
        if (index == Boss)
        {
            _enemies[index - 1].Snap(state);
            return;
        }

        _enemies[index - 1].Appear(state);
        _shockwaves.SpawnArrival(Stage, state.S, state.Y, MinionArrivalColor, 1.1f);
    }

    /// <summary>ボスの着地・突進・叩きつけの、衝撃波と画面の揺れを出す。</summary>
    private void PlayBossEffects()
    {
        ref readonly var boss = ref _current[Boss];
        if (_dungeon is { Phase: DungeonPhase.BossIntro, PhaseTicks: BossLandingTick })
        {
            _enemies[Boss - 1].OnEvents(FighterEvents.Landed);
            _shockwaves.SpawnArrival(Stage, boss.S, boss.Y, BossArrivalColor, 2.6f);
            CameraRig.AddHitShake(BossLandingShake);
            Audio.PlayBossLanding();
        }

        if (boss.ActiveMove == MoveId.BossQuake && MoveCue.Reached(_previous[Boss], boss, _rules.Specs[Boss].Moves[MoveId.BossQuake].Hitbox.StartTick))
        {
            _shockwaves.Spawn(Stage, boss, _rules.Specs[Boss].Moves[MoveId.BossQuake], hitIndex: 0);
            CameraRig.AddHitShake(BossQuakeShake);
        }

        if (boss is { ActiveMove: MoveId.BossCharge, HitstopTimer: 0 })
        {
            var move = _rules.Specs[Boss].Moves[MoveId.BossCharge];
            if (boss.MoveTick >= move.StepStartTick && boss.MoveTick <= move.StepEndTick && (boss.MoveTick - move.StepStartTick) % ChargeTrailInterval == 0)
            {
                _shockwaves.SpawnChargeTrail(Stage, boss);
                CameraRig.AddHitShake(5);
            }
        }
    }

    /// <summary>プレイヤーのスキルの、カットインと各段の衝撃波を出す。</summary>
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

        if (move.SecondHitbox is not null && MoveCue.Reached(_previous[Player], player, move.Hitbox.StartTick))
        {
            _shockwaves.Spawn(Stage, player, move, hitIndex: 0);
        }

        if (MoveCue.Reached(_previous[Player], player, MoveCue.GetBurstTick(move)))
        {
            _shockwaves.Spawn(Stage, player, move, move.SecondHitbox is null ? 0 : 1);
            CameraRig.AddHitShake((move.SecondHitbox ?? move.Hitbox).EffectiveTargetHitstopTicks);
            BattleHud.Flash(SwingPose.Get(move.Id).Color);
        }
    }

    /// <summary>攻撃を受けたファイターの、当たった場所と重さを求める。重さは残りヒットストップではなく技から決め、SAで短くなった分や前の技の残りに左右されないようにする。</summary>
    private CombatBox FindContact(int target, out int hitstop)
    {
        ref readonly var state = ref _current[target];
        var hurtbox = CombatBox.GetHurtbox(state, _rules.Specs[target]);
        hitstop = state.HitstopTimer;
        for (var i = 0; i < _current.Length; i++)
        {
            if (_current[i].Team != state.Team
                && (_events[i] & FighterEvents.HitLanded) != 0
                && CombatBox.TryGetHitbox(_current[i], _rules.Specs[i], out var hitbox, out _, out var hitIndex)
                && hitbox.Overlaps(hurtbox))
            {
                hitstop = MoveCue.GetHitWeight(_rules.Specs[i].Moves[_current[i].ActiveMove], hitIndex);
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
            _enemies[index - 1].Snap(_current[index]);
        }
    }

    private FighterState? FindNearestEnemy()
    {
        FighterState? nearest = null;
        var nearestDistance = float.MaxValue;
        for (var i = Player + 1; i < _current.Length; i++)
        {
            var distance = Mathf.Abs(_current[i].S - _current[Player].S);
            if (!_current[i].IsVanished && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = _current[i];
            }
        }

        return nearest;
    }

    /// <summary>ダンジョンを最初からやり直す。</summary>
    private void ResetAll()
    {
        _rules = new DungeonRules(Stage.Map, _spec);
        DungeonSim.Start(_rules, SpawnS, _current, _ai, out _bossAi, out _world, out _dungeon);
        _current.CopyTo(_previous, 0);
        Array.Clear(_events);
        _sparks.Clear();
        _shockwaves.Clear();
        BattleHud.Clear();
        for (var i = 0; i < _current.Length; i++)
        {
            SnapView(i);
        }
    }

    /// <summary>デバッグ用に、残っている敵を全快させ、プレイヤーと同じ床の目の前に並べ直す。</summary>
    private void PlaceEnemiesInFront()
    {
        if (_dungeon.IsFinished)
        {
            return;
        }

        var map = _rules.GetActiveMap(_dungeon);
        var player = _current[Player];
        var floorY = map.GetFloorBelow(player.S, player.Y);
        var distance = 1.6f;
        for (var i = DungeonRules.FirstMinion; i < DungeonRules.FighterCount; i++)
        {
            if (_current[i].IsDefeated)
            {
                continue;
            }

            var state = FighterState.CreateGrounded(map, player.S + (player.Facing * distance), _rules.Specs[i], -player.Facing, FighterState.EnemyTeam);
            state.Y = state.SpawnY = map.GetFloorBelow(state.S, floorY);
            state.AttackInstanceId = _current[i].AttackInstanceId;
            _current[i] = state;
            SnapView(i);
            distance += 1.3f;
        }
    }
}
