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

    /// <summary>1-1 の前の準備エリア。夜の野営地で、職業・着せ替え・成長を整えてから出撃する。</summary>
    PrepCamp,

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
    private GlitchTransition _glitchTransition = null!;
    private RunRules _runRules = null!;

    /// <summary>進行中のラン。練習場とオンラインでは null。<see cref="_current"/> と <see cref="_projectiles"/> は、この中の配列をそのまま指す。</summary>
    private RunSnapshot? _run;

    /// <summary>次のフロアへ移る幕が閉じている途中か。開き始めるまで戦闘を進めず、元のフロアを映しておく。</summary>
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

    /// <summary>画面に映しているフロア。特殊ノードへは背景を変えずに進むので、ランのフロアより遅れることがある。</summary>
    private int _shownFloor;
    private MetaProgress _metaBefore;
    private RunReward _reward;

    /// <summary>成長と見た目のセーブデータ。画面の切り替えを受け持つ側が渡し、なければ自分で読み込む。</summary>
    public SaveManager? Save { get; set; }

    public StageLaunch Launch { get; set; } = StageLaunch.Training;

    /// <summary>準備エリアへ戻る操作がされた。受け取る側がなければ、オプションに戻る操作を出さず、その場で準備エリアを始める。</summary>
    public event Action? ReturnRequested;

    /// <summary>タイトルへ戻る操作がされた。受け取る側がなければ、戻る操作は出さない。</summary>
    public event Action? TitleRequested;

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
        AddRestOverlays();
        AddShopOverlays();
        _result = new RunResultOverlay { Name = "RunResultOverlay" };
        AddChild(_result);
        _result.RetryRequested += () => _floorFader.Run(StartRun);
        _result.ReturnRequested += ReturnToPrepCamp;

        // カード選択と結果より手前、オプションより奥に置く。
        _floorFader = new ScreenFader { Name = "FloorFader", Layer = 40, Duration = 0.22f };
        AddChild(_floorFader);
        _glitchTransition = new GlitchTransition { Name = "GlitchTransition", Layer = 40 };
        AddChild(_glitchTransition);
        AddRunJumps();
    }

    private void ReturnToPrepCamp()
    {
        if (ReturnRequested is null)
        {
            _floorFader.Run(StartPrepCamp);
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
        ResetStage();
        _runRules = new RunRules(Stage.Map, _spec, Save!.Meta.Upgrades);
        var run = new RunSnapshot();
        RunSim.Start(_runRules, (uint)Random.Shared.NextInt64(), run);
        SetUpRun(run);
        BattleHud.InRun = true;
        ShowFloor(run);
    }

    /// <summary>始めたばかりのランを、今の戦闘として描画につなぐ。</summary>
    private void SetUpRun(RunSnapshot run)
    {
        SetUpBattle(_runRules.GetSpecs(run.Run), playerCount: 1, localPlayer: 0, run.Projectiles.Length);
        _run = run;
        _current = run.Fighters;
        _projectiles = run.Projectiles;
        BattleHud.ShowTraining(false);
        ShowSwitches();
    }

    /// <summary>ランを片付ける。練習場やオンラインを始める前に呼ばれる。</summary>
    private void LeaveRun()
    {
        _run = null;
        _inPrepCamp = false;
        if (_glitchTransition.IsClosing)
        {
            // 閉じきった裏で次を始めたときは、幕が開く演出を残す。
            _glitchTransition.Cancel();
        }

        _isChangingFloor = false;
        _isRewarded = false;
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        ResetGlitch();
        ShowBoss(NodeKind.EliteBoss);
        ResetStage();
        CloseRunOverlays();
        _skillWindow.ClearRun();
        BattleHud.InRun = false;
        BattleHud.SecondaryWeapon = null;
        BattleHud.Dungeon.RunFloor = null;
        BattleHud.Dungeon.PlaceName = null;
        BattleHud.ShowBuild(default);
    }

    private void CloseRunOverlays()
    {
        _draft.Close();
        _route.Close();
        _node.Close();
        _result.Close();
        CloseRestOverlays();
        CloseShopOverlays();
    }

    /// <summary>始まったばかりのフロアの性能・地形・敵を、画面へ反映する。</summary>
    private void ShowFloor(RunSnapshot run)
    {
        _wipeoutTicks = 0;
        _wipeoutSlowFactor = 1;
        _wipeoutSlowSubTick = 0;
        _wipeoutDimActive = false;
        _shownFloor = run.Run.Floor;
        ResetGlitch();
        ShowBoss(run.Run.Node);
        LeaveRestCamp();
        LeaveShopArea();
        if (run.Run.Node == NodeKind.Rest)
        {
            EnterRestCamp(run);
        }
        else if (run.Run.Node == NodeKind.Shop)
        {
            EnterShopArea(run);
        }
        else
        {
            var floorMap = _runRules.GetActiveMap(run.Run);
            Stage.ApplyProceduralStage(
                run.Run.Seed, run.Run.Floor, floorMap.Platforms, floorMap.MidSplit, floorMap.GroundProfile, run.Run.Chapter, run.Run.Node,
                (floorMap.MinS, floorMap.MaxS));
        }

        ApplyStageTheme();
        ApplyRunSpecs(run);
        BattleHud.Dungeon.RunFloor = run.Run.Floor;
        BattleHud.ShowBuild(run.Run.Cards);
        LoadRun(run);
        ResetViews();
    }

    private void ApplyRunSpecs(RunSnapshot run)
    {
        _specs = _runRules.GetSpecs(run.Run).ToArray();
        if (_restCamp.Visible)
        {
            _specs[RunRules.Boss] = ScarecrowSpec;
        }

        BattleHud.SecondaryWeapon = run.Run.SecondaryWeapon;
        BattleHud.Setup(_specs[_localPlayer]);

        // 準備エリアはランの外なので、保存済みの配置をそのまま変えられるようにしておく。
        if (!_inPrepCamp)
        {
            _skillWindow.SetRun(run.Run, _specs[RunRules.Player]);
        }
    }

    /// <summary>スキル配置ウインドウで選んだ習得済みのスキルを、ランの枠に入れる。</summary>
    private void EquipRunSkill(int slot, int skillIndex)
    {
        if (_run is not { } run || _inPrepCamp || !RunSim.EquipSkill(_runRules, run, slot, skillIndex))
        {
            return;
        }

        ApplyRunSpecs(run);
        RefreshRestMenu(run);
        RefreshShopMenu(run);
    }

    private void StepRun(RunSnapshot run)
    {
        if (_isChangingFloor)
        {
            HoldFrame();
            return;
        }

        if (IsResting)
        {
            StepRestCamp(run);
            return;
        }

        if (IsShopping)
        {
            StepShopArea(run);
            return;
        }

        if (run.Run.IsPaused)
        {
            if (run.Run.Floor != _shownFloor)
            {
                // 背景と違うフロアの地形では動かせないので、そのまま止めておく。
                HoldFrame();
            }
            else if (AdvanceWipeoutSlowTick())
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
        if (run.Run.SubPhase == RunSubPhase.WipeoutTransition
            && run.Run.PhaseTicks >= RunRules.WipeoutTicks - 1
            && run.Run.Stage >= RunRules.StagesPerChapter - 1
            && !_runRules.CanDraft(run.Run))
        {
            // 全カードが上限なら、次のティックでカード選択を飛ばして X-8 以降の戦闘へ移るので、進める前に幕を閉じる。
            // 選択の画面へ入る普段の突破では、幕を挟まない。
            ChangeFloor(run, () =>
            {
                FinishWipeout(run);
                return true;
            });
            return;
        }

        var wasFinished = run.Run.IsFinished;
        var previousSubPhase = run.Run.SubPhase;
        ApplyDebugSettings(ref run.World);
        RunSim.Step(_runRules, run, ReadInput(), _events, EnemyAiEnabled);
        LoadRun(run);
        PlayEvents();
        _hazards.OnTick(run.Hazards);
        UpdateBgm();
        if (run.Run.IsPaused)
        {
            OpenPausedOverlay(run);
            SwitchWipeoutSlowFactor(WipeoutDraftSlowFactor);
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
            _draft.Open(run.Run, _specs[RunRules.Player]);
        }
        else if (run.Run.IsAwaitingRoute)
        {
            _route.Open(run.Run, run.Fighters[RunRules.Player].Hp, _specs[RunRules.Player].MaxHp, Save!.Meta.Shards);
        }
        else if (run.Run.IsInSpecialNode)
        {
            _node.Open(run.Run, run.Fighters[RunRules.Player].Hp, _specs[RunRules.Player].MaxHp, Save!.Meta.Shards);
        }
    }

    /// <summary>マップで選んだ行き先へ進む。戦闘と休憩マップとショップなら幕を挟み、イベントなら画面だけを切り替える。</summary>
    private void ChooseRoute(int slot)
    {
        if (_run is not { } run || _isChangingFloor || !run.Run.IsAwaitingRoute || run.Run.GetRouteNode(slot) is not { } node)
        {
            return;
        }

        if (node == NodeKind.Event)
        {
            SwitchOverlay(run, Advance);
        }
        else
        {
            ChangeFloor(run, Advance);
        }

        bool Advance() => RunSim.ChooseRoute(_runRules, run, slot);
    }

    /// <summary>特殊ノードを終える。X-2〜X-6 なら続けて次の行き先を選ぶマップを開き、X-7 なら幕を挟んで X-8 へ進む。</summary>
    private void CompleteSpecialNode()
    {
        if (_run is not { } run || _isChangingFloor || !run.Run.IsInSpecialNode)
        {
            return;
        }

        var color = NodeLook.Get(run.Run.Node).Color;
        var advanced = run.Run.Stage < RunRules.StagesPerChapter - 1
            ? SwitchOverlay(run, Advance)
            : ChangeFloor(run, Advance);
        if (advanced)
        {
            CloseRestOverlays();
            CloseShopOverlays();
            BattleHud.Flash(color);
        }

        bool Advance() => RunSim.CompleteSpecialNode(_runRules, run);
    }

    /// <summary>背景は止めたまま、幕を挟まずにランを進め、次の選択画面へ切り替える。</summary>
    /// <param name="advance">ランを次の選択待ちへ進める処理。false を返せば、何も変えない。</param>
    private bool SwitchOverlay(RunSnapshot run, Func<bool> advance)
    {
        ref var player = ref run.Fighters[RunRules.Player];
        var standing = player;
        if (!advance())
        {
            return false;
        }

        // 背景のカメラが動かないよう、次の戦闘で入口に立つまでは元の場所に居させる。回復した分だけは反映する。
        player = standing with
        {
            Hp = player.Hp,
            Mp = player.Mp,
            SkillCd0 = player.SkillCd0,
            SkillCd1 = player.SkillCd1,
            SkillCd2 = player.SkillCd2,
            SkillCd3 = player.SkillCd3,
        };
        HoldFrame();
        LoadRun(run);
        UpdateBgm();
        BattleHud.Dungeon.RunFloor = run.Run.Floor;
        CloseRunOverlays();

        // 等速で動かしていた休憩マップとショップも、戦闘の後と同じく暗くしてスローで流す。
        SwitchWipeoutSlowFactor(WipeoutDraftSlowFactor);
        _wipeoutDimActive = true;
        OpenPausedOverlay(run);
        return true;
    }

    /// <summary>今のフロアを映したままグリッチの幕を閉じ、閉じきった裏でランを進めて次のフロアへ差し替える。</summary>
    /// <param name="advance">ランを次のフロアへ進める処理。false を返せば、差し替えずに幕を開く。</param>
    /// <returns>前の切り替えが終わっていなければ、何もせずに false。</returns>
    private bool ChangeFloor(RunSnapshot run, Func<bool> advance)
    {
        var started = _glitchTransition.Run(() =>
        {
            // 幕が閉じる間に、オンラインの試合などが始まっていれば何もしない。
            if (_run != run)
            {
                return;
            }

            _isChangingFloor = false;
            if (advance())
            {
                CloseRunOverlays();
                EnterChosenFloor(run);
            }
        });
        _isChangingFloor |= started;
        return started;
    }

    /// <summary>WIPEOUT 演出の最後の1ティックを進め、次のフロアか選択待ちへ移す。</summary>
    private void FinishWipeout(RunSnapshot run)
    {
        ApplyDebugSettings(ref run.World);
        RunSim.Step(_runRules, run, InputFrame.Empty, _events, EnemyAiEnabled);
    }

    /// <summary>次のフロアを映し、戦闘ならワープインさせ、選択待ちならその画面を開く。幕の裏で呼ぶ。</summary>
    private void EnterChosenFloor(RunSnapshot run)
    {
        // 決定に使ったキーを押し続けていても、次の戦闘でジャンプなどが暴発しないようにする。
        run.Fighters[RunRules.Player].PrevButtons = ReadInput().Buttons;
        ShowFloor(run);
        if (IsResting)
        {
            WarpIn();
            OpenRestBar(run);
        }
        else if (IsShopping)
        {
            WarpIn();
            OpenShopBar(run);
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
        CombatWorld.Step(run.Fighters, emptyInputs, _specs, _restCamp.Visible || _shopArea.Visible ? _restMap : _runRules.GetActiveMap(run.Run), _events, ref run.World, run.Projectiles);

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

    /// <summary>選んだカードを取る。次が行き先の選択なら幕を挟まずマップを開き、戦闘なら幕を挟んで次のフロアへ進む。</summary>
    private void ChooseCard(int slot)
    {
        if (_run is not { } run)
        {
            return;
        }

        if (!_isChangingFloor && run.Run.Stage < RunRules.StagesPerChapter - 1 && RunSim.ChooseDraft(_runRules, run, slot))
        {
            _draft.Close();
            ApplyRunSpecs(run);
            BattleHud.ShowBuild(run.Run.Cards);
            LoadRun(run);
            OpenPausedOverlay(run);
            return;
        }

        var started = ChangeFloor(run, () =>
        {
            RunSim.ChooseDraft(_runRules, run, slot);
            return true;
        });
        if (started)
        {
            _wipeoutDimActive = false;
        }
        else
        {
            _draft.Open(run.Run, _specs[RunRules.Player]);
        }
    }

    private void RerollCards()
    {
        if (_run is { } run && RunSim.RerollDraft(_runRules, run))
        {
            _draft.Open(run.Run, _specs[RunRules.Player]);
        }
    }

    /// <summary>ランの今の状態を、描画と演出が見る形へ写し取る。</summary>
    private void LoadRun(RunSnapshot run)
    {
        _world = run.World;
        ref readonly var state = ref run.Run;
        BattleHud.ShowCoins(state.Coins);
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
