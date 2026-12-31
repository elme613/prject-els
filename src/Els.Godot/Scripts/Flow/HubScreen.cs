using System;
using Els.Game.Character;
using Els.Game.Data;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// 拠点・出撃準備画面。左で自キャラを回して眺め、右の4つのタブで出撃・武器・着せ替え・成長を選ぶ。
/// 変えた内容はその場で背景のキャラに反映し、すぐ保存する。
/// </summary>
public partial class HubScreen : CanvasLayer
{
    /// <summary>右のパネルの幅。キャラの映る左側を空けておく。</summary>
    private const float PanelWidth = 640f;
    private const float Margin = 18f;

    /// <summary>ドラッグ1ピクセルで回す角度と、回転ボタン1回で回す角度。</summary>
    private const float DragDegrees = 0.45f;
    private const float ButtonDegrees = 45f;

    /// <summary>背負った武器とスキンが見えるよう、武器を選ぶ間はキャラの背中を斜めに見せる。</summary>
    private const float WeaponViewDegrees = 138f;
    private const float FrontViewDegrees = -16f;

    private static readonly string[] TabNames = ["出撃", "職業", "着せ替え", "成長"];
    private static readonly (string Name, string Note)[] Floors = [("X-1", "雑魚戦"), ("X-2", "ルート分岐"), ("X-3", "精鋭ボス"), ("X-4", "大型ボス"), ("突破", "🃏 カード選択")];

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
    private readonly SkillLoadouts _loadouts = new();
    private Label _wallet = null!;
    private VBoxContainer _sortieInfo = null!;
    private VBoxContainer _skillList = null!;
    private VBoxContainer _rareList = null!;
    private VBoxContainer _growth = null!;
    private CharacterCustomizerHud _customizer = null!;

    public required SaveManager Save { get; init; }
    public required Showcase3D Showcase { get; init; }

    public event Action? RunRequested;
    public event Action? TrainingRequested;
    public event Action? OnlineRequested;
    public event Action? OptionsRequested;
    public event Action? TitleRequested;

    public override void _Ready()
    {
        _loadouts.Load();
        AddTurntable();
        AddHeader();
        AddPanel();
        BuildSortiePage(_pages[0]);
        BuildWeaponPage(_pages[1]);
        BuildCostumePage(_pages[2]);
        BuildGrowthPage(_pages[3]);
        SelectTab(0);
        Refresh();
    }

    /// <summary>セーブデータの今の内容を、すべてのタブへ反映する。オプションから見た目を変えたときにも呼ぶ。</summary>
    public void Refresh()
    {
        _wallet.Text = $"Lv {Save.Meta.Level}　　◆ {Save.Meta.Shards}";
        RefreshSortie();
        RefreshWeapon();
        RefreshCostume();
        RefreshGrowth();
    }

    // --- 左側 ---
    /// <summary>キャラの映る範囲をドラッグで回せるようにし、下に回転ボタンを置く。</summary>
    private void AddTurntable()
    {
        var area = new Control { Name = "Turntable", MouseDefaultCursorShape = Control.CursorShape.Drag };
        AddChild(area);
        area.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        area.OffsetRight = -PanelWidth - Margin;
        area.GuiInput += input =>
        {
            if (input is InputEventMouseMotion motion && (motion.ButtonMask & MouseButtonMask.Left) != 0)
            {
                Showcase.Turn(motion.Relative.X * DragDegrees);
            }
        };

        var controls = new VBoxContainer { Name = "TurnButtons", Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        area.AddChild(controls);
        controls.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        (controls.OffsetTop, controls.OffsetBottom) = (-128f, -Margin);
        controls.AddThemeConstantOverride("separation", 10);
        var turn = MenuUi.AddRow(controls, 10);
        turn.Alignment = BoxContainer.AlignmentMode.Center;
        turn.MouseFilter = Control.MouseFilterEnum.Ignore;
        var accent = new Color("5b7fa8");
        MenuUi.AddButton(turn, "⟲", 22, new Vector2(56f, 40f), accent, () => Showcase.Turn(-ButtonDegrees));
        MenuUi.AddButton(turn, "正面", 15, new Vector2(72f, 40f), accent, () => Showcase.Face(FrontViewDegrees));
        MenuUi.AddButton(turn, "⟳", 22, new Vector2(56f, 40f), accent, () => Showcase.Turn(ButtonDegrees));
        var menu = MenuUi.AddRow(controls, 10);
        menu.Alignment = BoxContainer.AlignmentMode.Center;
        menu.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddButton(menu, "タイトルへ", 15, new Vector2(130f, 38f), new Color("5f6b80"), () => TitleRequested?.Invoke());
        MenuUi.AddButton(menu, "オプション (ESC)", 15, new Vector2(160f, 38f), new Color("5f6b80"), () => OptionsRequested?.Invoke());
    }

    private void AddHeader()
    {
        var header = new VBoxContainer { Name = "Header", Position = new Vector2(28f, 20f), MouseFilter = Control.MouseFilterEnum.Ignore };
        header.AddThemeConstantOverride("separation", 0);
        AddChild(header);
        MenuUi.AddLabel(header, "拠点", 34, Colors.White, 10);
        _wallet = MenuUi.AddLabel(header, "", 20, MenuUi.Gold, 8);
    }

    // --- 右側のパネル ---
    private void AddPanel()
    {
        var panel = new PanelContainer { Name = "Panel" };
        panel.AddThemeStyleboxOverride("panel", MenuUi.CreateStyle(new Color(0.05f, 0.07f, 0.12f, 0.93f), new Color(0.45f, 0.62f, 0.85f, 0.7f), 2, 14, 16f));
        AddChild(panel);
        panel.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        (panel.OffsetLeft, panel.OffsetRight, panel.OffsetTop, panel.OffsetBottom) = (-PanelWidth - Margin, -Margin, Margin, -Margin);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 14);
        panel.AddChild(rows);

        var tabs = MenuUi.AddRow(rows, 8);
        for (var i = 0; i < TabNames.Length; i++)
        {
            var index = i;
            _tabButtons[i] = MenuUi.AddToggle(tabs, TabNames[i], 18, new Vector2(0f, 46f), () => SelectTab(index));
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
    }

    internal void SelectTab(int index)
    {
        for (var i = 0; i < _tabButtons.Length; i++)
        {
            _tabButtons[i].SetPressedNoSignal(i == index);
            _scrolls[i].Visible = i == index;
        }

        Showcase.Face(index == 1 ? WeaponViewDegrees : FrontViewDegrees);
    }

    // --- 出撃 ---
    private void BuildSortiePage(VBoxContainer page)
    {
        AddWorldList(page);
        MenuUi.AddParagraph(page, "1-1 から 8-4 まで進み、最奥のエリアボスに挑むローグライト。各チャプターの大型ボスを倒すと、強化カードを3枚から1枚選べる。倒れても、経験値と遺跡シャードは持ち帰れる。", 15, new Color("dfe7f2"));
        var steps = new VBoxContainer();
        steps.AddThemeConstantOverride("separation", 6);
        page.AddChild(steps);
        var route = MenuUi.AddRow(steps, 4);
        for (var i = 0; i < Floors.Length; i++)
        {
            if (i > 0)
            {
                MenuUi.AddLabel(route, "›", 20, MenuUi.Hint);
            }

            var color = (i + 1) switch
            {
                RunRules.EliteStage => new Color("ffb35a"),
                RunRules.StagesPerChapter => new Color("ff7a6a"),
                > RunRules.StagesPerChapter => new Color("c79bff"),
                _ => new Color("7fc6a0"),
            };
            AddStepChip(route, $"{Floors[i].Name}\n{Floors[i].Note}", color);
        }

        // 8チャプターくり返した後だけ、エリアボスへ続く。
        var last = MenuUi.AddRow(steps, 4);
        AddStepChip(last, $"1〜{RunRules.ChapterCount} 章をくり返す", new Color("7f9cc6"));
        MenuUi.AddLabel(last, "›", 20, MenuUi.Hint);
        AddStepChip(last, $"{RunRules.ChapterCount}-{RunRules.StagesPerChapter} 突破後 : エリアボス", new Color("ff5a7a"));

        _sortieInfo = MenuUi.AddCard(page, 8);
        page.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        MenuUi.AddButton(page, "ランへ出撃！", 30, new Vector2(0f, 78f), new Color("f08a24"), () => RunRequested?.Invoke());
        var others = MenuUi.AddRow(page, 12);
        MenuUi.AddButton(others, "練習場", 17, new Vector2(0f, 46f), new Color("4f9a78"), () => TrainingRequested?.Invoke()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddButton(others, "マルチプレイ（協力 / 対戦）", 17, new Vector2(0f, 46f), new Color("7a6bc9"), () => OnlineRequested?.Invoke()).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
    }

    /// <summary>出撃先のワールドの一覧。2つ目以降はまだ選べない。</summary>
    private static void AddWorldList(VBoxContainer page)
    {
        var list = new VBoxContainer { Name = "Worlds" };
        list.AddThemeConstantOverride("separation", 6);
        page.AddChild(list);
        var world = WorldCatalog.Get(WorldId.AncientRuins);
        var first = MenuUi.AddToggle(
            list, $"WORLD 1 : {world.DisplayName}（1-1〜{RunRules.ChapterCount}-{RunRules.StagesPerChapter}＋エリアボス）", 19, new Vector2(0f, 50f), () => { });
        first.SetPressedNoSignal(true);

        // 選べるワールドは1つだけなので、押しても選択は外れない。
        first.Toggled += _ => first.SetPressedNoSignal(true);
        var locked = MenuUi.AddRow(list, 8);
        for (var number = 2; number <= 3; number++)
        {
            var button = MenuUi.AddButton(locked, $"🔒 WORLD {number} : ？？？　Coming Soon", 14, new Vector2(0f, 36f), new Color("5f6b80"), () => { });
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            button.Disabled = true;
        }
    }

    private static void AddStepChip(Control parent, string text, Color color)
    {
        var chip = MenuUi.AddLabel(parent, text, 13, color.Lightened(0.4f));
        chip.HorizontalAlignment = HorizontalAlignment.Center;
        chip.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        chip.AddThemeStyleboxOverride("normal", MenuUi.CreateStyle(color.Darkened(0.7f) with { A = 0.8f }, color with { A = 0.7f }, 1, 8, 5f));
    }

    private void RefreshSortie()
    {
        MenuUi.Clear(_sortieInfo);
        var meta = Save.Meta;
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 8);
        _sortieInfo.AddChild(grid);
        foreach (var (name, value) in (ReadOnlySpan<(string, string)>)
        [
            ("レベル", $"Lv {meta.Level}"),
            ("遺跡シャード", $"◆ {meta.Shards}"),
            ("クリア / 出撃", $"{meta.ClearCount} / {meta.TotalRuns} 回"),
            ("最速クリア", meta.BestClearTicks > 0 ? DungeonHud.FormatTime(meta.BestClearTicks) : "—"),
            ("最大コンボ", meta.BestCombo > 0 ? $"{meta.BestCombo} HIT" : "—"),
            ("最高到達", meta.BestFloor > 0 ? meta.BestFloor >= RunRules.FloorCount ? "AREA BOSS" : $"STAGE {RunRules.GetFloorLabel(meta.BestFloor)}" : "—"),
        ])
        {
            var label = MenuUi.AddLabel(grid, name, 15, MenuUi.Hint);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            MenuUi.AddLabel(grid, value, 18).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }

        _sortieInfo.AddChild(new HSeparator());
        MenuUi.AddLabel(_sortieInfo, $"職業 : {ViewParts.GetWeaponName(Save.Weapon)}", 17, MenuUi.Sky);
    }

    // --- 武器 ---
    private void BuildWeaponPage(VBoxContainer page)
    {
        var row = MenuUi.AddRow(page, 10);
        foreach (var weapon in Enum.GetValues<WeaponKind>())
        {
            _weaponButtons[(int)weapon] = MenuUi.AddToggle(row, ViewParts.GetWeaponName(weapon), 24, new Vector2(0f, 62f), () =>
            {
                Save.Weapon = weapon;
                Save.Save();
                Showcase.SetWeapon(weapon);
                RefreshWeapon();
                RefreshSortie();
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
        MenuUi.AddParagraph(_skillList, Save.Weapon switch
        {
            WeaponKind.Bow => "弓で離れて戦う遠距離職。空中でも素早く撃て、貫通する矢で敵をまとめて射抜く。",
            WeaponKind.Staff => "杖でMPを溜めて大火力を放つ魔法職。瞬間移動で間合いを自在に操る。",
            _ => "大剣で広い範囲を薙ぎ払う近接職。重い一撃とスーパーアーマーで正面から押し切る。",
        }, 15, new Color("dfe7f2"));
        var skills = _loadouts.TableFor(Save.Weapon);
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

        MenuUi.AddLabel(_skillList, "スキルの配置は、練習場やランの中で Tab キーから変えられます。", 13, MenuUi.Hint);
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
        Wear(CosmeticUnlocks.Equip(Save.Appearance, id));
        Refresh();
    }

    private void Wear(ChibiAppearance look)
    {
        Save.Appearance = look;
        Save.Save();
        Showcase.SetAppearance(look);

        // 押されたボタン自身を作り直すので、その処理が終わってから行う。
        Callable.From(RefreshCostume).CallDeferred();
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
        foreach (var (kind, name, effect) in Upgrades)
        {
            var level = meta.Upgrades[kind];
            var max = MetaUpgrades.GetMaxLevel(kind);
            var row = MenuUi.AddRow(MenuUi.AddCard(_growth), 12);
            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            texts.AddThemeConstantOverride("separation", 2);
            row.AddChild(texts);
            var title = MenuUi.AddRow(texts, 14);
            MenuUi.AddLabel(title, name, 18);
            MenuUi.AddLabel(title, $"{new string('●', level)}{new string('○', max - level)}", 16, MenuUi.Gold);
            MenuUi.AddLabel(texts, level < max ? $"Lv {level}　{effect(level)}  →  {effect(level + 1)}" : $"Lv {level}　{effect(level)}（最大）", 15, MenuUi.Hint);
            var cost = MetaRules.GetUpgradeCost(kind, level);
            MenuUi.AddButton(row, cost is null ? "最大レベル" : $"強化 ({cost} シャード)", 16, new Vector2(200f, 46f), new Color("35a3a8"), () => BuyUpgrade(kind)).Disabled =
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
        Callable.From(Refresh).CallDeferred();
    }
}
