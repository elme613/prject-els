using System;
using Els.Game.Flow;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>ランの休憩マップ。夜の野営地を自由に動いてカカシを殴れる間、ランの時間は止めておき、回復・転職・スキル強化の結果だけをランへ伝える。</summary>
public partial class BattleRunner
{
    /// <summary>カメラの注視点を収める範囲。野営地の外の、何もない所を映しすぎないようにする。</summary>
    private const float RestFocusMargin = 5.2f;

    /// <summary>焚き火とショップのメニューを開く操作。近くでは、弱攻撃の代わりにメニューが開く。</summary>
    private static readonly StringName RestMenuAction = "attack_z";

    /// <summary>休憩マップのカカシの性能。当たりの高さを、見た目の背丈に合わせる。</summary>
    private static readonly FighterSpec ScarecrowSpec = FighterSpec.RestScarecrowDefault with { HurtboxHeight = ScarecrowMeshes.Height };

    private RestCamp3D _restCamp = null!;
    private RestMenuOverlay _restMenu = null!;
    private RestCampBar _restBar = null!;

    /// <summary>休憩マップかショップの地形。</summary>
    private LineMap _restMap = new(0f, 1f, 0f);

    /// <summary>前のティックで、焚き火かショップのメニューのキーを押していたか。</summary>
    private bool _restMenuKeyHeld;

    /// <summary>休憩マップに滞在していて、自由に動けるか。次の行き先を選ぶ間や、フロアを移る途中で地形が違う間は含まない。</summary>
    private bool IsResting => _restCamp.Visible && _run is { Run: { IsInSpecialNode: true, Node: NodeKind.Rest } } run && run.Run.Floor == _shownFloor;

    private void AddRestCamp()
    {
        _restCamp = new RestCamp3D { Name = "RestCamp", Visible = false };
        Stage.AddChild(_restCamp);
    }

    private void AddRestOverlays()
    {
        _restBar = new RestCampBar { Name = "RestCampBar", IsBlocked = () => IsMenuOpen };
        AddChild(_restBar);
        _restBar.MenuRequested += OpenRestMenu;
        _restBar.DepartRequested += () =>
        {
            if (_inPrepCamp)
            {
                DepartFromPrepCamp();
            }
            else
            {
                CompleteSpecialNode();
            }
        };
        if (TitleRequested is not null)
        {
            _restBar.TitleRequested += () => TitleRequested?.Invoke();
        }

        _restMenu = new RestMenuOverlay { Name = "RestMenuOverlay", IsBlocked = () => IsMenuOpen };
        AddChild(_restMenu);
        _restMenu.HealChosen += () => UseRestAction(run => RunSim.UseRestHeal(_runRules, run), "HP・MP・スキルの再使用待ちを全回復しました");
        _restMenu.ClassChosen += secondary => UseRestAction(
            run => RunSim.UseRestClassChange(_runRules, run, secondary), $"「{DualClassCatalog.Get(_runRules.Weapon, secondary).DisplayName}」に転職しました");
        _restMenu.SkillChosen += slot => UseRestAction(
            run => RunSim.UseRestUpgradeSkill(_runRules, run, slot), $"スキル{slot + 1}「{GetSkillName(slot)}」を強化しました");
        _restMenu.DepartRequested += CompleteSpecialNode;
        _restMenu.Closed += OnRestMenuClosed;
        AddPrepMenu();
    }

    private string GetSkillName(int slot) =>
        _specs[RunRules.Player] is var spec && spec.Skills[slot] is { } skill ? spec.Moves[skill.MoveId].Name : string.Empty;

    private void CloseRestOverlays()
    {
        _restMenu.Close();
        _prepMenu.Close();
        _restBar.Close();
    }

    /// <summary>夜の野営地を組み立て、プレイヤーを入口に、カカシを奥に立たせる。<see cref="ShowFloor"/> から、性能を反映する前に呼ぶ。</summary>
    private void EnterRestCamp(RunSnapshot run)
    {
        Stage.ApplyProceduralStage(
            run.Run.Seed, run.Run.Floor, [], chapter: run.Run.Chapter, node: NodeKind.Rest, activeRange: (RestCamp3D.MinS, RestCamp3D.MaxS));
        _restMap = RestCamp3D.CreateMap(Stage.Map);
        _restCamp.Build(Stage);
        CameraRig.FocusRange = (RestCamp3D.MinS + RestFocusMargin, RestCamp3D.MaxS - RestFocusMargin);

        // 動かせるのはプレイヤーとカカシだけ。技の通し番号は、前の戦闘の当たりと取り違えないよう引き継ぐ。
        for (var i = RunRules.FirstMinion; i < RunRules.Boss; i++)
        {
            run.Fighters[i] = FighterState.CreateVanished(_restMap, _restMap.MaxS) with { AttackInstanceId = run.Fighters[i].AttackInstanceId };
        }

        ref var player = ref run.Fighters[RunRules.Player];
        player.S = player.SpawnS = RestCamp3D.PlayerS;
        player.Y = player.SpawnY = _restMap.GetGroundY(RestCamp3D.PlayerS);
        player.DepthLane = 0;
        run.Fighters[RunRules.Boss] = FighterState.CreateGrounded(_restMap, RestCamp3D.ScarecrowS, ScarecrowSpec, -1, FighterState.EnemyTeam) with
        {
            AttackInstanceId = run.Fighters[RunRules.Boss].AttackInstanceId,
        };
    }

    private void LeaveRestCamp()
    {
        _restCamp.Clear();
        CameraRig.FocusRange = null;
    }

    private void OpenRestBar(RunSnapshot run)
    {
        _restMenuKeyHeld = true;
        if (_inPrepCamp)
        {
            _restBar.OpenPrep();
        }
        else
        {
            _restBar.Open(run.Run);
        }
    }

    /// <summary>休憩マップを1ティック進める。ランの経過時間も戦績も変えず、敵の操作も行わない。</summary>
    private void StepRestCamp(RunSnapshot run)
    {
        HoldFrame();
        ref var player = ref run.Fighters[RunRules.Player];
        var nearCampfire = player.Grounded && RestCamp3D.IsNearCampfire(player.S);
        _restCamp.PromptKey = GetRestMenuKeyLabel();
        _restCamp.PromptVisible = nearCampfire && !_restMenu.Visible && !_prepMenu.Visible;
        var pressed = ReadAreaMenuKey();
        if (_restMenu.Visible)
        {
            return;
        }

        if (pressed && nearCampfire && !_prepMenu.Visible && player.ActiveMove == MoveId.None)
        {
            OpenRestMenu();
            return;
        }

        // 準備エリアのメニューを開いている間は、操作だけを止め、ジャンプや技の途中なら最後まで動かす。
        StepArea(run, _prepMenu.Visible ? InputFrame.Empty : ReadInput());
    }

    /// <summary>休憩マップかショップのメニューのキーが、今押されたか。毎ティック1回だけ呼ぶ。</summary>
    private bool ReadAreaMenuKey()
    {
        var held = Input.IsActionPressed(RestMenuAction) || Input.IsActionJustPressed(RestMenuAction);
        var pressed = held && !_restMenuKeyHeld;
        _restMenuKeyHeld = held;
        return pressed;
    }

    /// <summary>ランの時間を止めたまま、休憩マップかショップのファイターだけを1ティック動かす。</summary>
    private void StepArea(RunSnapshot run, InputFrame input)
    {
        Span<InputFrame> inputs = stackalloc InputFrame[RunRules.FighterCount];
        inputs.Clear();
        inputs[RunRules.Player] = input;
        ApplyDebugSettings(ref run.World);
        CombatWorld.Step(run.Fighters, inputs, _specs, _restMap, _events, ref run.World, run.Projectiles);
        LoadRun(run);
        PlayEvents();
        UpdateBgm();
    }

    private string GetRestMenuKeyLabel() => _keyBindings.GetLabel(RestMenuAction);

    private void OpenRestMenu()
    {
        if (_run is { } run && IsResting && !_isChangingFloor && !_restMenu.Visible && !_prepMenu.Visible)
        {
            _restBar.Close();
            if (_inPrepCamp)
            {
                OpenPrepMenu();
                return;
            }

            _restMenu.Open(run.Run, run.Fighters[RunRules.Player], _specs[RunRules.Player]);
        }
    }

    private void OnRestMenuClosed()
    {
        if (_run is not { } run || !IsResting)
        {
            return;
        }

        // メニューを操作したキーを押し続けていても、ジャンプや攻撃が暴発しないようにする。
        run.Fighters[RunRules.Player].PrevButtons = ReadInput().Buttons;
        OpenRestBar(run);
    }

    /// <summary>スキル配置が変わったとき、開いているメニューの中身を作り直す。</summary>
    private void RefreshRestMenu(RunSnapshot run)
    {
        if (_prepMenu.Visible)
        {
            _prepMenu.Refresh();
        }

        if (_restMenu.Visible)
        {
            _restMenu.Open(run.Run, run.Fighters[RunRules.Player], _specs[RunRules.Player]);
        }
    }

    /// <summary>休憩マップの行動を1つ使い、性能とHUDへその場で反映する。</summary>
    private void UseRestAction(Func<RunSnapshot, bool> use, string message)
    {
        if (_run is not { } run || !IsResting || _isChangingFloor || !use(run))
        {
            return;
        }

        ApplyRunSpecs(run);
        LoadRun(run);
        HoldFrame();
        ref readonly var player = ref run.Fighters[RunRules.Player];
        var color = NodeLook.Get(NodeKind.Rest).Color;
        BattleHud.Flash(color);
        _shockwaves.SpawnBuffRing(Stage, player.S, player.Y, player.DepthLane, color, 2.4f);
        _particles.SpawnBurst(Stage, player.S, player.Y + 0.9f, player.DepthLane, color, count: 70, speed: 3.2f, size: 0.08f, life: 0.8f, rise: 0.8f);
        _restMenu.Open(run.Run, player, _specs[RunRules.Player], message);
    }

    /// <summary>デバッグ用。今のチャプターの地図にある、指定した種類の特殊ノードへ移る。地図になければ X-2 をその種類として開く。</summary>
    private void JumpToSpecialNode(NodeKind node)
    {
        if (_run is not { Run.IsFinished: false } run)
        {
            return;
        }

        ChangeFloor(run, () =>
        {
            var (stage, lane) = FindSpecialNode(run.Run, node);
            if (!RunSim.DebugJumpToStage(_runRules, run, run.Run.Chapter, stage))
            {
                return false;
            }

            ref var state = ref run.Run;
            state.Node = node;
            state.NodeLane = (byte)lane;
            state.SetVisitedLane(state.Floor, lane);
            state.Phase = RunPhase.Intermission;
            state.SubPhase = RunSubPhase.SpecialNode;
            state.PhaseTicks = 0;
            state.EnemiesAlive = 0;
            state.RestActionUsed = false;
            state.EnterShop();
            return true;
        });
    }

    private static (int Stage, int Lane) FindSpecialNode(in RunState run, NodeKind node)
    {
        Span<NodeKind> nodes = stackalloc NodeKind[WorldMapGraph.MaxLanes];
        for (var stage = 2; stage < RunRules.StagesPerChapter; stage++)
        {
            var count = WorldMapGraph.GetStageNodes(run.Seed, run.Chapter, stage, isAreaBoss: false, nodes);
            if (nodes[..count].IndexOf(node) is var lane and >= 0)
            {
                return (stage, lane);
            }
        }

        return (2, 0);
    }
}
