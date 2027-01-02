using System;
using Els.Game.Flow;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>
/// 1-1 の前の準備エリア。ランの休憩マップと同じ野営地を、報酬も進行もない仮のランとして動かし、
/// 焚き火メニューでの職業・着せ替え・成長の変更を、その場でキャラとHUDへ反映する。
/// </summary>
public partial class BattleRunner
{
    /// <summary>カメラへまっすぐ向く角度（ラジアン）と、そこへ回る速さ。</summary>
    private const float PrepFrontYaw = -Mathf.Pi * 0.5f;
    private const float PrepTurnSharpness = 9f;

    private PrepCampOverlay _prepMenu = null!;

    /// <summary>準備エリアにいるか。このとき <see cref="_run"/> は仮のランで、戦績にも報酬にもならない。</summary>
    private bool _inPrepCamp;

    /// <summary>メニューを開いている間の、キャラの向き。</summary>
    private float _prepYaw;

    private void AddPrepMenu()
    {
        _prepMenu = new PrepCampOverlay { Name = "PrepCampOverlay", Save = Save!, Loadouts = _skillLoadouts, IsBlocked = () => IsMenuOpen };
        AddChild(_prepMenu);
        _prepMenu.WeaponSelected += SetWeapon;
        _prepMenu.AppearanceChanged += look =>
        {
            SetAppearance(look);
            _options.SetAppearance(look);
        };
        _prepMenu.MetaChanged += () =>
        {
            _options.SetUnlocks(Save!.Unlocks, Save.UnlockAllCosmetics);
            if (_run is { } run && _inPrepCamp)
            {
                RebuildPrepCamp(run);
            }
        };
        _prepMenu.DepartRequested += DepartFromPrepCamp;
        _prepMenu.Closed += OnRestMenuClosed;
    }

    /// <summary>準備エリアを始める。出撃するまで、ランの記録は何も変わらない。</summary>
    private void StartPrepCamp()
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
        RunSim.EquipAllSkills(_spec.Skills, run);
        ref var state = ref run.Run;
        state.Node = NodeKind.Rest;
        state.Phase = RunPhase.Intermission;
        state.SubPhase = RunSubPhase.SpecialNode;
        state.PhaseTicks = 0;
        state.EnemiesAlive = 0;
        SetUpRun(run);
        _inPrepCamp = true;
        BattleHud.Dungeon.PlaceName = "準備エリア";
        ref var player = ref run.Fighters[RunRules.Player];
        player.RefillResources(_runRules.GetSpecs(state)[RunRules.Player]);
        player.PrevButtons = ReadInput().Buttons;
        ShowFloor(run);
        OpenRestBar(run);
    }

    /// <summary>職業か恒久強化の変更を、準備エリアのキャラの性能とHUDへ反映し、HPとMPを満たす。</summary>
    private void RebuildPrepCamp(RunSnapshot run)
    {
        _runRules = new RunRules(Stage.Map, _spec, Save!.Meta.Upgrades);
        RunSim.EquipAllSkills(_spec.Skills, run);
        ApplyRunSpecs(run);
        run.Fighters[RunRules.Player].RefillResources(_specs[RunRules.Player]);
        LoadRun(run);
    }

    /// <summary>保存しているスキル配置の変更を、準備エリアのキャラとメニューへ反映する。</summary>
    private void RebuildPrepSkills(RunSnapshot run)
    {
        _runRules = new RunRules(Stage.Map, _spec, _runRules.Meta);
        RunSim.EquipAllSkills(_spec.Skills, run);
        ApplyRunSpecs(run);
        RefreshRestMenu(run);
    }

    private void OpenPrepMenu()
    {
        _prepYaw = Fighter.Yaw;
        _prepMenu.Open();
    }

    /// <summary>グリッチの幕を挟み、今の職業と成長で 1-1 へ出撃する。</summary>
    private void DepartFromPrepCamp()
    {
        if (!_inPrepCamp || _isChangingFloor)
        {
            return;
        }

        _isChangingFloor = _glitchTransition.Run(() =>
        {
            // 幕が閉じる間に、練習場やオンラインの試合が始まっていれば何もしない。
            if (!_inPrepCamp)
            {
                return;
            }

            StartRun();

            // 決定に使ったキーを押し続けていても、ジャンプなどが暴発しないようにする。
            _current[_localPlayer].PrevButtons = ReadInput().Buttons;
            WarpIn();
        });
    }

    /// <summary>メニューを開いている間、キャラを画面の左側へ寄せ、選んでいるものが見える向きへ回す。</summary>
    private void UpdatePrepView(float delta)
    {
        CameraRig.MenuFraming = _prepMenu.Visible;
        if (_inPrepCamp)
        {
            // 画面上部の場所の名前が、メニューの縁に切れて残らないようにする。
            BattleHud.Dungeon.Visible = !_prepMenu.Visible;
        }

        if (!_prepMenu.Visible)
        {
            Fighter.FixedYaw = null;
            return;
        }

        _prepYaw = Mathf.Lerp(_prepYaw, PrepFrontYaw + Mathf.DegToRad(_prepMenu.ViewDegrees), ViewParts.Damp(PrepTurnSharpness, delta));
        Fighter.FixedYaw = _prepYaw;
    }
}
