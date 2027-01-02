using System;
using System.Collections.Generic;
using System.Threading;
using Els.Game.Audio;
using Els.Game.Character;
using Els.Game.Data;
using Els.Game.Net;
using Els.Game.Update;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>
/// 入力収集 → 60Hz固定のSim更新 → 補間描画、の順に全体を駆動する。
/// Simの状態を持つのはこのクラスだけで、各Viewは渡された状態を表示するだけにする。
/// ここでは練習場の進行と、全モード共通の描画を受け持つ。ランは BattleRunner.Run.cs、オンラインの試合は BattleRunner.Online.cs にある。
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
        ("dash", InputButtons.Dash),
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
    private static readonly StringName ResetCooldownsAction = "reset_cooldowns";
    private static readonly StringName ToggleInfiniteResourcesAction = "toggle_infinite_resources";

    /// <summary>エリアボスの体は移動範囲の右端からはみ出すので、その分だけ右の壁を奥へ離す距離(m)。</summary>
    private const float AreaBossBarrierClearance = 2.2f;

    /// <summary>ボスが登場演出で空から降りてくる高さ(m)と、着地するまでのティック数。</summary>
    private const float BossEntranceHeight = 9f;
    private const int BossLandingTick = 24;

    /// <summary>ボスの突進中、土煙を残す間隔のティック数。</summary>
    private const int ChargeTrailInterval = 3;

    /// <summary>ボスの大技の、画面の揺れの強さ（ヒットストップのティック数に換算）。</summary>
    private const int BossQuakeShake = 20;
    private const int BossLandingShake = 26;
    private const int BossSlamShake = 24;

    /// <summary>試合中に、これより離れた場所の衝撃では画面を揺らさない距離(m)。</summary>
    private const float MatchShakeRange = 14f;

    private static readonly Color MinionArrivalColor = new("9be06a");
    private static readonly Color MpGainBuffColor = new("2f8cff");

    /// <summary>隕石の爆発で地面を割る、最小の爆発の半径(m)。小さな流れ星では割らない。</summary>
    private const float GroundBurstMinRadius = 1.5f;

    /// <summary>進化スキルの衝撃波1段ごとの、画面の揺れの大きさ。</summary>
    private const int ShockBurstShake = 9;
    private static readonly Color BossArrivalColor = new("ffb04a");

    private static readonly StringName RespawnDummyAction = "respawn_dummy";

    private readonly KeyBindings _keyBindings = new();
    private readonly SkillLoadouts _skillLoadouts = new();
    private readonly GameOptions _gameOptions = new();
    private OptionsHud _options = null!;
    private SkillWindowHud _skillWindow = null!;
    private UpdateHud _update = null!;

    private FighterSpec _spec = FighterSpec.Default;
    private DungeonRules _rules = null!;

    // --- 今の戦闘。並びはプレイヤー・雑魚・ボスで、対戦に敵の枠はない。長さは戦闘ごとに変わる ---
    private FighterSpec[] _specs = [];
    private FighterState[] _previous = [];
    private FighterState[] _current = [];
    private FighterEvents[] _events = [];
    private ProjectileState[] _previousProjectiles = [];
    private ProjectileState[] _projectiles = [];
    private int _playerCount = 1;
    private int _localPlayer;
    private bool _hasEnemies = true;

    /// <summary>練習場か。敵は動かず、倒しても復活する。</summary>
    private bool _training = true;

    /// <summary>カメラが追うプレイヤー。</summary>
    private int _focusPlayer;

    /// <summary>練習場の雑魚のAI。ランとオンラインは、それぞれの状態の中に持つ。</summary>
    private readonly EnemyAiState[] _ai = new EnemyAiState[DungeonRules.SoloMinionCount];
    private BossAiState _bossAi;
    private WorldState _world = new();
    private DungeonState _dungeon;

    /// <summary>プレイヤーの表示。先頭は <see cref="Fighter"/> で、残りは必要になったときに作る。</summary>
    private readonly List<FighterView3D> _fighters = [];

    /// <summary>雑魚の表示。戦闘の種類と人数で数が変わるので、必要になったときに足し、余りは隠しておく。</summary>
    private readonly List<EnemyView3D> _minions = [];

    /// <summary>ボスの表示。並びは精鋭・大型・エリアボス・休憩マップのカカシで、今のステージのものだけを <see cref="_boss"/> に入れる。</summary>
    private EnemyView3D[] _bosses = [];
    private EnemyView3D _boss = null!;

    /// <summary>移動範囲の左端と右端の壁。</summary>
    private AreaBarrier3D[] _barriers = [];
    private HitSparks3D _sparks = null!;
    private DamageNumbers3D _damageNumbers = null!;
    private EffectParticles3D _particles = null!;

    /// <summary>暗転の明るさ。1で通常、暗転中は背景と空と太陽だけを落とす。</summary>
    private float _freezeDim = 1f;

    private DirectionalLight3D _sun = null!;
    private Godot.Environment _environment = null!;
    private ProceduralSkyMaterial _sky = null!;
    private float _sunEnergy = 1f;
    private CameraAttributesPractical? _lens;
    private float _dofAmount;
    private Color _fogColor;
    private Shockwaves3D _shockwaves = null!;
    private GroundBurst3D _groundBursts = null!;
    private SkillTypography3D _skillTypography = null!;
    private Projectiles3D _projectileView = null!;
    private GravityFields3D _gravityFields = null!;
    private TargetMarks3D _targetMarks = null!;

    [Export] public Stage3D Stage { get; set; } = null!;
    [Export] public FighterView3D Fighter { get; set; } = null!;
    [Export] public LineCameraRig CameraRig { get; set; } = null!;
    [Export] public DebugHud Hud { get; set; } = null!;
    [Export] public BattleHud BattleHud { get; set; } = null!;
    [Export] public BattleAudio Audio { get; set; } = null!;

    /// <summary>移動・戦闘性能。未設定なら <see cref="FighterSpec.Default"/> を使う。</summary>
    [Export] public FighterSpecResource? Spec { get; set; }

    [Export] public float SpawnS { get; set; } = 4.5f;

    /// <summary>敵が自分で動くか。false なら動かない練習用のカカシになる。</summary>
    [Export] public bool EnemyAiEnabled { get; set; } = true;

    /// <summary>デバッグ用に、プレイヤーのHPとMPを常に最大に保つか。やり直しても残る。</summary>
    [Export] public bool InfiniteHpMp { get; set; } = false;

    /// <summary>デバッグ用に、スキルの再使用待ちをなくすか。やり直しても残る。</summary>
    [Export] public bool ZeroCooldowns { get; set; } = false;

    private int FirstEnemy => _playerCount;

    /// <summary>ボスの枠。雑魚の枠の数は戦闘ごとに違うが、ボスは必ず最後に並ぶ。<see cref="_hasEnemies"/> のときだけ使える。</summary>
    private int Boss => _current.Length - 1;

    /// <summary>操作を受け付けないウインドウが開いているか。</summary>
    private bool IsMenuOpen => _options.Visible || _lobby.IsOpen || _skillWindow is { Visible: true } || _update is { Visible: true };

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
        _skillLoadouts.Load();

        // オプションで変えた内容は、前回終了時の状態から始める。
        _gameOptions.Load();
        if (ReturnRequested is null)
        {
            // タイトルから来たときは、起動時に反映し終えている。
            DisplaySettings.ApplyAtStartup(GetWindow(), _gameOptions);
        }

        ZeroCooldowns = _gameOptions.ZeroCooldowns;
        InfiniteHpMp = _gameOptions.InfiniteHpMp;
        EnemyAiEnabled = _gameOptions.EnemyAiEnabled;
        Audio.BgmVolume = _gameOptions.BgmVolume;
        Audio.SeVolume = _gameOptions.SeVolume;
        Audio.Muted = _gameOptions.Muted;

        _spec = Spec?.ToSpec() ?? FighterSpec.Default;
        Save ??= SaveManager.Load(_gameOptions);
        _spec = _spec with { Weapon = Save.Weapon, Skills = _skillLoadouts.TableFor(Save.Weapon) };
        _bosses =
        [
            new EnemyView3D(BossMeshes.Create()) { Name = "EliteBoss" },
            new EnemyView3D(BossMeshes.CreateLargeBoss()) { Name = "LargeBoss" },
            new EnemyView3D(BossMeshes.CreateAreaBoss()) { Name = "AreaBoss" },
            new EnemyView3D(ScarecrowMeshes.Create()) { Name = "RestScarecrow", StatusHeight = ScarecrowMeshes.Height + 0.3f },
        ];
        _boss = _bosses[0];
        _barriers = [new AreaBarrier3D { Name = "LeftBarrier", Outward = -1 }, new AreaBarrier3D { Name = "RightBarrier", Outward = 1 }];
        foreach (var node in (ReadOnlySpan<Node3D>)[.. _bosses, .. _barriers])
        {
            Stage.AddChild(node);
        }

        _sparks = new HitSparks3D { Name = "HitSparks" };
        Stage.AddChild(_sparks);
        _damageNumbers = new DamageNumbers3D { Name = "DamageNumbers" };
        Stage.AddChild(_damageNumbers);
        _particles = new EffectParticles3D { Name = "EffectParticles" };
        Stage.AddChild(_particles);
        _sun = GetNode<DirectionalLight3D>("Sun");
        var worldEnvironment = GetNode<WorldEnvironment>("WorldEnvironment");
        _environment = (Godot.Environment)worldEnvironment.Environment.Duplicate();
        worldEnvironment.Environment = _environment;
        _sky = (ProceduralSkyMaterial)_environment.Sky.SkyMaterial.Duplicate();
        _environment.Sky = new Sky { SkyMaterial = _sky };
        if (CameraRig.Camera?.Attributes is CameraAttributesPractical lens)
        {
            _lens = (CameraAttributesPractical)lens.Duplicate();
            _dofAmount = _lens.DofBlurAmount;
            CameraRig.Camera.Attributes = _lens;
        }

        _shockwaves = new Shockwaves3D { Name = "Shockwaves" };
        Stage.AddChild(_shockwaves);
        _groundBursts = new GroundBurst3D { Name = "GroundBursts" };
        Stage.AddChild(_groundBursts);
        _skillTypography = new SkillTypography3D { Name = "SkillTypography" };
        Stage.AddChild(_skillTypography);
        _projectileView = new Projectiles3D { Name = "Projectiles" };
        Stage.AddChild(_projectileView);
        _gravityFields = new GravityFields3D { Name = "GravityFields" };
        Stage.AddChild(_gravityFields);
        _targetMarks = new TargetMarks3D { Name = "TargetMarks" };
        Stage.AddChild(_targetMarks);
        AddStageHazards();
        AddRestCamp();
        AddShopArea();
        BattleHud.Setup(_spec);
        _fighters.Add(Fighter);
        Fighter.SetWeapon(_spec.Weapon);
        _soloAppearance = Save.Appearance;
        Fighter.ApplyAppearance(_soloAppearance);
        Hud.CooldownResetRequested += ResetCooldowns;
        Hud.InfiniteHpMpToggled += ToggleInfiniteHpMp;
        AddOnline();
        AddOptions();
        AddSkillWindow();
        AddLobby();
        AddUpdate();
        AddRunOverlays();
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--els-shot") >= 0)
        {
            AddChild(new DebugShot { Name = "DebugShot" });
        }
        if (Launch == StageLaunch.Run)
        {
            StartRun();
        }
        else if (Launch == StageLaunch.PrepCamp)
        {
            StartPrepCamp();
        }
        else
        {
            StartTraining();
        }

        if (Launch == StageLaunch.Online)
        {
            _lobby.SetOpen(true);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_session is { } session)
        {
            StepMatch(session);
            return;
        }

        if (IsMenuOpen)
        {
            // オンライン中はツリーを止められないので、ロビーの裏のソロはここで止める。
            HoldFrame();
            return;
        }

        if (_inPrepCamp)
        {
            if (Input.IsActionJustPressed(ResetAction) && !_prepMenu.Visible)
            {
                DepartFromPrepCamp();
            }
        }
        else if (Input.IsActionJustPressed(ResetAction) && _run is null or { Run.IsFinished: true })
        {
            // Rキーで出撃する。途中の強化を失わないよう、ランの最中は効かない。
            StartRun();
        }
        else if (Input.IsActionJustPressed(RespawnDummyAction))
        {
            PlaceEnemiesInFront();
        }

        if (Input.IsActionJustPressed(ResetCooldownsAction))
        {
            ResetCooldowns();
        }

        if (_run is { } run)
        {
            StepRun(run);
            return;
        }

        ApplyDebugSettings(ref _world);
        HoldFrame();
        DungeonSim.Step(_rules, ReadInput(), enemyAiEnabled: false, _current, _ai, ref _bossAi, _events, ref _world, ref _dungeon, _projectiles);
        ReviveTrainingDummies();
        PlayEvents();
        UpdateBgm();
    }

    /// <summary>前回の状態を今の状態に揃える。続けて進めなければ、描画はその場で止まる。</summary>
    private void HoldFrame()
    {
        _current.CopyTo(_previous, 0);
        _projectiles.CopyTo(_previousProjectiles, 0);
    }

    /// <summary>ソロの武器を持ち替える。出している技は安全に打ち切り、すでに放った弾と再使用待ちはそのまま残す。準備エリアでも変えられるが、ラン中と試合中は変えられない。</summary>
    private void SetWeapon(WeaponKind weapon)
    {
        if (_session is not null || (_run is not null && !_inPrepCamp))
        {
            _options.SetWeapon(_spec.Weapon);
            return;
        }

        _options.SetWeapon(weapon);
        if (_spec.Weapon == weapon)
        {
            return;
        }

        ref var world = ref _world;
        if (_run is { } camp)
        {
            world = ref camp.World;
        }

        FighterSim.CancelAttack(ref _current[_localPlayer], _localPlayer, _spec, ref world);
        _spec = _spec with { Weapon = weapon, Skills = _skillLoadouts.TableFor(weapon) };
        _skillWindow.SetCurrentWeapon(weapon);
        Fighter.SetWeapon(weapon);
        if (_run is { } run)
        {
            // 持ち替えた武器のスキルを、すぐに試せるようにする。
            _current[_localPlayer].ResetSkillCooldowns();
            RebuildPrepCamp(run);
        }
        else
        {
            _rules = new DungeonRules(Stage.Map, _spec);
            _specs = _rules.Specs.ToArray();
            BattleHud.Setup(_spec);
        }

        SavePlayer();
    }

    /// <summary>ランではノードの種類とチャプターの時間帯で、練習場では道中とボス戦で曲を替え、対戦では大型ボスの曲を使う。決着後は、直前の曲を流し続ける。</summary>
    private void UpdateBgm()
    {
        if (!_hasEnemies)
        {
            Audio.PlayBgm(BgmTrack.LargeBoss);
        }
        else if (!_dungeon.IsFinished)
        {
            Audio.PlayBgm(_run is { } run
                ? GetRunBgm(run.Run.Chapter, run.Run.Node)
                : _dungeon.Phase is DungeonPhase.BossIntro or DungeonPhase.BossFight ? BgmTrack.LargeBoss : BgmTrack.StageMorning);
        }
    }

    /// <summary>ランの今の場所に合う曲。道中の時間帯の分け方は <see cref="StageTheme.Get"/> に揃える。</summary>
    private static BgmTrack GetRunBgm(int chapter, NodeKind node) => node switch
    {
        NodeKind.Rest => BgmTrack.Rest,
        NodeKind.EliteBoss => BgmTrack.EliteBoss,
        NodeKind.LargeBoss => BgmTrack.LargeBoss,
        NodeKind.AreaBoss => BgmTrack.AreaBoss,
        _ => chapter switch
        {
            2 => BgmTrack.StageDusk,
            >= 3 => BgmTrack.StageNight,
            _ => BgmTrack.StageMorning,
        },
    };

    /// <summary>オプションウインドウを作る。オフラインなら、開いている間はツリーごと一時停止し、Simも演出も効果音も止める。</summary>
    private void AddOptions()
    {
        _options = new OptionsHud { Name = "OptionsHud" };
        AddChild(_options);
        _options.Setup(_keyBindings, Audio.BgmVolume, Audio.SeVolume, Audio.Muted);
        _options.BgmVolumeChanged += volume => { Audio.BgmVolume = volume; SaveOptions(); };
        _options.SeVolumeChanged += volume => { Audio.SeVolume = volume; SaveOptions(); };
        _options.MuteToggled += ToggleMute;
        _options.SetDisplay(_gameOptions);
        _options.DisplayModeChanged += mode => { _gameOptions.DisplayMode = mode; ApplyDisplay(); };
        _options.ResolutionChanged += size => { (_gameOptions.ResolutionWidth, _gameOptions.ResolutionHeight) = (size.X, size.Y); ApplyDisplay(); };
        _options.GraphicsQualityChanged += quality => { _gameOptions.GraphicsQuality = quality; ApplyDisplay(); };
        _options.VSyncChanged += on => { _gameOptions.VSync = on; ApplyDisplay(); };
        _options.SetAppearance(Fighter.Appearance);
        _options.SetWeapon(_spec.Weapon);
        _options.AppearanceChanged += SetAppearance;
        _options.WeaponSelected += SetWeapon;
        _options.TrainingChanged += on =>
        {
            if (on)
            {
                StartTraining();
            }
            else if (ReturnRequested is not null)
            {
                StartPrepCamp();
            }
            else
            {
                StartRun();
            }

            // 試合中は切り替わらないので、スイッチを実際の状態へ戻す。
            ShowSwitches();
        };
        _options.SetUnlocks(Save!.Unlocks, Save.UnlockAllCosmetics);
        _options.UnlockAllChanged += SetUnlockAllCosmetics;
        if (ReturnRequested is not null)
        {
            var prepare = _options.AddFooterAction("準備エリアへ戻る", ReturnToPrepCamp);
            _options.OpenChanged += _ => prepare.Visible = !_inPrepCamp;
        }

        if (TitleRequested is not null)
        {
            _options.AddFooterAction("タイトルへ戻る", () => TitleRequested?.Invoke());
        }

        _options.ZeroCooldownsChanged += on => { ZeroCooldowns = on; SaveOptions(); };
        _options.InfiniteHpMpChanged += on => { InfiniteHpMp = on; SaveOptions(); };
        _options.EnemyAiChanged += on =>
        {
            EnemyAiEnabled = on;
            BattleHud.ShowEnemyAi(on);
            SaveOptions();
        };
        ShowSwitches();
        _options.OpenChanged += _ => UpdatePause();
    }

    /// <summary>スキル配置ウインドウを作る。開いている間の一時停止はオプションと同じ扱いにする。</summary>
    private void AddSkillWindow()
    {
        _skillWindow = new SkillWindowHud { Name = "SkillWindowHud", IsBlocked = () => _options.Visible };
        AddChild(_skillWindow);
        _skillWindow.Setup(_skillLoadouts, _keyBindings);
        _skillWindow.SetCurrentWeapon(_spec.Weapon);
        _options.IsBlocked = () => _skillWindow.Visible;
        _skillLoadouts.Changed += OnSkillLoadoutChanged;
        _skillWindow.RunSkillChosen += EquipRunSkill;
        _skillWindow.OpenChanged += _ => UpdatePause();
    }

    /// <summary>
    /// 更新の通知を作り、配布したビルドなら新しいバージョンを1度だけ探す。最後に足し、キー入力を最初に受け取れるようにする。
    /// タイトルから来たときは、タイトルが調べ終えているので何もしない。
    /// </summary>
    private void AddUpdate()
    {
        if (ReturnRequested is not null)
        {
            return;
        }

        _update = new UpdateHud { Name = "UpdateHud" };
        AddChild(_update);
        _update.OpenChanged += _ => UpdatePause();
        if (!OS.HasFeature("editor"))
        {
            CheckForUpdate();
        }
    }

    private async void CheckForUpdate()
    {
        var info = await AutoUpdater.CheckForUpdateAsync(CancellationToken.None);
        if (info is not null && IsInstanceValid(this) && IsInsideTree())
        {
            _update.Open(info);
        }
    }

    /// <summary>
    /// 保存しているスキル配置の変更を反映する。ソロではその場で、試合中は次の試合から効く（進行中の試合の構成は変えない）。
    /// ラン中の配置はランが別に持ち、<see cref="EquipRunSkill"/> で変える。
    /// 再使用待ちは枠に残るので、入れ替えで待ちを消すことはできない。
    /// </summary>
    private void OnSkillLoadoutChanged(WeaponKind weapon)
    {
        if (weapon == _spec.Weapon)
        {
            _spec = _spec with { Skills = _skillLoadouts.TableFor(weapon) };
            if (_run is { } run)
            {
                if (_inPrepCamp)
                {
                    RebuildPrepSkills(run);
                }
            }
            else if (_session is null)
            {
                _rules = new DungeonRules(Stage.Map, _spec);
                _specs = _rules.Specs.ToArray();
                BattleHud.Setup(_spec);
            }
        }

        if (_net.State == NetSessionState.Lobby)
        {
            _lobby.RefreshProfile();
        }
    }

    /// <summary>今のキー割り当てを、戦闘HUDの表示へ反映する。</summary>
    private void ShowKeyBindings() => BattleHud.SetKeyLabels(
        [_keyBindings.GetLabel("skill_1"), _keyBindings.GetLabel("skill_2"), _keyBindings.GetLabel("skill_3"), _keyBindings.GetLabel("skill_4")]);

    private void ToggleMute()
    {
        Audio.Muted = !Audio.Muted;
        _options.SetMuted(Audio.Muted);
        SaveOptions();
    }

    private void ToggleInfiniteHpMp()
    {
        InfiniteHpMp = !InfiniteHpMp;
        ShowSwitches();
        SaveOptions();
    }

    /// <summary>変わった画面・グラフィックの設定を、反映して保存する。</summary>
    private void ApplyDisplay()
    {
        DisplaySettings.Apply(GetWindow(), _gameOptions);
        SaveOptions();
    }

    /// <summary>オプションの今の状態を保存し、次回起動時も同じ状態で始める。</summary>
    private void SaveOptions()
    {
        _gameOptions.BgmVolume = Audio.BgmVolume;
        _gameOptions.SeVolume = Audio.SeVolume;
        _gameOptions.Muted = Audio.Muted;
        _gameOptions.ZeroCooldowns = ZeroCooldowns;
        _gameOptions.InfiniteHpMp = InfiniteHpMp;
        _gameOptions.EnemyAiEnabled = EnemyAiEnabled;
        _gameOptions.Save();
    }

    /// <summary>武器と見た目を保存する。</summary>
    private void SavePlayer()
    {
        Save!.Weapon = _spec.Weapon;
        Save.Appearance = _soloAppearance;
        Save.Save();
    }

    /// <summary>レアな着せ替えの一時解放を切り替える。戻したときは、未解放のパーツを外す。</summary>
    private void SetUnlockAllCosmetics(bool unlockAll)
    {
        Save!.SetUnlockAllCosmetics(unlockAll);
        _options.SetUnlocks(Save.Unlocks, unlockAll);
        _options.SetAppearance(Save.Appearance);
        SetAppearance(Save.Appearance);
    }

    /// <summary>今のスイッチの状態を、オプションウインドウへ反映する。</summary>
    private void ShowSwitches() => _options.SetSwitches(ZeroCooldowns, InfiniteHpMp, EnemyAiEnabled, _training);

    private void ResetCooldowns()
    {
        if (_session is null)
        {
            _current[_localPlayer].ResetSkillCooldowns();
        }
    }

    /// <summary>デバッグ用の設定をSimへ渡す。戦闘を始め直すと消えるので、毎ティック渡し直す。</summary>
    private void ApplyDebugSettings(ref WorldState world)
    {
        world.ZeroCooldowns = ZeroCooldowns;
        world.InfiniteHpMp = InfiniteHpMp || _training || _inPrepCamp;
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            _net.Poll();
        }

        // オンライン中はオプションを開いてもツリーが止まらないので、ウインドウと同じキーに二重に反応しないようにする。
        if (!IsMenuOpen)
        {
            HandleShortcuts();
        }

        var rawAlpha = (float)Engine.GetPhysicsInterpolationFraction();
        var dt = (float)delta;
        var slowFactor = _wipeoutSlowFactor;
        var alpha = _isChangingFloor ? 1f
            : slowFactor > 1
            ? Mathf.Clamp((_wipeoutSlowSubTick + rawAlpha) / slowFactor, 0f, 1f)
            : rawAlpha;
        var animDt = slowFactor > 1 ? dt / slowFactor : dt;
        UpdatePrepView(dt);
        UpdateFocus();
        ref readonly var preFocusPrev = ref _previous[_focusPlayer];
        ref readonly var preFocusCurr = ref _current[_focusPlayer];
        var focusS = Mathf.Lerp(preFocusPrev.S, preFocusCurr.S, alpha);
        var focusY = Mathf.Lerp(preFocusPrev.Y, preFocusCurr.Y, alpha);
        Stage.UpdateMidSplitFocus(focusS, preFocusCurr.DepthLane, dt);
        for (var i = 0; i < _playerCount; i++)
        {
            // 暗転中は、時間の止まった仲間の姿勢の補間も止める。
            _fighters[i].Render(_previous[i], _current[i], alpha, Stage, _specs[i], _session is not null && _world.IsTimeStopped(i) ? 0f : animDt);
        }

        if (_hasEnemies)
        {
            RenderEnemies(alpha, animDt);
        }

        UpdateGlitch(alpha, dt);
        _projectileView.Render(_previousProjectiles, _projectiles, alpha, Stage);
        _gravityFields.Render(_current.AsSpan(0, _playerCount), _specs, Stage, animDt);
        _targetMarks.Render(_previous, _current, _specs, alpha, Stage, animDt);
        UpdateFocus();
        ref readonly var previous = ref _previous[_focusPlayer];
        ref readonly var focus = ref _current[_focusPlayer];
        var focusMove = focus.ActiveMove != MoveId.None ? _specs[_focusPlayer].Moves[focus.ActiveMove] : null;
        var skillFocus = _world.IsSkillFreezing ? 1f
            // 暗転は、技の判定が出始めるまで明けない（時間停止が先に終わっても見た目は保つ）。
            : focusMove is { SkillFreezeTicks: > 0 } && focus.MoveTick < MoveCue.GetBurstTick(focusMove) ? 1f
            : focusMove is not null ? MoveCue.GetRechargeFocus(focusMove, focus.MoveTick)
            : 0f;
        CameraRig.Follow(
            Stage,
            Mathf.Lerp(previous.S, focus.S, alpha),
            Mathf.Lerp(previous.Y, focus.Y, alpha),
            Mathf.Clamp(focus.VelS / _specs[_focusPlayer].AirDashSpeed, -1f, 1f),
            skillFocus,
            _fighters[_focusPlayer].Charge,
            dt);
        ref readonly var local = ref _current[_localPlayer];
        Hud.Render(local, _specs[_localPlayer], FindNearestEnemy(), _world);
        var focusWorldPos = Stage.GlobalTransform * (Stage.SampleFrame(focusS).Position + (Vector3.Up * (focusY + CameraRig.FocusHeight)));
        _skillTypography.Render(CameraRig.Camera, focusWorldPos, dt);
        BattleHud.Render(local, _specs[_localPlayer], skillFocus, EnemyAiEnabled, dt);
        // 暗転は技が終わって行動できるようになるまで保つ。WIPEOUT中はカードや行き先を選択するまで背景暗転を維持する。
        var skillDim = _run is { Run.Phase: RunPhase.Intermission } && !IsInFreeArea ? 0f
            : _world.IsSkillFreezing || focusMove is { SkillFreezeTicks: > 0 } ? 1f : 0f;
        var wipeoutDim = _wipeoutDimActive ? 0.70f : 0f;
        var dimFocus = Mathf.Max(skillDim, wipeoutDim);
        UpdateFreezeLighting(dimFocus, dt);
        if (_session is not null)
        {
            RenderMatchHud(dt);
        }
    }

    /// <summary>ステージを既定（平地・標準の朝）へ戻す。練習場・オンラインの地形は、必ずこの後に <see cref="Stage3D.Map"/> から作る。</summary>
    private void ResetStage()
    {
        LeaveRestCamp();
        LeaveShopArea();
        Stage.ResetToDefaultStage();
        ApplyStageTheme();
    }

    /// <summary>太陽・空・霧を今のステージの色に合わせる。暗転中でも、暗さはそのまま引き継ぐ。</summary>
    private void ApplyStageTheme()
    {
        var theme = Stage.Theme;
        _sun.LightColor = theme.SunColor;
        _sun.RotationDegrees = new Vector3(theme.SunAngles.X, theme.SunAngles.Y, 0f);
        _sunEnergy = theme.SunEnergy;
        _sky.SkyTopColor = theme.SkyTop;
        _sky.SkyHorizonColor = theme.SkyHorizon;
        _sky.GroundBottomColor = theme.SkyGround;
        _sky.GroundHorizonColor = theme.SkyHorizon.Lerp(theme.SkyGround, 0.15f);
        _environment.FogDensity = theme.FogDensity;
        _fogColor = theme.FogColor;
        ApplyFreezeLighting(_freezeDim);
    }

    /// <summary>
    /// 暗転はライティングで落とす。背景マテリアルの明るさ・空・太陽を下げ、
    /// キャラクターとエフェクト（発光・無シェーディング）は暗くならない。
    /// </summary>
    private void UpdateFreezeLighting(float skillFocus, float dt)
    {
        const float darkest = 0.05f;
        var target = Mathf.Lerp(1f, darkest, skillFocus);

        // 暗くなるのは一瞬。明けるのは、行動できるようになってから60fかけて戻す。
        var nextDim = target < _freezeDim
            ? Mathf.Lerp(_freezeDim, target, ViewParts.Damp(40f, dt))
            : Mathf.Min(target, _freezeDim + (dt * (1f - darkest)));
        ApplyFreezeLighting(nextDim);
    }

    private void ApplyFreezeLighting(float dim)
    {
        _freezeDim = dim;
        RenderingServer.GlobalShaderParameterSet("freeze_dim", _freezeDim);
        _sun.LightEnergy = _sunEnergy * _freezeDim;
        _environment.BackgroundEnergyMultiplier = _freezeDim;
        _environment.FogLightColor = _fogColor * _freezeDim;
        _restCamp.SetDim(_freezeDim);

        // 暗い背景の手前に出すスキル名やエフェクトが滲まないよう、暗転中はボケも引く。
        if (_lens is not null)
        {
            _lens.DofBlurAmount = _dofAmount * _freezeDim;
            _lens.DofBlurFarEnabled = _freezeDim > 0.25f;
        }
    }

    private void RenderEnemies(float alpha, float dt)
    {
        for (var i = FirstEnemy; i < _current.Length; i++)
        {
            // 暗転中は、時間の止まった敵の姿勢の補間も止める。
            GetEnemyView(i).Render(
                _previous[i], _current[i], alpha, Stage, _specs[i], _world.IsTimeStopped(i) ? 0f : dt,
                enraged: i == Boss && _dungeon.IsBossEnraged,
                entranceY: i == Boss ? GetBossEntranceHeight(alpha) : 0f);
        }

        foreach (var barrier in _barriers)
        {
            if (_training || _restCamp.Visible || _shopArea.Visible)
            {
                barrier.Visible = false;
                continue;
            }

            var maxS = _dungeon.ActiveMaxS + (_run is { Run.IsAreaBoss: true } ? AreaBossBarrierClearance : 0f);
            barrier.Render(Stage, barrier.Outward < 0 ? _dungeon.ActiveMinS : maxS, dt);
        }

        _hazards.Render(Stage, _current[_focusPlayer].S, dt);
        if (!_training)
        {
            BattleHud.Dungeon.Render(_dungeon, _current[Boss], _specs[Boss], dt);
        }
    }

    /// <summary>自分が倒れた後の協力プレイでは、最も近い生存中の仲間へカメラを移す。それ以外は自分を追う。</summary>
    private void UpdateFocus()
    {
        if (!_hasEnemies || !_current[_localPlayer].IsDefeated)
        {
            _focusPlayer = _localPlayer;
            return;
        }

        if (!_current[_focusPlayer].IsDefeated)
        {
            return;
        }

        var from = _current[_focusPlayer].S;
        var nearestDistance = float.MaxValue;
        for (var i = 0; i < _playerCount; i++)
        {
            var distance = Mathf.Abs(_current[i].S - from);
            if (!_current[i].IsDefeated && distance < nearestDistance)
            {
                nearestDistance = distance;
                _focusPlayer = i;
            }
        }
    }

    private void HandleShortcuts()
    {
        if (Input.IsActionJustPressed(ToggleDebugAction))
        {
            SetBoxesVisible(!Fighter.BoxesVisible);
        }

        if (Input.IsActionJustPressed(ToggleMuteAction))
        {
            ToggleMute();
        }

        if (Input.IsActionJustPressed(ToggleDebugHudAction))
        {
            Hud.Visible = !Hud.Visible;
        }

        // ここから先は、全員の結果が揃わなくなるので試合中は使えない。
        if (_session is not null)
        {
            return;
        }

        if (Input.IsActionJustPressed(ToggleAiAction))
        {
            EnemyAiEnabled = !EnemyAiEnabled;
            ShowSwitches();
            SaveOptions();
        }

        if (Input.IsActionJustPressed(ToggleInfiniteResourcesAction))
        {
            ToggleInfiniteHpMp();
        }
    }

    private void SetBoxesVisible(bool visible)
    {
        _projectileView.BoxesVisible = visible;
        _hazards.BoxesVisible = visible;
        foreach (var fighter in _fighters)
        {
            fighter.BoxesVisible = visible;
        }

        foreach (var enemy in (ReadOnlySpan<EnemyView3D>)[.. _minions, .. _bosses])
        {
            enemy.BoxesVisible = visible;
        }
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
        for (var i = 0; i < _playerCount; i++)
        {
            _fighters[i].OnEvents(_events[i]);
            PlayTeleport(i);
            PlaySkillEffects(i);
        }

        for (var i = FirstEnemy; i < _current.Length; i++)
        {
            GetEnemyView(i).OnEvents(_events[i]);
            if (_previous[i].IsVanished && !_current[i].IsVanished)
            {
                ShowArrival(i);
            }
        }

        Audio.BeginTick();
        for (var i = 0; i < _current.Length; i++)
        {
            Audio.OnFighterTick(_previous[i], _current[i], _events[i], _specs[i]);
            if ((_events[i] & (FighterEvents.HitReceived | FighterEvents.SuperArmorAbsorbed)) == 0)
            {
                continue;
            }

            var contact = FindContact(i, out var hitstop, out var move, out var hitDamage);
            ShowDamage(i, contact, move, hitDamage);
            _sparks.Spawn(Stage, contact.CenterS, contact.CenterY, _current[i].DepthLane, hitstop);
            var heavy = Mathf.Clamp(hitstop / 16f, 0f, 1f);
            _particles.SpawnBurst(
                Stage, contact.CenterS, contact.CenterY, _current[i].DepthLane,
                new Color(1f, Mathf.Lerp(0.95f, 0.55f, heavy), Mathf.Lerp(0.8f, 0.2f, heavy)),
                count: 32 + (int)(72f * heavy), speed: 3.5f + (4.5f * heavy),
                size: 0.07f + (0.06f * heavy), life: 0.35f + (0.3f * heavy),
                dirS: _current[i].VelS != 0f ? Mathf.Sign(_current[i].VelS) : -_current[i].Facing);
            Shake(contact.CenterS, hitstop);
        }

        PlayProjectileEffects();
        if (_hasEnemies)
        {
            PlayBossEffects();
        }

        for (var i = 0; i < _playerCount; i++)
        {
            if ((_events[i] & FighterEvents.Teleported) != 0)
            {
                // 演出を出し終えてから前回の状態を揃え、移動先まで滑って見えないようにする。
                _previous[i] = _current[i];
            }
        }
    }

    /// <summary>減ったHPを、当たった場所に数値で出す。</summary>
    /// <param name="move">当たった技。ギミックなどで分からなければ null。</param>
    /// <param name="hitDamage"><see cref="FindContact"/> で求めた、技から見積もったダメージ。</param>
    private void ShowDamage(int target, in CombatBox contact, MoveDef? move, int hitDamage)
    {
        ref readonly var previous = ref _previous[target];
        ref readonly var current = ref _current[target];
        var spec = _specs[target];
        var damage = previous.Hp - current.Hp;
        if ((_events[target] & FighterEvents.Defeated) != 0)
        {
            // 練習場の敵は、倒れた同じティックに全快して立ち直る。
            damage = previous.Hp;
        }
        else if (spec.Immovable && damage < 0)
        {
            // カカシはHPが尽きると全快するので、減った量ではなく技のダメージを出す。
            damage = Math.Max(hitDamage, previous.Hp + spec.MaxHp - current.Hp);
        }

        var kind = DamageNumbers3D.GetKind(
            damage,
            isAlly: current.Team == _current[_localPlayer].Team,
            isArmored: (_events[target] & FighterEvents.SuperArmorAbsorbed) != 0,
            isSkill: move is { IsSkill: true });
        _damageNumbers.Spawn(Stage, contact, CombatBox.GetHurtbox(current, spec).MaxY, current.DepthLane, damage, kind);
    }

    /// <summary>当たりの重さに応じて画面を揺らす。試合中は、離れた仲間の戦いでは揺らさない。</summary>
    /// <param name="s">衝撃の起きた位置。</param>
    private void Shake(float s, int hitstopTicks)
    {
        if (_session is null || Mathf.Abs(s - _current[_focusPlayer].S) <= MatchShakeRange)
        {
            CameraRig.AddHitShake(hitstopTicks);
        }
    }

    /// <summary>飛び道具の発射音と、爆発の演出を出す。</summary>
    private void PlayProjectileEffects()
    {
        for (var i = 0; i < _projectiles.Length; i++)
        {
            ref readonly var shot = ref _projectiles[i];
            var spawned = shot.SourceMove != MoveId.None && !shot.IsSameShot(_previousProjectiles[i]);
            if (spawned)
            {
                Audio.PlayShot(shot.Kind);
                PlayEruption(shot);
            }

            if (!shot.Active && shot.BlastHalfWidth > 0f && (spawned || _previousProjectiles[i].Active))
            {
                var floorY = Stage.Map.GetFloorBelow(shot.S, shot.Y, shot.DepthLane);
                var color = Projectiles3D.GetColor(shot.Kind);
                _shockwaves.SpawnExplosion(Stage, shot.S, shot.Y, floorY, shot.DepthLane, color, shot.BlastHalfWidth);
                if (shot.SourceMove == MoveId.StaffSkillMeteorDrop && shot.BlastHalfWidth >= GroundBurstMinRadius && shot.Y - floorY <= shot.BlastHalfWidth)
                {
                    _groundBursts.Spawn(Stage, shot.S, floorY, shot.DepthLane, color, shot.BlastHalfWidth * 0.9f);
                }

                Shake(shot.S, GetBlastHitbox(_specs[shot.OwnerIndex].Moves[shot.SourceMove]).EffectiveTargetHitstopTicks);
                Audio.PlayExplosion();
            }
        }
    }

    /// <summary>その場に立つ衝撃波と柱が、地面から噴き出す瞬間の演出を出す。</summary>
    private void PlayEruption(in ProjectileState shot)
    {
        var color = Projectiles3D.GetColor(shot.Kind);
        switch (shot.Kind)
        {
            case ProjectileKind.ShockwaveBurst:
                _shockwaves.SpawnShockBurst(
                    Stage, shot.S, Stage.Map.GetFloorBelow(shot.S, shot.Y, shot.DepthLane), shot.DepthLane, color, shot.HalfWidth, shot.HalfHeight);
                Shake(shot.S, ShockBurstShake);
                break;
            case ProjectileKind.GeyserWave or ProjectileKind.SwordPillar or ProjectileKind.FlamePillar:
                _shockwaves.SpawnEruption(
                    Stage, shot.S, Stage.Map.GetFloorBelow(shot.S, shot.Y, shot.DepthLane), shot.DepthLane, color, shot.HalfWidth);
                break;
        }
    }

    /// <summary>飛び道具が爆発したときの効果。</summary>
    private static HitboxDef GetBlastHitbox(MoveDef move) => move.Projectile?.BlastHitbox ?? move.ProjectileHitbox;

    /// <summary>敵が現れた瞬間の演出。前の位置から滑って見えないよう、補間せずに移す。</summary>
    private void ShowArrival(int index)
    {
        _previous[index] = _current[index];
        ref readonly var state = ref _current[index];
        if (index == Boss)
        {
            _boss.Snap(state);
            return;
        }

        GetEnemyView(index).Appear(state);
        _shockwaves.SpawnArrival(Stage, state.S, state.Y, state.DepthLane, MinionArrivalColor, 1.1f);
    }

    /// <summary>ボスの着地・突進・叩きつけの、衝撃波と画面の揺れを出す。</summary>
    private void PlayBossEffects()
    {
        ref readonly var boss = ref _current[Boss];
        if (_dungeon is { Phase: DungeonPhase.BossIntro, PhaseTicks: BossLandingTick })
        {
            _boss.OnEvents(FighterEvents.Landed);
            _shockwaves.SpawnArrival(Stage, boss.S, boss.Y, boss.DepthLane, BossArrivalColor, 2.6f);
            Shake(boss.S, BossLandingShake);
            Audio.PlayBossLanding();
        }

        if (boss.ActiveMove == MoveId.BossQuake && MoveCue.Reached(_previous[Boss], boss, _specs[Boss].Moves[MoveId.BossQuake].Hitbox.StartTick))
        {
            var quake = _specs[Boss].Moves[MoveId.BossQuake];
            _shockwaves.Spawn(Stage, boss, quake, hitIndex: 0);
            _groundBursts.Spawn(
                Stage, boss.S, Stage.Map.GetFloorBelow(boss.S, boss.Y, boss.DepthLane), boss.DepthLane,
                SwingPose.Get(MoveId.BossQuake).Color, quake.Hitbox.Width * 0.45f);
            Shake(boss.S, BossQuakeShake);
        }

        if (boss.ActiveMove == MoveId.LargeBossSlam)
        {
            PlayBossSlam(boss, _specs[Boss].Moves[MoveId.LargeBossSlam]);
        }

        if (boss is { ActiveMove: MoveId.BossCharge, HitstopTimer: 0 })
        {
            var move = _specs[Boss].Moves[MoveId.BossCharge];
            if (boss.MoveTick >= move.StepStartTick && boss.MoveTick <= move.StepEndTick && (boss.MoveTick - move.StepStartTick) % ChargeTrailInterval == 0)
            {
                _shockwaves.SpawnChargeTrail(Stage, boss);
                Shake(boss.S, 5);
            }
        }
    }

    /// <summary>巨岩砕きの、手前の叩きつけと奥へ走る2段目の衝撃波を、それぞれの判定に合わせて出す。</summary>
    private void PlayBossSlam(in FighterState boss, MoveDef slam)
    {
        for (var i = 0; i < 2; i++)
        {
            if ((i == 0 ? slam.Hitbox : slam.SecondHitbox) is not { } hitbox || !MoveCue.Reached(_previous[Boss], boss, hitbox.StartTick))
            {
                continue;
            }

            var s = boss.S + (boss.Facing * hitbox.OffsetS);
            var color = SwingPose.Get(slam.Id, i).Color;
            _shockwaves.Spawn(Stage, boss, slam, i);
            _groundBursts.Spawn(Stage, s, Stage.Map.GetFloorBelow(s, boss.Y, boss.DepthLane), boss.DepthLane, color.Darkened(0.45f), hitbox.Width * 0.3f);
            _particles.SpawnBurst(Stage, s, boss.Y + 0.3f, boss.DepthLane, color.Darkened(0.3f), count: 20, speed: 6.5f, size: 0.08f, life: 0.6f, rise: 0.6f);
            Shake(s, BossSlamShake);
        }
    }

    /// <summary>瞬間移動の、移動元と移動先の光を出す。</summary>
    private void PlayTeleport(int index)
    {
        if ((_events[index] & FighterEvents.Teleported) == 0)
        {
            return;
        }

        var color = SwingPose.Get(_specs[index].Moves[MoveId.StaffSkillTeleport]).Color;
        _shockwaves.SpawnTeleport(Stage, _previous[index].S, _previous[index].Y, _previous[index].DepthLane, color);
        _shockwaves.SpawnTeleport(Stage, _current[index].S, _current[index].Y, _current[index].DepthLane, color);
        _particles.SpawnBurst(Stage, _previous[index].S, _previous[index].Y + 0.8f, _previous[index].DepthLane, color, count: 64, speed: 3f, size: 0.085f, life: 0.5f, rise: 0.7f);
        _particles.SpawnBurst(Stage, _current[index].S, _current[index].Y + 0.8f, _current[index].DepthLane, color, count: 64, speed: 3f, size: 0.085f, life: 0.5f, rise: 0.7f);
    }

    /// <summary>プレイヤーのスキルの、カットインと各段の衝撃波を出す。</summary>
    private void PlaySkillEffects(int index)
    {
        ref readonly var player = ref _current[index];
        if (player.ActiveMove == MoveId.None)
        {
            return;
        }

        var move = _specs[index].Moves[player.ActiveMove];
        if (move.MarkRange > 0f)
        {
            PlayMarks(index, move);
        }

        if (move.SkillFreezeTicks == 0)
        {
            // 杖の締めと打ち上げ、暗転を挟まない蹴り上げと進化スキルは、ここで炸裂を見せる。
            var evolved = move.Evolution != SkillEvolution.None;
            if ((evolved || move.Id is MoveId.StaffZ4 or MoveId.StaffXXZ or MoveId.BowSkillAssaultKickFinish)
                && (move.Id != MoveId.SkillCounter || player.CounterTriggered))
            {
                PlayUnfrozenBurst(index, move);
            }

            return;
        }

        if ((_events[index] & FighterEvents.SkillActivated) != 0 && _specs[index].Skills.Find(move.Id) is { } skill)
        {
            _skillTypography.Show(skill, SwingPose.Get(move).Color);
            if (move.HasAllyBuff)
            {
                var buffColor = move.Evolution == SkillEvolution.None ? MpGainBuffColor : SwingPose.Get(move).Color;
                _shockwaves.SpawnBuffRing(Stage, player.S, player.Y, player.DepthLane, buffColor, move.AllyMpGainBuffRadius);
            }
        }

        if (_world.IsSkillFreezing)
        {
            _skillTypography.Hold();
        }

        if (move.SecondHitbox is not null && MoveCue.Reached(_previous[index], player, move.Hitbox.StartTick))
        {
            _shockwaves.Spawn(Stage, player, move, hitIndex: 0);
            if (move.Evolution == SkillEvolution.BigBangBlade)
            {
                // 巨大な剣が突き刺さる衝撃。この後に爆発が続く。
                SpawnGroundBurst(player, move.Hitbox, SwingPose.Get(move).Color, 3f);
                Shake(player.S, move.SecondHitbox.Value.EffectiveTargetHitstopTicks);
                Audio.PlayExplosion();
            }
        }

        if (MoveCue.Reached(_previous[index], player, MoveCue.GetBurstTick(move)))
        {
            var burstHitbox = move.SecondHitbox ?? move.Hitbox;
            var hitIndex = move.SecondHitbox is null ? 0 : 1;
            var burstColor = SwingPose.Get(move, hitIndex).Color;
            _shockwaves.Spawn(Stage, player, move, hitIndex);
            if (GetGroundBurstRadius(move) is > 0f and var groundRadius)
            {
                SpawnGroundBurst(player, burstHitbox, burstColor, groundRadius);
            }

            _particles.SpawnBurst(
                Stage, player.S + (player.Facing * 1.2f), player.Y + 1f, player.DepthLane, burstColor,
                count: 150, speed: 7f, size: 0.12f, life: 0.8f, rise: 0.45f);
            Shake(player.S, burstHitbox.EffectiveTargetHitstopTicks);
            BattleHud.Flash(burstColor);
        }
    }

    /// <summary>暗転のないスキルの、各段の炸裂を出す。</summary>
    private void PlayUnfrozenBurst(int index, MoveDef move)
    {
        ref readonly var player = ref _current[index];
        if (MoveCue.Reached(_previous[index], player, move.Hitbox.StartTick))
        {
            _shockwaves.Spawn(Stage, player, move, hitIndex: 0);
        }

        if (move.SecondHitbox is { } second && MoveCue.Reached(_previous[index], player, second.StartTick))
        {
            _shockwaves.Spawn(Stage, player, move, hitIndex: 1);
            Shake(player.S, second.EffectiveTargetHitstopTicks);
            Audio.PlayExplosion();
        }
    }

    /// <summary>ソードバスターの、マークを付ける矢と、マークした相手へ届く斬撃を出す。</summary>
    private void PlayMarks(int index, MoveDef move)
    {
        for (var i = 0; i < _current.Length; i++)
        {
            switch (GetMarkHit(index, i, move))
            {
                case 0:
                    _targetMarks.Launch(index, i);
                    Audio.PlayShot(ProjectileKind.Arrow);
                    break;
                case 1:
                    var hurtbox = CombatBox.GetHurtbox(_current[i], _specs[i]);
                    _shockwaves.SpawnMarkedSlash(Stage, hurtbox.CenterS, hurtbox.CenterY, _current[i].DepthLane, SwingPose.Get(move, 1).Color);
                    break;
            }
        }
    }

    /// <summary>このティックに、離れた相手へ当たるマークの効果が <paramref name="target"/> に起きたか。1撃目でマークしたら 0、2撃目で当たったら 1、何もなければ null。</summary>
    private int? GetMarkHit(int attacker, int target, MoveDef move)
    {
        ref readonly var previous = ref _previous[attacker];
        ref readonly var current = ref _current[attacker];
        var wasMarked = previous.AttackInstanceId == current.AttackInstanceId && previous.HasMarked(target);
        return (wasMarked, current.HasMarked(target)) switch
        {
            (false, true) => 0,
            (true, false) when move.SecondHitbox is { } second && second.IsActiveAt(current.MoveTick) => 1,
            _ => null,
        };
    }

    /// <summary>技の判定の位置で、地面を割る。</summary>
    private void SpawnGroundBurst(in FighterState player, in HitboxDef hitbox, Color color, float radius)
    {
        var s = player.S + (player.Facing * hitbox.OffsetS);
        _groundBursts.Spawn(Stage, s, Stage.Map.GetFloorBelow(s, player.Y, player.DepthLane), player.DepthLane, color, radius);
    }

    /// <summary>炸裂で地面を割る半径(m)。割らない技は 0。</summary>
    private static float GetGroundBurstRadius(MoveDef move) => move.Evolution switch
    {
        SkillEvolution.GalaxyNova => 4.6f,
        SkillEvolution.BigBangBlade => 4f,
        SkillEvolution.MeteorFall or SkillEvolution.GiganticSlash => 3f,
        SkillEvolution.GigantBreak => 2.6f,

        // 刃や剣を前へ飛ばす技と、離れた相手を斬る技では割らない。
        SkillEvolution.BladeRain or SkillEvolution.SwordWave or SkillEvolution.BladeDance or SkillEvolution.SwordBuster => 0f,
        _ => move.Id is MoveId.SkillMeteor or MoveId.SkillGrandCross or MoveId.SkillTripleGeyser or MoveId.SkillArmageddonBlade ? 1.9f : 0f,
    };

    /// <summary>攻撃を受けたファイターの、当たった場所と重さを求める。重さは残りヒットストップではなく技から決め、SAで短くなった分や前の技の残りに左右されないようにする。</summary>
    /// <param name="move">当たった技。見つからなければ null。</param>
    /// <param name="damage">技の威力に攻撃側の基本の倍率だけを掛けた、ダメージの見積もり。見つからなければ 0。</param>
    private CombatBox FindContact(int target, out int hitstop, out MoveDef? move, out int damage)
    {
        ref readonly var state = ref _current[target];
        var hurtbox = CombatBox.GetHurtbox(state, _specs[target]);
        hitstop = state.HitstopTimer;
        move = null;
        damage = 0;
        for (var i = 0; i < _projectiles.Length; i++)
        {
            ref readonly var shot = ref _projectiles[i];
            if (shot.HasHit(target) && !(shot.IsSameShot(_previousProjectiles[i]) && _previousProjectiles[i].HasHit(target)))
            {
                move = _specs[shot.OwnerIndex].Moves[shot.SourceMove];
                var shotHitbox = shot.Active ? move.ProjectileHitbox : GetBlastHitbox(move);
                hitstop = shotHitbox.EffectiveTargetHitstopTicks;
                damage = EstimateDamage(shot.OwnerIndex, move, shotHitbox);
                return hurtbox.Intersect(shot.Active ? shot.GetBox() : shot.GetBlastBox());
            }
        }

        // マークは離れた相手にも当たるので、近接の判定との重なりより先に見る。
        for (var i = 0; i < _playerCount; i++)
        {
            if (_current[i].ActiveMove != MoveId.None
                && _specs[i].Moves[_current[i].ActiveMove] is { MarkRange: > 0f, SecondHitbox: { } second } marking
                && GetMarkHit(i, target, marking) is { } markHit)
            {
                move = marking;
                hitstop = MoveCue.GetHitWeight(marking, markHit == 0 ? 0 : marking.FirstHitCount);
                damage = EstimateDamage(i, marking, markHit == 0 ? marking.Hitbox : second);
                return hurtbox;
            }
        }

        for (var i = 0; i < _current.Length; i++)
        {
            if (_current[i].Team != state.Team
                && (_events[i] & FighterEvents.HitLanded) != 0
                && CombatBox.TryGetHitbox(_current[i], _specs[i], out var hitbox, out var hitDef, out var hitIndex)
                && hitbox.Overlaps(hurtbox)
                && Stage.Map.AreDepthsAligned(_current[i].S, _current[i].DepthLane, state.S, state.DepthLane))
            {
                move = _specs[i].Moves[_current[i].ActiveMove];
                hitstop = MoveCue.GetHitWeight(move, hitIndex);
                damage = EstimateDamage(i, move, hitDef);
                return hurtbox.Intersect(hitbox);
            }
        }

        return hurtbox;
    }

    private int EstimateDamage(int attacker, MoveDef move, in HitboxDef hitbox) =>
        Mathf.RoundToInt(hitbox.Damage * _specs[attacker].Build.DamageMultiplier * move.DamageMultiplier);

    /// <summary>敵の枠に対応する表示。雑魚の表示は、足りなければ作る。</summary>
    private EnemyView3D GetEnemyView(int index)
    {
        if (index == Boss)
        {
            return _boss;
        }

        while (_minions.Count <= index - FirstEnemy)
        {
            var i = _minions.Count;
            var view = new EnemyView3D(EnemyMeshes.CreateMinion(i % EnemyMeshes.MinionVariants)) { Name = $"Minion{i + 1}", StatusHeight = 1.6f + (i % 2 * 0.42f) };
            Stage.AddChild(view);
            view.BoxesVisible = Fighter.BoxesVisible;
            _minions.Add(view);
        }

        return _minions[index - FirstEnemy];
    }

    private void SnapView(int index)
    {
        if (index < _playerCount)
        {
            _fighters[index].Snap(_current[index]);
        }
        else
        {
            GetEnemyView(index).Snap(_current[index]);
        }

        if (index == _localPlayer)
        {
            Stage.UpdateMidSplitFocus(_current[index].S, _current[index].DepthLane, 0f, instant: true);
            CameraRig.Snap(Stage, _current[index].S, _current[index].Y);
        }
    }

    private FighterState? FindNearestEnemy()
    {
        FighterState? nearest = null;
        var nearestDistance = float.MaxValue;
        for (var i = 0; i < _current.Length; i++)
        {
            var distance = Mathf.Abs(_current[i].S - _current[_localPlayer].S);
            if (_current[i].Team != _current[_localPlayer].Team && !_current[i].IsVanished && distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = _current[i];
            }
        }

        return nearest;
    }

    /// <summary>練習場を最初から始める。敵を目の前に並べ、ダンジョンは進行しない。</summary>
    private void StartTraining()
    {
        if (_session is not null)
        {
            return;
        }

        _training = true;
        ResetStage();
        _rules = new DungeonRules(Stage.Map, _spec);
        SetUpBattle(_rules.Specs, playerCount: 1, localPlayer: 0, CombatWorld.MaxProjectiles);
        DungeonSim.Start(_rules, SpawnS, _current, _ai, out _bossAi, out _world, out _dungeon);
        BattleHud.Setup(_spec);
        ApplyDebugSettings(ref _world);
        PlaceEnemiesInFront();
        ResetViews();
        BattleHud.ShowTraining(true);
        ShowSwitches();
    }

    /// <summary>トレーニングで倒した敵を、その場で全快させて復活させる。</summary>
    private void ReviveTrainingDummies()
    {
        for (var i = FirstEnemy; i < _current.Length; i++)
        {
            if (!_current[i].IsDefeated)
            {
                continue;
            }

            var map = _rules.GetActiveMap(_dungeon);
            var state = FighterState.CreateGrounded(map, _current[i].S, _specs[i], _current[i].Facing, FighterState.EnemyTeam);
            state.Y = state.SpawnY = map.GetFloorBelow(state.S, _current[i].Y, _current[i].DepthLane);
            state.DepthLane = map.ResolveDepthLane(state.S, state.Y, _current[i].DepthLane);
            state.AttackInstanceId = _current[i].AttackInstanceId;

            // 当たった記録を消すと、満タンの敵を一撃で倒す技が同じティックに当たり続け、ヒットストップから抜けられなくなる。
            state.RecentHits = _current[i].RecentHits;
            _current[i] = state;
            SnapView(i);
        }
    }

    /// <summary>これから始める戦闘の人数に合わせて、状態の入れ物を作り直す。</summary>
    /// <param name="specs">各ファイターの性能。プレイヤーより後があれば、敵のいる戦闘とみなす。</param>
    private void SetUpBattle(ReadOnlySpan<FighterSpec> specs, int playerCount, int localPlayer, int projectileCount)
    {
        LeaveRun();
        _specs = specs.ToArray();
        _playerCount = playerCount;
        _localPlayer = _focusPlayer = localPlayer;
        _hasEnemies = specs.Length > playerCount;
        _previous = new FighterState[specs.Length];
        _current = new FighterState[specs.Length];
        _events = new FighterEvents[specs.Length];
        _previousProjectiles = new ProjectileState[projectileCount];
        _projectiles = new ProjectileState[projectileCount];
    }

    /// <summary>今の状態を開始時点として、前の戦闘の演出を片付け、全員を補間せずに置き直す。</summary>
    private void ResetViews()
    {
        HoldFrame();
        _sparks.Clear();
        _damageNumbers.Clear();
        _particles.Clear();
        _shockwaves.Clear();
        _groundBursts.Clear();
        _gravityFields.Clear();
        _targetMarks.Clear();
        _hazards.Clear();
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        _skillTypography.Clear();
        BattleHud.Clear();
        UpdateBgm();
        for (var i = 0; i < _current.Length; i++)
        {
            SnapView(i);
        }

        // 枠のある敵と壁の表示は、毎フレームの描画が決める。この戦闘に枠のない敵は、ここで隠す。
        BattleHud.Dungeon.Visible = _hasEnemies && !_training;
        for (var i = _hasEnemies ? Boss - FirstEnemy : 0; i < _minions.Count; i++)
        {
            _minions[i].Visible = false;
        }

        if (!_hasEnemies)
        {
            _boss.Visible = false;
        }

        foreach (var barrier in _barriers)
        {
            barrier.Reset();
        }
    }

    /// <summary>デバッグ用に、残っている敵を全快させ、プレイヤーと同じ床の目の前に並べ直す。</summary>
    private void PlaceEnemiesInFront()
    {
        if (_dungeon.IsFinished || _run is { Run.Phase: RunPhase.Intermission })
        {
            return;
        }

        var map = _run is { } run ? _runRules.GetActiveMap(run.Run) : _rules.GetActiveMap(_dungeon);
        var player = _current[_localPlayer];
        var floorY = map.GetFloorBelow(player.S, player.Y, player.DepthLane);
        var distance = 1.6f;
        for (var i = FirstEnemy; i < _current.Length; i++)
        {
            if (_current[i].IsDefeated)
            {
                continue;
            }

            var state = FighterState.CreateGrounded(map, player.S + (player.Facing * distance), _specs[i], -player.Facing, FighterState.EnemyTeam);
            state.Y = state.SpawnY = map.GetFloorBelow(state.S, floorY, player.DepthLane);
            state.DepthLane = map.ResolveDepthLane(state.S, state.Y, player.DepthLane);
            state.AttackInstanceId = _current[i].AttackInstanceId;
            _current[i] = state;
            SnapView(i);
            distance += 1.3f;
        }
    }
}
