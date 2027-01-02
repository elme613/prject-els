using System;
using System.Linq;
using Els.Game.Character;
using Els.Game.Data;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// 準備エリアの焚き火メニュー。左に背後の自キャラを見せたまま、右の3つのタブで職業・着せ替え・成長を選ぶ。
/// 成長と解放はここでセーブデータへ書き、職業と見た目は受け取った側がその場でキャラへ反映して保存する。
/// </summary>
public partial class PrepCampOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int MenuLayer = 30;

    /// <summary>右のパネルの幅。キャラの映る左側を空けておく。</summary>
    private const float PanelWidth = 640f;
    private const float Margin = 18f;
    private const float FadeSeconds = 0.18f;

    /// <summary>ドラッグ1ピクセルで回す角度。</summary>
    private const float DragDegrees = 0.45f;

    /// <summary>手に持った武器とスキンが見えるよう、職業を選ぶ間はキャラの背中を斜めに見せる。</summary>
    private const float WeaponViewDegrees = 138f;
    private const float FrontViewDegrees = -16f;

    private static readonly Color FireColor = new("e0904a");
    private static readonly string[] TabNames = ["職業", "着せ替え", "成長"];

    private static readonly (MetaUpgradeKind Kind, string Name, Func<int, string> Effect)[] Upgrades =
    [
        (MetaUpgradeKind.Hp, "最大HP", level => $"+{level * BuildModifiers.MetaHpPerLevel}"),
        (MetaUpgradeKind.Attack, "攻撃力", level => $"+{level * BuildModifiers.MetaDamagePerLevel * 100f:0}%"),
        (MetaUpgradeKind.Mp, "初期MP", level => $"+{level * BuildModifiers.MetaStartingMpPerLevel:0}"),
        (MetaUpgradeKind.Reroll, "カード引き直し", level => $"{RunRules.BaseRerolls + level}回"),
    ];

    private readonly Button[] _tabButtons = new Button[TabNames.Length];
    private readonly VBoxContainer[] _pages = new VBoxContainer[TabNames.Length];
    private readonly ScrollContainer[] _scrolls = new ScrollContainer[TabNames.Length];
    private readonly Button[] _weaponButtons = new Button[Enum.GetValues<WeaponKind>().Length];
    private PanelContainer _panel = null!;
    private GridContainer _record = null!;
    private VBoxContainer _skillList = null!;
    private VBoxContainer _rareList = null!;
    private VBoxContainer _growth = null!;
    private CharacterCustomizerHud _customizer = null!;
    private float _age;

    public required SaveManager Save { get; init; }
    public required SkillLoadouts Loadouts { get; init; }

    /// <summary>キャラを正面から何度回して見せるか。タブに合わせて変わり、ドラッグでも回せる。</summary>
    public float ViewDegrees { get; private set; } = FrontViewDegrees;

    public event Action<WeaponKind>? WeaponSelected;
    public event Action<ChibiAppearance>? AppearanceChanged;

    /// <summary>シャードを使って、恒久強化かレアパーツの解放を行った。</summary>
    public event Action? MetaChanged;

    /// <summary>「1-1 へ出撃！」が押された。</summary>
    public event Action? DepartRequested;

    /// <summary>プレイヤーがメニューを閉じた。<see cref="Close"/> では起きない。</summary>
    public event Action? Closed;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = MenuLayer;
        Visible = false;
        AddTurntable();
        AddPanel();
        BuildWeaponPage(_pages[0]);
        BuildCostumePage(_pages[1]);
        BuildGrowthPage(_pages[2]);
        SelectTab(0);
    }

    public void Open()
    {
        _age = 0f;
        _panel.Modulate = Colors.White with { A = 0f };
        Visible = true;
        Refresh();
    }

    public void Close() => Visible = false;

    /// <summary>セーブデータの今の内容を、すべてのタブへ反映する。</summary>
    public void Refresh()
    {
        RefreshRecord();
        RefreshWeapon();
        RefreshCostume();
        RefreshGrowth();
    }

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            _panel.Modulate = Colors.White with { A = Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f)) };
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Echo: false } key || IsBlocked?.Invoke() == true)
        {
            return;
        }

        var tab = key.PhysicalKeycode switch
        {
            Key.Key1 or Key.Kp1 => 0,
            Key.Key2 or Key.Kp2 => 1,
            Key.Key3 or Key.Kp3 => 2,
            _ => -1,
        };
        if (key.PhysicalKeycode == Key.Escape)
        {
            // オプションが同じキーで開かないよう、ここで受け取りきる。
            GetViewport().SetInputAsHandled();
            Dismiss();
        }
        else if (tab >= 0)
        {
            GetViewport().SetInputAsHandled();
            SelectTab(tab);
        }
    }

    private void Dismiss()
    {
        Visible = false;
        Closed?.Invoke();
    }

    /// <summary>押されたボタン自身を作り直すことがあるので、その処理が終わってから反映する。</summary>
    private void RefreshLater() => Callable.From(Refresh).CallDeferred();

    // --- 枠 ---
    /// <summary>キャラの映る範囲をドラッグで回せるようにする。奥のHUDへマウス操作が抜けるのも防ぐ。</summary>
    private void AddTurntable()
    {
        var area = new Control { Name = "Turntable", MouseDefaultCursorShape = Control.CursorShape.Drag };
        AddChild(area);
        area.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        area.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && (motion.ButtonMask & MouseButtonMask.Left) != 0)
            {
                ViewDegrees += motion.Relative.X * DragDegrees;
            }
        };
        var hint = MenuUi.AddLabel(area, "ドラッグでキャラを回転", 14, MenuUi.Hint, 5);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        (hint.OffsetRight, hint.OffsetTop, hint.OffsetBottom) = (-PanelWidth - Margin, -44f, -Margin);
    }

    private void AddPanel()
    {
        _panel = new PanelContainer { Name = "Panel" };
        var style = MenuUi.CreateStyle(new Color(0.045f, 0.06f, 0.115f, 0.95f), FireColor, 2, 14, 16f);
        style.ShadowColor = new Color(1f, 0.5f, 0.15f, 0.2f);
        style.ShadowSize = 14;
        _panel.AddThemeStyleboxOverride("panel", style);
        AddChild(_panel);
        _panel.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        (_panel.OffsetLeft, _panel.OffsetRight, _panel.OffsetTop, _panel.OffsetBottom) = (-PanelWidth - Margin, -Margin, Margin, -Margin);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        _panel.AddChild(rows);

        MenuUi.AddLabel(rows, "焚き火メニュー", 26, MenuUi.Gold, 6).HorizontalAlignment = HorizontalAlignment.Center;
        _record = new GridContainer { Columns = 6 };
        _record.AddThemeConstantOverride("h_separation", 10);
        _record.AddThemeConstantOverride("v_separation", 4);
        MenuUi.AddCard(rows).AddChild(_record);

        var tabs = MenuUi.AddRow(rows, 8);
        for (var i = 0; i < TabNames.Length; i++)
        {
            var index = i;
            _tabButtons[i] = MenuUi.AddToggle(tabs, $"[{i + 1}] {TabNames[i]}", 18, new Vector2(0f, 44f), () => SelectTab(index));
            var scroll = new ScrollContainer
            {
                Name = $"Page{i}", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            rows.AddChild(scroll);
            _scrolls[i] = scroll;

            // スクロールバーが中身に重ならないよう、右に余白を取る。
            var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            margin.AddThemeConstantOverride("margin_right", 12);
            scroll.AddChild(margin);
            _pages[i] = new VBoxContainer();
            _pages[i].AddThemeConstantOverride("separation", 12);
            margin.AddChild(_pages[i]);
        }

        var foot = MenuUi.AddRow(rows, 12);
        MenuUi.AddButton(foot, "閉じて試し撃ち [ESC]", 18, new Vector2(0f, 52f), new Color("5b8fc9"), () => Operate(Dismiss)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddButton(foot, "1-1 へ出撃！", 22, new Vector2(0f, 52f), new Color("f08a24"), () => Operate(() => DepartRequested?.Invoke())).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
    }

    private void Operate(Action action)
    {
        if (Visible && IsBlocked?.Invoke() != true)
        {
            action();
        }
    }

    internal void SelectTab(int index)
    {
        for (var i = 0; i < _tabButtons.Length; i++)
        {
            _tabButtons[i].SetPressedNoSignal(i == index);
            _scrolls[i].Visible = i == index;
        }

        ViewDegrees = index == 0 ? WeaponViewDegrees : FrontViewDegrees;
    }

    /// <summary>上に出す、今のレベル・シャードと、これまでの戦績。</summary>
    private void RefreshRecord()
    {
        MenuUi.Clear(_record);
        var meta = Save.Meta;
        foreach (var (name, value) in (ReadOnlySpan<(string, string)>)
        [
            ("レベル", $"Lv {meta.Level}"),
            ("シャード", $"◆ {meta.Shards}"),
            ("クリア / 出撃", $"{meta.ClearCount} / {meta.TotalRuns} 回"),
            ("最高到達", meta.BestFloor > 0 ? meta.BestFloor >= RunRules.FloorCount ? "AREA BOSS" : RunRules.GetFloorLabel(meta.BestFloor) : "—"),
            ("最大コンボ", meta.BestCombo > 0 ? $"{meta.BestCombo} HIT" : "—"),
            ("最速クリア", meta.BestClearTicks > 0 ? DungeonHud.FormatTime(meta.BestClearTicks) : "—"),
        ])
        {
            MenuUi.AddLabel(_record, name, 14, MenuUi.Hint);
            MenuUi.AddLabel(_record, value, 16, MenuUi.Gold).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
    }

    // --- 職業 ---
    private void BuildWeaponPage(VBoxContainer page)
    {
        var row = MenuUi.AddRow(page, 10);
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            _weaponButtons[(int)weapon] = MenuUi.AddToggle(row, ViewParts.GetWeaponName(weapon), 24, new Vector2(0f, 62f), () =>
            {
                WeaponSelected?.Invoke(weapon);
                RefreshLater();
            });
        }

        _skillList = new VBoxContainer();
        _skillList.AddThemeConstantOverride("separation", 9);
        page.AddChild(_skillList);
    }

    private void RefreshWeapon()
    {
        for (var i = 0; i < _weaponButtons.Length; i++)
        {
            _weaponButtons[i].SetPressedNoSignal(i == (int)Save.Weapon);
        }

        MenuUi.Clear(_skillList);
        MenuUi.AddParagraph(_skillList, ViewParts.DescribeWeapon(Save.Weapon), 15, new Color("dfe7f2"));
        var skills = Loadouts.TableFor(Save.Weapon);
        var starters = RunRules.GetStartingSkills(FighterSpec.ForWeapon(Save.Weapon));
        if (starters.HasEmptySlot)
        {
            var names = Enumerable.Range(0, SkillTable.SlotCount).Where(slot => starters[slot] != RunSkillSlots.Empty)
                .Select(slot => $"「{MoveTable.Default[skills.Pool[starters[slot]].MoveId].Name}」");
            MenuUi.AddParagraph(_skillList, $"出撃時に使えるのは{string.Concat(names)}だけです。残りのスキルは、ランの突破報酬やショップで習得します。", 14, MenuUi.Gold);
        }

        for (var i = 0; i < SkillTable.SlotCount; i++)
        {
            if (skills[i] is not { } skill)
            {
                continue;
            }

            var row = MenuUi.AddRow(MenuUi.AddCard(_skillList), 14);
            row.AddChild(new SkillIconView
            {
                Icon = SkillIcons.GetIcon(skill.MoveId), FallbackText = skill.DisplayName, Accent = SkillIcons.FrameColor(skill),
                CustomMinimumSize = new Vector2(66f, 66f), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            texts.AddThemeConstantOverride("separation", 2);
            row.AddChild(texts);
            var head = MenuUi.AddRow(texts);
            MenuUi.AddLabel(head, MoveTable.Default[skill.MoveId].Name, 17, SkillIcons.FrameColor(skill)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            MenuUi.AddLabel(head, $"MP {skill.MpCost:0}　CD {skill.CooldownTicks / (float)FighterSim.TicksPerSecond:0.#}秒", 14, MenuUi.Hint);
            MenuUi.AddParagraph(texts, skill.Description, 14, new Color("dfe7f2"));
        }

        MenuUi.AddLabel(_skillList, "スキルの配置は Tab キーから変えられます。閉じれば、そのまま奥のカカシで試し撃ちできます。", 13, MenuUi.Hint);
    }

    // --- 着せ替え ---
    private void BuildCostumePage(VBoxContainer page)
    {
        MenuUi.AddLabel(page, "レアパーツ・武器スキン", 18, MenuUi.Gold);
        _rareList = new VBoxContainer();
        _rareList.AddThemeConstantOverride("separation", 5);
        page.AddChild(_rareList);
        page.AddChild(new HSeparator());
        MenuUi.AddLabel(page, "コーディネート", 18, MenuUi.Sky);
        _customizer = new CharacterCustomizerHud { Name = "Customizer", ShowsWeapons = false };
        page.AddChild(_customizer);
        _customizer.AppearanceChanged += Wear;
    }

    private void RefreshCostume()
    {
        _customizer.SetUnlocks(Save.Unlocks);
        _customizer.Setup(Save.Appearance);
        MenuUi.Clear(_rareList);
        foreach (var unlock in UnlockCatalog.All)
        {
            var unlocked = Save.Unlocks.Contains(unlock.Id);
            var equipped = CosmeticUnlocks.IsEquipped(Save.Appearance, unlock.Id);
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", MenuUi.CreateStyle(
                new Color(0.13f, 0.17f, 0.26f, unlocked ? 0.8f : 0.45f), equipped ? MenuUi.Gold : new Color(0.45f, 0.62f, 0.85f, 0.25f), equipped ? 2 : 1, 8, 6f));
            _rareList.AddChild(panel);
            var row = MenuUi.AddRow(panel, 10);
            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            texts.AddThemeConstantOverride("separation", -2);
            row.AddChild(texts);
            MenuUi.AddLabel(texts, $"{(unlocked ? "★" : "🔒")} {unlock.DisplayName}（{RunResultOverlay.GetCategoryName(unlock.Category)}）", 16, unlocked ? Colors.White : new Color("c3cddb"));
            MenuUi.AddLabel(texts, unlocked ? "解放済み" : $"解放条件 : {unlock.Condition}", 13, unlocked ? MenuUi.Good : MenuUi.Hint);
            var size = new Vector2(210f, 38f);
            if (equipped)
            {
                MenuUi.AddButton(row, "装備中", 15, size, new Color("c9973a"), () => { }).Disabled = true;
            }
            else if (unlocked)
            {
                MenuUi.AddButton(row, "装備する", 15, size, new Color("4a90d9"), () => Wear(CosmeticUnlocks.Equip(Save.Appearance, unlock.Id)));
            }
            else
            {
                MenuUi.AddButton(row, $"シャードで解放 ◆{unlock.ShardCost}", 15, size, new Color("35a3a8"), () => BuyUnlock(unlock.Id)).Disabled = Save.Meta.Shards < unlock.ShardCost;
            }
        }
    }

    /// <summary>シャードを払って解放し、そのまま身に着ける。</summary>
    private void BuyUnlock(UnlockId id)
    {
        var meta = Save.Meta;
        if (!MetaRules.TryBuyUnlock(ref meta, id))
        {
            return;
        }

        Save.Meta = meta;
        MetaChanged?.Invoke();
        Wear(CosmeticUnlocks.Equip(Save.Appearance, id));
    }

    private void Wear(ChibiAppearance look)
    {
        AppearanceChanged?.Invoke(look);
        RefreshLater();
    }

    // --- 成長 ---
    private void BuildGrowthPage(VBoxContainer page)
    {
        _growth = new VBoxContainer();
        _growth.AddThemeConstantOverride("separation", 12);
        page.AddChild(_growth);
    }

    private void RefreshGrowth()
    {
        MenuUi.Clear(_growth);
        var meta = Save.Meta;
        var status = MenuUi.AddCard(_growth, 8);
        var head = MenuUi.AddRow(status);
        MenuUi.AddLabel(head, $"プレイヤーレベル  {meta.Level}", 22).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(head, $"◆ 遺跡シャード  {meta.Shards}", 20, new Color("9fe8ff"));
        var exp = new GaugeBar { FillColor = new Color("f0b429"), CustomMinimumSize = new Vector2(0f, 26f) };
        status.AddChild(exp);
        RunResultOverlay.ShowExp(exp, meta.Level, meta.Exp);

        MenuUi.AddLabel(_growth, "恒久強化", 18, MenuUi.Gold);

        // 4つともスクロールせずに見えるよう、2列に並べる。
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        _growth.AddChild(grid);
        foreach (var (kind, name, effect) in Upgrades)
        {
            var level = meta.Upgrades[kind];
            var max = MetaUpgrades.GetMaxLevel(kind);
            var card = MenuUi.AddCard(grid, 4);
            ((Control)card.GetParent()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var title = MenuUi.AddRow(card, 10);
            MenuUi.AddLabel(title, name, 18).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            MenuUi.AddLabel(title, $"{new string('●', level)}{new string('○', max - level)}", 16, MenuUi.Gold);
            MenuUi.AddLabel(card, level < max ? $"Lv {level}　{effect(level)}  →  {effect(level + 1)}" : $"Lv {level}　{effect(level)}（最大）", 15, MenuUi.Hint);
            var cost = MetaRules.GetUpgradeCost(kind, level);
            MenuUi.AddButton(card, cost is null ? "最大レベル" : $"強化 ({cost} シャード)", 16, new Vector2(0f, 38f), new Color("35a3a8"), () => BuyUpgrade(kind)).Disabled =
                cost is null || meta.Shards < cost;
        }

        MenuUi.AddParagraph(_growth, "遺跡シャードは、ランで倒した敵・到達したステージ・コンボに応じて手に入ります。", 13, MenuUi.Hint);
    }

    private void BuyUpgrade(MetaUpgradeKind kind)
    {
        var meta = Save.Meta;
        if (!MetaRules.TryBuyUpgrade(ref meta, kind))
        {
            return;
        }

        Save.Meta = meta;
        Save.Save();
        MetaChanged?.Invoke();
        RefreshLater();
    }
}
