using System;
using Els.Game.Data;
using Els.Game.Flow;
using Els.Game.View;
using Els.Sim;

namespace Els.Game.Main;

/// <summary>ステージに入った直後に始めること。</summary>
public enum StageLaunch
{
    /// <summary>敵の動かない練習場。</summary>
    Training,

    /// <summary>1-1 からエリアボスまでのラン。</summary>
    Run,

    /// <summary>練習場で、マルチプレイのウインドウを開いておく。</summary>
    Online,
}

/// <summary>ローグライトのラン（ステージ進行・強化カード・報酬）の進行。戦闘の描画と演出は、練習場やオンラインと同じものを使う。</summary>
public partial class BattleRunner
{
    private UpgradeDraftOverlay _draft = null!;
    private RouteSelectOverlay _route = null!;
    private SpecialNodeOverlay _node = null!;
    private RunResultOverlay _result = null!;
    private ScreenFader _floorFader = null!;
    private RunRules _runRules = null!;

    /// <summary>進行中のラン。練習場とオンラインでは null。<see cref="_current"/> と <see cref="_projectiles"/> は、この中の配列をそのまま指す。</summary>
    private RunSnapshot? _run;

    /// <summary>次のフロアへ移る暗転の途中か。明るくなり始めるまで戦闘を進めない。</summary>
    private bool _isChangingFloor;

    /// <summary>このランの報酬を受け取ったか。2度受け取らないよう、決着の瞬間に1度だけ計算する。</summary>
    private bool _isRewarded;

    /// <summary>WIPEOUT 時のスローモーション倍率（1/4速で2秒間 → 次のステージまで等速。カード選択中と決着後は1/16速）。</summary>
    private const int WipeoutQuarterSlowFactor = 4;
    private const int WipeoutDraftSlowFactor = 16;
    private const int WipeoutQuarterSlowTicks = 120;

    /// <summary>2秒間の 1/4 スロー残りティック。0 になるとスローを切り替える。</summary>
    private int _wipeoutTicks;
    private int _wipeoutSlowFactor = 1;
    private int _wipeoutSlowSubTick;
    private bool _wipeoutDimActive;
    private LineMap? _routeSelectMap;
    private MetaProgress _metaBefore;
    private RunReward _reward;

    /// <summary>成長と見た目のセーブデータ。画面の切り替えを受け持つ側が渡し、なければ自分で読み込む。</summary>
    public SaveManager? Save { get; set; }

    public StageLaunch Launch { get; set; } = StageLaunch.Training;

    /// <summary>拠点へ戻る操作がされた。受け取る側がなければ、戻る操作は出さない。</summary>
    public event Action? ReturnRequested;

    private void AddRunOverlays()
    {
        _draft = new UpgradeDraftOverlay { Name = "UpgradeDraftOverlay", IsBlocked = () => IsMenuOpen };
        AddChild(_draft);
        _draft.CardChosen += ChooseCard;
        _draft.RerollRequested += RerollCards;
        _route = new RouteSelectOverlay { Name = "RouteSelectOverlay", IsBlocked = () => IsMenuOpen };
        AddChild(_route);
        _route.RouteChosen += ChooseRoute;
        _node = new SpecialNodeOverlay { Name = "SpecialNodeOverlay", IsBlocked = () => IsMenuOpen };
        AddChild(_node);
        _node.Completed += CompleteSpecialNode;
        _result = new RunResultOverlay { Name = "RunResultOverlay" };
        AddChild(_result);
        _result.RetryRequested += () => _floorFader.Run(StartRun);
        _result.ReturnRequested += ReturnToHub;

        // カード選択と結果より手前、オプションより奥に置く。
        _floorFader = new ScreenFader { Name = "FloorFader", Layer = 40, Duration = 0.22f };
        AddChild(_floorFader);
        AddRunJumps();
    }

    private void ReturnToHub()
    {
        if (ReturnRequested is null)
        {
            StartTraining();
            return;
        }

        ReturnRequested();
    }

    /// <summary>今の武器と恒久強化で、1-1 から出撃する。</summary>
    private void StartRun()
    {
        if (_session is not null)
        {
            return;
        }

        _training = false;
        _runRules = new RunRules(Stage.Map, _spec, Save!.Meta.Upgrades);
        var run = new RunSnapshot();
        RunSim.Start(_runRules, (uint)Random.Shared.NextInt64(), run);
        SetUpBattle(_runRules.GetSpecs(run.Run), playerCount: 1, localPlayer: 0, run.Projectiles.Length);
        _run = run;
        _current = run.Fighters;
        _projectiles = run.Projectiles;
        BattleHud.InRun = true;
        BattleHud.ShowTraining(false);
        ShowSwitches();
        ShowFloor(run);
    }

    /// <summary>ランを片付ける。練習場やオンラインを始める前に呼ばれる。</summary>
    private void LeaveRun()
    {
        _run = null;
        _isChangingFloor = false;
        _isRewarded = false;
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        _routeSelectMap = null;
        _routeFork.Clear();
        _specialStage.Clear();
        ResetGlitch();
        ShowBoss(NodeKind.EliteBoss);
        Stage.ResetToDefaultStage();
        CloseRunOverlays();
        BattleHud.InRun = false;
        BattleHud.Dungeon.RunFloor = null;
        BattleHud.ShowBuild(default);
    }

    private void CloseRunOverlays()
    {
        _draft.Close();
        _route.Close();
        _node.Close();
        _result.Close();
    }

    /// <summary>始まったばかりのフロアの性能・地形・敵を、画面へ反映する。</summary>
    private void ShowFloor(RunSnapshot run)
    {
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        _routeSelectMap = null;
        _routeFork.Clear();
        _specialStage.Clear();
        ResetGlitch();
        ShowBoss(run.Run.Node);
        var floorMap = _runRules.GetActiveMap(run.Run);
        Stage.ApplyProceduralStage(run.Run.Seed, run.Run.Floor, floorMap.Platforms, floorMap.MidSplit);
        ApplyRunSpecs(run);
        BattleHud.Dungeon.RunFloor = run.Run.Floor;
        BattleHud.ShowBuild(run.Run.Cards);
        LoadRun(run);
        ResetViews();
    }

    private void ApplyRunSpecs(RunSnapshot run)
    {
        _specs = _runRules.GetSpecs(run.Run).ToArray();
        BattleHud.Setup(_specs[_localPlayer]);
    }

    /// <summary>スキル配置の変更を、取ったカードはそのままにして進行中のランへ反映する。</summary>
    private void RebuildRunRules(RunSnapshot run)
    {
        _runRules = new RunRules(Stage.Map, _spec, _runRules.Meta);
        ApplyRunSpecs(run);
    }

    private void StepRun(RunSnapshot run)
    {
        if (_isChangingFloor)
        {
            HoldFrame();
            return;
        }

        if (run.Run.IsPaused)
        {
            if (run.Run.IsAwaitingRoute)
            {
                StepPhysicalRouteSelect(run);
                return;
            }

            if (run.Run.IsInSpecialNode)
            {
                StepPhysicalSpecialNode(run);
                return;
            }

            if (AdvanceWipeoutSlowTick())
            {
                StepDraftBackground(run);
            }

            return;
        }

        if (_wipeoutSlowFactor > 1)
        {
            if (_wipeoutTicks > 0 && --_wipeoutTicks == 0)
            {
                // ステージの間の演出は、残りを等速で流して次へ進む。
                var cleared = run.Run.Phase == RunPhase.StageClear;
                SwitchWipeoutSlowFactor(cleared ? WipeoutDraftSlowFactor : 1);
                if (cleared && _isRewarded && !_result.Visible)
                {
                    _result.Open(_metaBefore, RunSim.GetResult(_runRules, run.Run), _reward);
                }
            }

            if (!AdvanceWipeoutSlowTick())
            {
                return;
            }
        }

        HoldFrame();
        var wasFinished = run.Run.IsFinished;
        var (previousFloor, previousSubPhase) = (run.Run.Floor, run.Run.SubPhase);
        ApplyDebugSettings(ref run.World);
        RunSim.Step(_runRules, run, ReadInput(), _events, EnemyAiEnabled);
        if (run.Run.Floor != previousFloor)
        {
            // WIPEOUT 演出から、暗転を挟まずそのまま次のフロアへ移る。
            ShowFloor(run);
            WarpIn();
            UpdateBgm();
            return;
        }

        LoadRun(run);
        PlayEvents();
        _hazards.OnTick(run.Hazards);
        UpdateBgm();
        if (run.Run.IsPaused)
        {
            if (run.Run.IsAwaitingRoute)
            {
                StartPhysicalRouteSelect(run);
            }
            else if (run.Run.IsInSpecialNode)
            {
                StartPhysicalSpecialNode(run);
            }
            else
            {
                OpenPausedOverlay(run);
                SwitchWipeoutSlowFactor(WipeoutDraftSlowFactor);
            }
        }
        else if (run.Run.SubPhase == RunSubPhase.WipeoutTransition && previousSubPhase == RunSubPhase.WipeoutTransition)
        {
            PlayWarpOut(run);
        }
        else if (run.Run.SubPhase == RunSubPhase.WipeoutTransition && previousSubPhase != RunSubPhase.WipeoutTransition)
        {
            StartWipeoutSlow();
        }
        else if (run.Run.IsFinished)
        {
            if (!wasFinished && run.Run.Phase == RunPhase.StageClear)
            {
                StartWipeoutSlow();
            }

            FinishRun(run);
        }
    }

    /// <summary>ランが選択を待って止まっている理由に合わせて、カード・行き先・特殊ノードの画面を開く。</summary>
    private void OpenPausedOverlay(RunSnapshot run)
    {
        if (run.Run.IsAwaitingDraft)
        {
            _draft.Open(run.Run);
        }
        else if (run.Run.IsAwaitingRoute)
        {
            StartPhysicalRouteSelect(run);
        }
        else if (run.Run.IsInSpecialNode)
        {
            StartPhysicalSpecialNode(run);
        }
    }

    /// <summary>X-1 突破後、分岐の手前へワープして出現させ、右端の地上／足場の3D別れ道と看板からルートを選べる状態にする。</summary>
    private void StartPhysicalRouteSelect(RunSnapshot run)
    {
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        ResetGlitch();
        _route.Close();
        _node.Close();
        _specialStage.Clear();
        _routeFork.Clear();
        Stage.ClearRouteBranches();

        var activeMap = _runRules.GetActiveMap(run.Run);
        var nextStage = run.Run.Stage + 1;
        var nextPreviewRun = run.Run with { Stage = nextStage };
        var nextPreviewMap = _runRules.GetActiveMap(nextPreviewRun);
        var nextPreviewPlayerS = _runRules.GetPlayerStartS(nextPreviewRun.Chapter, nextPreviewRun.Stage, nextPreviewRun.IsAreaBoss);

        _routeSelectMap = RouteFork3D.BuildRouteMap(
            activeMap, Stage.Map.MaxS, run.Run.RouteCount, out var visualPlatforms, out var forkStartS, out var triggerS, out var endS);
        Stage.SetPlatforms(_routeSelectMap.Platforms, visualPlatforms);
        _routeFork.Show(Stage, run.Run, nextPreviewMap, nextPreviewPlayerS, forkStartS, triggerS, endS);

        // 消えたあと、分岐の直前へワープして出現させる。
        var spawnS = MathF.Max(_routeSelectMap.MinS + 1.5f, forkStartS - 5.2f);
        ref var player = ref run.Fighters[RunRules.Player];
        player = FighterState.CreateGrounded(_routeSelectMap, spawnS, _specs[RunRules.Player], facing: 1) with
        {
            Tick = player.Tick,
            Hp = player.Hp,
            Mp = player.Mp,
            SkillCd0 = player.SkillCd0,
            SkillCd1 = player.SkillCd1,
            SkillCd2 = player.SkillCd2,
            SkillCd3 = player.SkillCd3,
            MotivationStacks = player.MotivationStacks,
            MotivationGauge = player.MotivationGauge,
            SeriousModeTimer = player.SeriousModeTimer,
            PrevButtons = ReadInput().Buttons,
        };

        LoadRun(run);
        _dungeon.ActiveMaxS = _routeSelectMap.MaxS;
        HoldFrame();
        SnapView(_localPlayer);
        WarpIn();
    }

    /// <summary>物理ルート選択中の1ティック。プレイヤーを操作して右端のゲート（地上 / 1段目 / 2段目）へ入ると地続きで次へ進む。</summary>
    private void StepPhysicalRouteSelect(RunSnapshot run)
    {
        if (_routeSelectMap is null)
        {
            StartPhysicalRouteSelect(run);
        }

        HoldFrame();
        ref var player = ref run.Fighters[RunRules.Player];
        var savedHp = player.Hp;
        var savedMp = player.Mp;
        var savedCd0 = player.SkillCd0;
        var savedCd1 = player.SkillCd1;
        var savedCd2 = player.SkillCd2;
        var savedCd3 = player.SkillCd3;

        Span<InputFrame> inputs = stackalloc InputFrame[RunRules.FighterCount];
        inputs.Clear();
        inputs[RunRules.Player] = ReadInput();
        CombatWorld.Step(run.Fighters, inputs, _specs, _routeSelectMap!, _events, ref run.World, run.Projectiles);

        player.Hp = savedHp;
        player.Mp = savedMp;
        player.SkillCd0 = savedCd0;
        player.SkillCd1 = savedCd1;
        player.SkillCd2 = savedCd2;
        player.SkillCd3 = savedCd3;

        LoadRun(run);
        _dungeon.ActiveMaxS = _routeSelectMap!.MaxS;
        PlayEvents();

        if (player.S >= _routeFork.TriggerS)
        {
            var slot = RouteFork3D.GetSlotForHeight(player.Y, _routeSelectMap.GroundY, run.Run.RouteCount);
            if (run.Run.GetRouteNode(slot) is { } chosen)
            {
                BattleHud.Flash(NodeLook.Get(chosen).Color);
            }

            EnterSeamlessRoute(run, slot, _previous[_localPlayer].S, player);
        }
    }

    /// <summary>分岐ゲートを通過した先へワープせずそのまま地続きで接続する（事前生成済みの地形・目印をそのまま活かす）。</summary>
    private void EnterSeamlessRoute(RunSnapshot run, int slot, float previousS, FighterState crossingPlayer)
    {
        var triggerS = _routeFork.TriggerS;
        var crossingS = crossingPlayer.S;
        var stepDeltaS = crossingS - previousS;
        var overshootS = MathF.Max(0f, crossingS - triggerS);
        _routeSelectMap = null;

        if (!RunSim.ChooseRoute(_runRules, run, slot))
        {
            _routeFork.Clear();
            Stage.ClearRouteBranches();
            return;
        }

        _route.Close();
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        ResetGlitch();
        ShowBoss(run.Run.Node);

        // 選ばなかった分岐と選択看板だけを片付け、選んだ分岐の地面デッキ・足場・特殊ノード目印はそのまま残す。
        _routeFork.CommitBranch(slot, out var prebuiltSpecial);

        var nextMap = _runRules.GetActiveMap(run.Run);
        ref var nextPlayer = ref run.Fighters[RunRules.Player];
        var nextLogicalStartS = nextPlayer.S;
        var entryHeight = slot * PlatformGenerator.Tier1Height;
        var effectiveMidSplit = RouteFork3D.ResolveEffectiveMidSplit(nextMap, nextLogicalStartS, entryHeight);
        if (slot > 0)
        {
            var entryPlatforms = RouteFork3D.BuildEntryRampPlatforms(nextMap, nextLogicalStartS, entryHeight);
            nextMap = _runRules.SetStagePlatforms(run.Run.Seed, run.Run.Floor, entryPlatforms, effectiveMidSplit);
        }

        var nextPlayerS = nextMap.ClampS(nextLogicalStartS + overshootS);
        var deltaS = nextLogicalStartS - triggerS;

        // 事前生成した足場・下り坂・目印の基準（triggerS - nextLogicalStartS）と厳密に一致させ、メッシュは再構築しない。
        Stage.ContinueAlongRouteBranch(
            slot, triggerS, nextLogicalStartS, nextMap.Platforms, rebuildPlatformVisuals: false, midSplit: nextMap.MidSplit);

        // ゲート通過時の高さ・速度・向きを引き継ぎ、ワープせず走り抜けた感触にする。
        var onGround = nextMap.IsSupported(nextPlayerS, crossingPlayer.Y);
        nextPlayer = nextPlayer with
        {
            S = nextPlayerS,
            Y = crossingPlayer.Y,
            VelS = crossingPlayer.VelS,
            VelY = onGround ? 0f : crossingPlayer.VelY,
            Facing = crossingPlayer.Facing,
            Locomotion = onGround
                ? (crossingPlayer.Locomotion is FighterLocomotionState.Walk or FighterLocomotionState.Dash
                    ? crossingPlayer.Locomotion
                    : FighterLocomotionState.Idle)
                : FighterLocomotionState.Fall,
            PrevButtons = ReadInput().Buttons,
        };

        ApplyRunSpecs(run);
        BattleHud.Dungeon.RunFloor = run.Run.Floor;
        BattleHud.ShowBuild(run.Run.Cards);
        LoadRun(run);
        UpdateBgm();

        // プレイヤーの補間とカメラ座標を地続きにスライドし、敵だけを即座に新位置へ置く。
        _previous[_localPlayer] = nextPlayer with { S = nextPlayerS - stepDeltaS };
        CameraRig.ShiftS(deltaS);
        for (var i = FirstEnemy; i < _current.Length; i++)
        {
            _previous[i] = _current[i];
            SnapView(i);
        }

        if (run.Run.IsInSpecialNode)
        {
            if (prebuiltSpecial is not null)
            {
                _specialStage.AttachPrebuilt(run.Run, nextMap, prebuiltSpecial);
            }
            else
            {
                StartPhysicalSpecialNode(run);
            }
        }
        else if (run.Run.IsPaused)
        {
            _wipeoutSlowFactor = WipeoutDraftSlowFactor;
            _wipeoutDimActive = true;
            OpenPausedOverlay(run);
        }
    }

    private void ChooseRoute(int slot)
    {
        if (_run is not { } run || !RunSim.ChooseRoute(_runRules, run, slot))
        {
            return;
        }

        _route.Close();
        EnterChosenFloor(run);
    }

    /// <summary>休憩・イベント・ショップのダミー3Dステージ（目印と右端出口ゲート）を表示し、通常操作で歩ける状態にする。</summary>
    private void StartPhysicalSpecialNode(RunSnapshot run)
    {
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        ResetGlitch();
        _node.Close();

        var activeMap = _runRules.GetActiveMap(run.Run);
        _specialStage.Show(Stage, run.Run, activeMap);
    }

    /// <summary>ダミー特殊ノードステージ中の1ティック。自由に歩いて右端の出口ゲートへ入ると次へ進む。</summary>
    private void StepPhysicalSpecialNode(RunSnapshot run)
    {
        if (!_specialStage.IsActive)
        {
            StartPhysicalSpecialNode(run);
        }

        HoldFrame();
        var activeMap = _runRules.GetActiveMap(run.Run);
        ref var player = ref run.Fighters[RunRules.Player];
        var savedHp = player.Hp;
        var savedMp = player.Mp;
        var savedCd0 = player.SkillCd0;
        var savedCd1 = player.SkillCd1;
        var savedCd2 = player.SkillCd2;
        var savedCd3 = player.SkillCd3;

        Span<InputFrame> inputs = stackalloc InputFrame[RunRules.FighterCount];
        inputs.Clear();
        inputs[RunRules.Player] = ReadInput();
        CombatWorld.Step(run.Fighters, inputs, _specs, activeMap, _events, ref run.World, run.Projectiles);

        player.Hp = savedHp;
        player.Mp = savedMp;
        player.SkillCd0 = savedCd0;
        player.SkillCd1 = savedCd1;
        player.SkillCd2 = savedCd2;
        player.SkillCd3 = savedCd3;

        LoadRun(run);
        PlayEvents();

        if (player.S >= _specialStage.ExitS)
        {
            BattleHud.Flash(NodeLook.Get(run.Run.Node).Color);
            _specialStage.Clear();
            CompleteSpecialNode();
        }
    }

    private void CompleteSpecialNode()
    {
        if (_run is not { } run || !RunSim.CompleteSpecialNode(_runRules, run))
        {
            return;
        }

        _node.Close();
        _specialStage.Clear();
        if (run.Run.IsAwaitingRoute)
        {
            StartPhysicalRouteSelect(run);
        }
        else
        {
            EnterChosenFloor(run);
        }
    }

    /// <summary>選んだ先のフロアを暗転なしで映し、戦闘やダミー特殊ノードならワープインさせる。</summary>
    private void EnterChosenFloor(RunSnapshot run)
    {
        // 決定に使ったキーを押し続けていても、次の戦闘でジャンプなどが暴発しないようにする。
        run.Fighters[RunRules.Player].PrevButtons = ReadInput().Buttons;
        ShowFloor(run);
        if (run.Run.IsAwaitingRoute)
        {
            StartPhysicalRouteSelect(run);
        }
        else if (run.Run.IsInSpecialNode)
        {
            StartPhysicalSpecialNode(run);
            WarpIn();
        }
        else if (run.Run.IsPaused)
        {
            _wipeoutSlowFactor = WipeoutDraftSlowFactor;
            _wipeoutDimActive = true;
            OpenPausedOverlay(run);
        }
        else
        {
            WarpIn();
        }
    }

    private void StartWipeoutSlow()
    {
        _skillTypography.ShowWipeout();
        Audio.PlayWipeout();
        _wipeoutTicks = WipeoutQuarterSlowTicks;
        _wipeoutSlowFactor = WipeoutQuarterSlowFactor;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = true;
    }

    private void SwitchWipeoutSlowFactor(int nextFactor)
    {
        if (_wipeoutSlowFactor == nextFactor)
        {
            return;
        }

        // 切り替え瞬間に補間が巻き戻らないよう、現在のサブティック比率を引き継ぐ。
        _wipeoutSlowSubTick = _wipeoutSlowFactor > 0
            ? (_wipeoutSlowSubTick * nextFactor) / _wipeoutSlowFactor
            : 0;
        _wipeoutSlowFactor = nextFactor;
    }

    private bool AdvanceWipeoutSlowTick()
    {
        if (_wipeoutSlowFactor <= 1)
        {
            return true;
        }

        _wipeoutSlowSubTick++;
        if (_wipeoutSlowSubTick < _wipeoutSlowFactor)
        {
            return false;
        }

        _wipeoutSlowSubTick = 0;
        return true;
    }

    /// <summary>フロア一掃後〜カードや行き先を選び終えるまでの間、リソースを変えずに戦闘の見た目だけをスローで進め続ける。</summary>
    private void StepDraftBackground(RunSnapshot run)
    {
        HoldFrame();
        ref var player = ref run.Fighters[RunRules.Player];
        var savedHp = player.Hp;
        var savedMp = player.Mp;
        var savedCd0 = player.SkillCd0;
        var savedCd1 = player.SkillCd1;
        var savedCd2 = player.SkillCd2;
        var savedCd3 = player.SkillCd3;

        Span<InputFrame> emptyInputs = stackalloc InputFrame[RunRules.FighterCount];
        emptyInputs.Clear();
        CombatWorld.Step(run.Fighters, emptyInputs, _specs, _runRules.GetActiveMap(run.Run), _events, ref run.World, run.Projectiles);

        player.Hp = savedHp;
        player.Mp = savedMp;
        player.SkillCd0 = savedCd0;
        player.SkillCd1 = savedCd1;
        player.SkillCd2 = savedCd2;
        player.SkillCd3 = savedCd3;

        LoadRun(run);
        PlayEvents();
    }

    /// <summary>決着した瞬間に報酬を保存し、倒れる様子を見せてから結果の画面を開く。</summary>
    private void FinishRun(RunSnapshot run)
    {
        if (!_isRewarded)
        {
            _isRewarded = true;
            _metaBefore = Save!.Meta;
            _reward = MetaRules.ResolveRunReward(_metaBefore, RunSim.GetResult(_runRules, run.Run));
            Save.Meta = _reward.After;
            Save.Save();
            _options.SetUnlocks(Save.Unlocks, Save.UnlockAllCosmetics);
        }

        if (run.Run.Phase != RunPhase.StageClear && run.Run.PhaseTicks == View.DungeonHud.ResultDelayTicks + 1)
        {
            _result.Open(_metaBefore, RunSim.GetResult(_runRules, run.Run), _reward);
        }
    }

    private void ChooseCard(int slot)
    {
        if (_run is not { } run)
        {
            return;
        }

        _isChangingFloor = _floorFader.Run(() =>
        {
            // 暗転の間に、オンラインの試合などが始まっていれば何もしない。
            if (_run != run)
            {
                return;
            }

            RunSim.ChooseDraft(_runRules, run, slot);
            _draft.Close();
            _isChangingFloor = false;
            EnterChosenFloor(run);
        });
        if (_isChangingFloor)
        {
            _wipeoutDimActive = false;
        }
        else
        {
            _draft.Open(run.Run);
        }
    }

    private void RerollCards()
    {
        if (_run is { } run && RunSim.RerollDraft(_runRules, run))
        {
            _draft.Open(run.Run);
        }
    }

    /// <summary>ランの今の状態を、描画と演出が見る形へ写し取る。</summary>
    private void LoadRun(RunSnapshot run)
    {
        _world = run.World;
        ref readonly var state = ref run.Run;
        _dungeon = new DungeonState
        {
            Phase = state.Phase switch
            {
                RunPhase.BossIntro => DungeonPhase.BossIntro,
                RunPhase.StageClear => DungeonPhase.StageClear,
                RunPhase.GameOver => DungeonPhase.GameOver,
                _ => state.Node.IsBoss() ? DungeonPhase.BossFight : DungeonPhase.Wave1,
            },
            PhaseTicks = state.PhaseTicks,
            ElapsedTicks = state.ElapsedTicks,
            ActiveMinS = state.ActiveMinS,
            ActiveMaxS = state.ActiveMaxS,
            WaveEnemiesAlive = state.EnemiesAlive,
            TotalEnemiesDefeated = state.TotalEnemiesDefeated,
            MaxCombo = state.MaxCombo,
            DamageTaken = state.DamageTaken,
            IsBossEnraged = state.IsBossEnraged,
            Rank = state.Rank,
        };
    }
}
