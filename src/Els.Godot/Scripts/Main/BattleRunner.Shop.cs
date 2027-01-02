using Els.Game.Flow;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>ランのショップ。休憩マップと同じく、ランの時間を止めたまま広場を自由に動け、店員から買った商品だけをランへ伝える。</summary>
public partial class BattleRunner
{
    private ShopArea3D _shopArea = null!;
    private ShopAreaBar _shopBar = null!;
    private ShopMenuOverlay _shopMenu = null!;

    /// <summary>ショップに滞在していて、自由に動けるか。次の行き先を選ぶ間や、フロアを移る途中は含まない。</summary>
    private bool IsShopping => _shopArea.Visible && _run is { Run.IsInShop: true } run && run.Run.Floor == _shownFloor;

    /// <summary>休憩マップかショップで、自由に動けるか。</summary>
    private bool IsInFreeArea => IsResting || IsShopping;

    private void AddShopArea()
    {
        _shopArea = new ShopArea3D { Name = "ShopArea", Visible = false };
        Stage.AddChild(_shopArea);
    }

    private void AddShopOverlays()
    {
        _shopBar = new ShopAreaBar { Name = "ShopAreaBar", IsBlocked = () => IsMenuOpen };
        AddChild(_shopBar);
        _shopBar.MenuRequested += OpenShopMenu;
        _shopBar.DepartRequested += CompleteSpecialNode;
        _shopMenu = new ShopMenuOverlay { Name = "ShopMenuOverlay", IsBlocked = () => IsMenuOpen };
        AddChild(_shopMenu);
        _shopMenu.ItemChosen += BuyShopItem;
        _shopMenu.DepartRequested += CompleteSpecialNode;
        _shopMenu.Closed += OnShopMenuClosed;
    }

    private void CloseShopOverlays()
    {
        _shopMenu.Close();
        _shopBar.Close();
    }

    /// <summary>ショップの広場を組み立て、プレイヤーを入口に立たせる。<see cref="ShowFloor"/> から、性能を反映する前に呼ぶ。</summary>
    private void EnterShopArea(RunSnapshot run)
    {
        Stage.ApplyProceduralStage(
            run.Run.Seed, run.Run.Floor, [], chapter: run.Run.Chapter, node: NodeKind.Shop, activeRange: (RestCamp3D.MinS, RestCamp3D.MaxS));
        _restMap = RestCamp3D.CreateMap(Stage.Map);
        _shopArea.Build(Stage, ShopCatalog.GetTimeOfDay(run.Run.Chapter));
        CameraRig.FocusRange = (RestCamp3D.MinS + RestFocusMargin, RestCamp3D.MaxS - RestFocusMargin);

        // 動かせるのはプレイヤーだけ。技の通し番号は、前の戦闘の当たりと取り違えないよう引き継ぐ。
        for (var i = RunRules.FirstMinion; i < RunRules.FighterCount; i++)
        {
            run.Fighters[i] = FighterState.CreateVanished(_restMap, _restMap.MaxS) with { AttackInstanceId = run.Fighters[i].AttackInstanceId };
        }

        ref var player = ref run.Fighters[RunRules.Player];
        player.S = player.SpawnS = RestCamp3D.PlayerS;
        player.Y = player.SpawnY = _restMap.GetGroundY(RestCamp3D.PlayerS);
        player.DepthLane = 0;
    }

    private void LeaveShopArea()
    {
        _shopArea.Clear();
        CameraRig.FocusRange = null;
    }

    private void OpenShopBar(RunSnapshot run)
    {
        _restMenuKeyHeld = true;
        _shopBar.Open(run.Run);
    }

    /// <summary>ショップを1ティック進める。ランの経過時間も戦績も変えない。</summary>
    private void StepShopArea(RunSnapshot run)
    {
        HoldFrame();
        ref var player = ref run.Fighters[RunRules.Player];
        var nearKeeper = player.Grounded && ShopArea3D.IsNearKeeper(player.S);
        _shopArea.PromptKey = GetRestMenuKeyLabel();
        _shopArea.PromptVisible = nearKeeper && !_shopMenu.Visible;
        var pressed = ReadAreaMenuKey();
        if (_shopMenu.Visible)
        {
            return;
        }

        if (pressed && nearKeeper && player.ActiveMove == MoveId.None)
        {
            OpenShopMenu();
            return;
        }

        StepArea(run, ReadInput());
    }

    private void OpenShopMenu()
    {
        if (_run is { } run && IsShopping && !_isChangingFloor && !_shopMenu.Visible)
        {
            _shopBar.Close();
            ShowShopMenu(run);
        }
    }

    private void ShowShopMenu(RunSnapshot run, string? message = null) => _shopMenu.Open(
        run.Run, run.Fighters[RunRules.Player], _specs[RunRules.Player], ShopCatalog.GetStock(run.Run, _runRules), message);

    private void OnShopMenuClosed()
    {
        if (_run is not { } run || !IsShopping)
        {
            return;
        }

        // メニューを操作したキーを押し続けていても、ジャンプや攻撃が暴発しないようにする。
        run.Fighters[RunRules.Player].PrevButtons = ReadInput().Buttons;
        OpenShopBar(run);
    }

    /// <summary>スキル配置が変わったとき、開いているメニューの中身を作り直す。</summary>
    private void RefreshShopMenu(RunSnapshot run)
    {
        if (_shopMenu.Visible)
        {
            ShowShopMenu(run);
        }
    }

    /// <summary>商品をコインで買い、性能とHUDへその場で反映する。</summary>
    private void BuyShopItem(ShopItemDef item)
    {
        if (_run is not { } run || !IsShopping || _isChangingFloor || !RunSim.TryBuyShopItem(_runRules, run, item.Slot))
        {
            return;
        }

        ApplyRunSpecs(run);
        BattleHud.ShowBuild(run.Run.Cards);
        LoadRun(run);
        HoldFrame();
        ref readonly var player = ref run.Fighters[RunRules.Player];
        var (message, color) = item.Kind switch
        {
            ShopItemKind.UpgradeCard when UpgradeCatalog.Get(item.CardId) is var card => ($"「{card.DisplayName}」を購入しました", ViewParts.GetRarityColor(card.Rarity)),
            ShopItemKind.SkillUpgrade => ($"スキル{item.SkillSlot + 1}「{GetSkillName(item.SkillSlot)}」を Lv{run.Run.GetSkillLevel(item.SkillSlot)} に強化しました", ShopMenuOverlay.SkillColor),
            ShopItemKind.SkillUnlock => (DescribeLearnedSkill(run.Run, item), ShopMenuOverlay.UnlockColor),
            _ => ("HP・MPを全回復しました", ShopMenuOverlay.HealColor),
        };
        BattleHud.Flash(color);
        _shockwaves.SpawnBuffRing(Stage, player.S, player.Y, player.DepthLane, color, 2.4f);
        _particles.SpawnBurst(Stage, player.S, player.Y + 0.9f, player.DepthLane, color, count: 70, speed: 3.2f, size: 0.08f, life: 0.8f, rise: 0.8f);
        ShowShopMenu(run, message);
    }

    private string DescribeLearnedSkill(in RunState run, ShopItemDef item)
    {
        var spec = _specs[RunRules.Player];
        var name = spec.Moves[spec.Skills.Pool[item.SkillIndex].MoveId].Name;
        return run.SkillSlots.IndexOf(item.SkillIndex) is var slot and >= 0
            ? $"「{name}」を習得し、スキル枠{slot + 1}に装備しました"
            : $"「{name}」を習得しました。Tab キーで装備できます";
    }
}
