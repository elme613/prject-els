using System;
using Els.Game.Data;
using Els.Game.Flow;
using Els.Sim;

namespace Els.Game.Main;

/// <summary>ステージに入った直後に始めること。</summary>
public enum StageLaunch
{
    /// <summary>敵の動かない練習場。</summary>
    Training,

    /// <summary>4フロアのラン。</summary>
    Run,

    /// <summary>練習場で、マルチプレイのウインドウを開いておく。</summary>
    Online,
}

/// <summary>ローグライトのラン（4フロア・強化カード・報酬）の進行。戦闘の描画と演出は、練習場やオンラインと同じものを使う。</summary>
public partial class BattleRunner
{
    private UpgradeDraftOverlay _draft = null!;
    private RunResultOverlay _result = null!;
    private ScreenFader _floorFader = null!;
    private RunRules _runRules = null!;

    /// <summary>進行中のラン。練習場とオンラインでは null。<see cref="_current"/> と <see cref="_projectiles"/> は、この中の配列をそのまま指す。</summary>
    private RunSnapshot? _run;

    /// <summary>次のフロアへ移る暗転の途中か。明るくなり始めるまで戦闘を進めない。</summary>
    private bool _isChangingFloor;

    /// <summary>このランの報酬を受け取ったか。2度受け取らないよう、決着の瞬間に1度だけ計算する。</summary>
    private bool _isRewarded;

    /// <summary>WIPEOUT 表示の残りティック。終わったら強化カードを自動で開く。</summary>
    private int _wipeoutTicks;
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
        _result = new RunResultOverlay { Name = "RunResultOverlay" };
        AddChild(_result);
        _result.RetryRequested += () => _floorFader.Run(StartRun);
        _result.ReturnRequested += ReturnToHub;

        // カード選択と結果より手前、オプションより奥に置く。
        _floorFader = new ScreenFader { Name = "FloorFader", Layer = 40, Duration = 0.22f };
        AddChild(_floorFader);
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

    /// <summary>今の武器と恒久強化で、フロア1から出撃する。</summary>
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
        _draft.Close();
        _result.Close();
        BattleHud.InRun = false;
        BattleHud.Dungeon.RunFloor = null;
        BattleHud.ShowBuild(default);
    }

    /// <summary>始まったばかりのフロアの性能・地形・敵を、画面へ反映する。</summary>
    private void ShowFloor(RunSnapshot run)
    {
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
        HoldFrame();
        if (_isChangingFloor)
        {
            return;
        }

        if (run.Run.IsAwaitingDraft)
        {
            // WIPEOUT を見せてから、次のフロアへの強化カードを自動で開く。
            if (_wipeoutTicks > 0 && --_wipeoutTicks == 0)
            {
                _draft.Open(run.Run);
            }

            return;
        }

        var wasFinished = run.Run.IsFinished;
        ApplyDebugSettings(ref run.World);
        RunSim.Step(_runRules, run, ReadInput(), _events, EnemyAiEnabled);
        LoadRun(run);
        PlayEvents();
        UpdateBgm();
        if (run.Run.IsAwaitingDraft)
        {
            BattleHud.Dungeon.ShowWipeout();
            Audio.PlayWipeout();
            _wipeoutTicks = 75;
        }
        else if (run.Run.IsFinished)
        {
            if (!wasFinished && run.Run.Phase == RunPhase.StageClear)
            {
                BattleHud.Dungeon.ShowWipeout();
                Audio.PlayWipeout();
            }

            FinishRun(run);
        }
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

        if (run.Run.PhaseTicks == View.DungeonHud.ResultDelayTicks + 1)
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
            ShowFloor(run);
        });
        if (!_isChangingFloor)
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
                _ => state.Floor == RunRules.BossFloor ? DungeonPhase.BossFight : DungeonPhase.Wave1,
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
