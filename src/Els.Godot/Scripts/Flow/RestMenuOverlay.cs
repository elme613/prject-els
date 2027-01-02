using System;
using System.Collections.Generic;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>焚き火のメニュー。回復・転職・スキル強化から1つを選ばせ、結果はイベントで伝えるだけで、ランの状態は変えない。</summary>
public partial class RestMenuOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int MenuLayer = 30;

    /// <summary>連打中の誤操作を防ぐため、画面が替わってから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.25f;
    private const float FadeSeconds = 0.18f;

    private static readonly Vector2 ChoiceSize = new(284f, 268f);
    private static readonly Vector2 SkillSize = new(214f, 292f);

    /// <summary>転職のカード。職業の補正の下に、装備中のスキルの進化先を並べる。</summary>
    private static readonly Vector2 ClassSize = new(300f, 458f);
    private static readonly Color HealColor = new("5fce80");
    private static readonly Color ClassColor = new("5f9df0");
    private static readonly Color SkillColor = new("f0a040");

    private enum Page
    {
        Main,
        ClassChange,
        SkillUpgrade,
    }

    private CenterContainer _center = null!;
    private RunState _run;
    private FighterState _player;
    private FighterSpec _spec = FighterSpec.Default;
    private string? _message;
    private Page _page;
    private float _age;

    /// <summary>今のページで、数字キーから選べる操作。選べない枠は null。</summary>
    private readonly List<Action?> _choices = [];

    public event Action? HealChosen;

    /// <summary>2つ目の職業が選ばれた。</summary>
    public event Action<WeaponKind>? ClassChosen;

    /// <summary>強化するスキル枠（0〜3）が選ばれた。</summary>
    public event Action<int>? SkillChosen;

    /// <summary>「次のステージへ進む」が押された。</summary>
    public event Action? DepartRequested;

    /// <summary>プレイヤーがメニューを閉じた。<see cref="Close"/> では起きない。</summary>
    public event Action? Closed;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    private bool CanOperate => Visible && _age >= InputDelay && IsBlocked?.Invoke() != true;

    public override void _Ready()
    {
        Layer = MenuLayer;
        Visible = false;
        var (_, rows) = MenuUi.AddCenteredOverlay(this, 0.5f);
        _center = (CenterContainer)rows.GetParent();
        rows.QueueFree();
    }

    /// <summary>今の状態で、最初の3択から開く。行動を使った後や、装備が変わった後も、これで作り直す。</summary>
    /// <param name="message">使ったばかりの行動の結果。</param>
    public void Open(in RunState run, in FighterState player, FighterSpec spec, string? message = null)
    {
        (_run, _player, _spec, _message) = (run, player, spec, message);
        Visible = true;
        Show(Page.Main);
    }

    public void Close() => Visible = false;

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            _center.Modulate = Colors.White with { A = Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f)) };
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true, Echo: false } key || IsBlocked?.Invoke() == true)
        {
            return;
        }

        var slot = key.PhysicalKeycode switch
        {
            Key.Key1 or Key.Kp1 => 0,
            Key.Key2 or Key.Kp2 => 1,
            Key.Key3 or Key.Kp3 => 2,
            Key.Key4 or Key.Kp4 => 3,
            _ => -1,
        };
        if (key.PhysicalKeycode == Key.Escape)
        {
            // オプションが同じキーで開かないよう、ここで受け取りきる。
            GetViewport().SetInputAsHandled();
            GoBack();
        }
        else if (slot >= 0)
        {
            GetViewport().SetInputAsHandled();
            if (CanOperate && slot < _choices.Count)
            {
                _choices[slot]?.Invoke();
            }
        }
    }

    private void GoBack()
    {
        if (_page != Page.Main)
        {
            Show(Page.Main);
            return;
        }

        Visible = false;
        Closed?.Invoke();
    }

    private void Show(Page page)
    {
        _page = page;
        _age = 0f;
        _choices.Clear();
        MenuUi.Clear(_center);
        var look = NodeLook.Get(NodeKind.Rest);
        var panel = new PanelContainer { Name = "Panel" };
        var style = MenuUi.CreateStyle(new Color(0.045f, 0.06f, 0.115f, 0.96f), new Color("e0904a"), 3, 16, 22f);
        style.ShadowColor = new Color(1f, 0.5f, 0.15f, 0.22f);
        style.ShadowSize = 20;
        panel.AddThemeStyleboxOverride("panel", style);
        _center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        panel.AddChild(rows);

        var (title, guide) = page switch
        {
            Page.ClassChange => ("転職", $"{ViewParts.GetWeaponName(_spec.Weapon)}と組み合わせる職業を選んでください（武器はそのまま）{GetSubClassNote()}"),
            Page.SkillUpgrade => ("スキルの強化", "強化するスキルを1つ選んでください"),
            _ => ("焚き火メニュー", _run.CanUseRestAction ? "この休憩マップで、1つだけ選べます" : "休憩行動済み ─ カカシで試し撃ちするか、次のステージへ進みましょう"),
        };
        AddCentered(rows, title, 30, MenuUi.Gold, 8);
        AddCentered(rows, guide, 16, _run.CanUseRestAction ? Colors.White : look.Color.Lightened(0.3f));
        if (_message is not null && page == Page.Main)
        {
            AddCentered(rows, _message, 19, MenuUi.Good, 5);
        }

        var cards = MenuUi.AddRow(rows, 16);
        cards.Alignment = BoxContainer.AlignmentMode.Center;
        switch (page)
        {
            case Page.ClassChange:
                foreach (var secondary in (ReadOnlySpan<WeaponKind>)[WeaponKind.Greatsword, WeaponKind.Bow, WeaponKind.Staff])
                {
                    AddClassCard(cards, secondary);
                }

                break;
            case Page.SkillUpgrade:
                for (var i = 0; i < SkillTable.SlotCount; i++)
                {
                    AddSkillCard(cards, i);
                }

                break;
            default:
                AddMainCards(cards);
                break;
        }

        var foot = MenuUi.AddRow(rows, 16);
        foot.Alignment = BoxContainer.AlignmentMode.Center;
        if (page == Page.Main)
        {
            MenuUi.AddButton(foot, "閉じて試し撃ち [ESC]", 18, new Vector2(250f, 48f), new Color("5b8fc9"), () => Operate(GoBack));
            MenuUi.AddButton(foot, "次のステージへ進む", 18, new Vector2(250f, 48f), look.Color.Darkened(0.2f), () => Operate(() => DepartRequested?.Invoke()));
        }
        else
        {
            MenuUi.AddButton(foot, "戻る [ESC]", 18, new Vector2(220f, 46f), new Color("5b8fc9"), () => Operate(GoBack));
        }

        _center.Modulate = Colors.White with { A = 0f };
    }

    private void Operate(Action action)
    {
        if (CanOperate)
        {
            action();
        }
    }

    private void AddMainCards(Control parent)
    {
        var usable = _run.CanUseRestAction;
        var blocked = usable ? null : "休憩行動済み";

        var heal = AddChoice(parent, ChoiceSize, HealColor, blocked, () => HealChosen?.Invoke());
        AddCentered(heal, "リソース 100% 回復", 21, Colors.White, 5);
        AddEmblem(heal, RestChoiceEmblem.Kind.Heal, HealColor);
        AddStat(heal, "HP", $"{_player.Hp} → {_spec.MaxHp}（100%）");
        AddStat(heal, "MP", $"{_player.Mp:0} → {_spec.MaxMp:0}（100%）");
        AddStat(heal, "スキル", "全CD → 0");

        var change = AddChoice(parent, ChoiceSize, ClassColor, blocked, () => Show(Page.ClassChange));
        AddCentered(change, "転職", 21, Colors.White, 5);
        AddEmblem(change, RestChoiceEmblem.Kind.ClassChange, ClassColor);
        AddStat(change, "現在", _run.SecondaryWeapon is { } secondary
            ? DualClassCatalog.Get(_spec.Weapon, secondary).DisplayName : ViewParts.GetWeaponName(_spec.Weapon));
        AddBody(change, "2つ目の職業を組み合わせ、\n上位の職業になります");

        var upgrade = AddChoice(parent, ChoiceSize, SkillColor, blocked, () => Show(Page.SkillUpgrade));
        AddCentered(upgrade, "スキルの強化", 21, Colors.White, 5);
        AddEmblem(upgrade, RestChoiceEmblem.Kind.SkillUpgrade, SkillColor);
        AddStat(upgrade, "1回の強化", "Lv +1");
        AddBody(upgrade, $"装備中のスキル1つを強化\n{GetUpgradeText(1)}");
    }

    /// <summary>転職でスキルの一覧がどう変わるかの案内。</summary>
    private string GetSubClassNote() => _run.SecondaryWeapon is { } current && current != _spec.Weapon
        ? $"\n選び直すと、習得した{ViewParts.GetWeaponName(current)}のスキルは失われます"
        : "\n別の職業を選ぶと、その職業のスキルも突破報酬やショップで習得できるようになります";

    private void AddClassCard(Control parent, WeaponKind secondary)
    {
        var def = DualClassCatalog.Get(_spec.Weapon, secondary);
        var evolutions = GetEvolutions(secondary);
        var card = AddChoice(
            parent, ClassSize, ClassColor, _run.SecondaryWeapon == secondary ? "現在装備中" : null, () => ClassChosen?.Invoke(secondary),
            string.Join("\n\n", evolutions.ConvertAll(e => $"{e.Evolution.Name}（{e.Evolution.DisplayName}）\n{e.Evolution.Description}")));
        AddCentered(card, $"{ViewParts.GetWeaponName(_spec.Weapon)} ＋ {ViewParts.GetWeaponName(secondary)}", 16, MenuUi.Hint);
        AddCentered(card, "▼", 13, ClassColor.Lightened(0.3f));
        AddCentered(card, def.DisplayName, 23, MenuUi.Gold, 6);
        card.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        foreach (var (name, value) in ViewParts.DescribeDualClass(def))
        {
            AddStat(card, name, value);
        }

        if (secondary != _spec.Weapon)
        {
            AddStat(card, "習得できるスキル", $"+{SkillTable.ForWeapon(secondary).Pool.Count}");
        }

        AddFiller(card);
        if (evolutions.Count == 0)
        {
            return;
        }

        card.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });
        AddCentered(card, "スキルの進化", 14, ClassColor.Lightened(0.45f));
        foreach (var (current, evolution) in evolutions)
        {
            AddEvolution(card, current, evolution);
        }
    }

    /// <summary>装備中のスキルが、<paramref name="secondary"/> への転職で何に進化するか。</summary>
    private List<(MoveDef Current, SkillEvolutionDef Evolution)> GetEvolutions(WeaponKind secondary)
    {
        List<(MoveDef, SkillEvolutionDef)> evolutions = [];
        for (var i = 0; i < SkillTable.SlotCount; i++)
        {
            if (_spec.Skills[i] is { } skill && skill.FindEvolution(secondary) is { } evolution)
            {
                evolutions.Add((_spec.Moves[skill.MoveId], evolution));
            }
        }

        return evolutions;
    }

    /// <summary>アイコンの横に、今の名前を小さく、進化後の名前を大きく並べる。</summary>
    private static void AddEvolution(Control parent, MoveDef current, SkillEvolutionDef evolution)
    {
        var row = MenuUi.AddRow(parent);
        row.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.AddChild(new TextureRect
        {
            Texture = SkillIcons.GetIcon(evolution.MoveId),
            CustomMinimumSize = new Vector2(34f, 34f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var names = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        names.AddThemeConstantOverride("separation", -3);
        row.AddChild(names);
        MenuUi.AddLabel(names, current.Evolution == evolution.Id ? "進化済み" : $"{current.Name} →", 11, MenuUi.Hint);
        MenuUi.AddLabel(names, evolution.Name, 15, MenuUi.Gold);
    }

    private void AddSkillCard(Control parent, int slot)
    {
        var level = _run.GetSkillLevel(slot);
        var skill = _spec.Skills[slot];
        var maxed = level >= RunState.MaxSkillUpgradeLevel;
        var card = AddChoice(parent, SkillSize, SkillColor, skill is null ? "スキルなし" : maxed ? "MAX" : null, () => SkillChosen?.Invoke(slot));
        if (skill is null)
        {
            return;
        }

        card.AddChild(new TextureRect
        {
            Texture = SkillIcons.GetIcon(skill.MoveId),
            CustomMinimumSize = new Vector2(84f, 84f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var name = MenuUi.AddParagraph(card, _spec.Moves[skill.MoveId].Name, 17);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        AddFiller(card);
        AddCentered(card, maxed ? $"Lv{level}（MAX）" : $"Lv{level} → Lv{level + 1}", 20, MenuUi.Gold, 5);
        AddCentered(card, maxed ? GetUpgradeText(level) : GetUpgradeText(1), 14, MenuUi.Good);
        if (level > 0 && !maxed)
        {
            AddCentered(card, $"強化後の累計\n{GetUpgradeText(level + 1)}", 12, MenuUi.Hint);
        }
    }

    private static string GetUpgradeText(int levels) =>
        $"与ダメ +{BuildModifiers.SkillUpgradeDamagePerLevel * levels * 100f:0}% / CD -{BuildModifiers.SkillUpgradeCooldownPerLevel * levels * 100f:0}%";

    /// <summary>選べるカードを1枚足し、中身を縦に並べる入れ物を返す。</summary>
    /// <param name="blocked">選べない理由。null なら選べる。</param>
    /// <param name="tooltip">カーソルを合わせたときに出す、詳しい説明。</param>
    private VBoxContainer AddChoice(Control parent, Vector2 size, Color color, string? blocked, Action choose, string tooltip = "")
    {
        var number = _choices.Count + 1;
        _choices.Add(blocked is null ? choose : null);
        var button = new Button { Name = $"Choice{number}", CustomMinimumSize = size, FocusMode = Control.FocusModeEnum.None, Disabled = blocked is not null, TooltipText = tooltip };
        foreach (var (state, light) in (ReadOnlySpan<(string, float)>)[("normal", 0f), ("hover", 0.1f), ("pressed", 0.02f)])
        {
            var style = MenuUi.CreateStyle(color.Darkened(0.76f).Lightened(light) with { A = 0.98f }, color.Lightened(light * 3f), 3, 14);
            style.ShadowColor = color with { A = state == "hover" ? 0.5f : 0.14f };
            style.ShadowSize = 10;
            button.AddThemeStyleboxOverride(state, style);
        }

        button.AddThemeStyleboxOverride("disabled", MenuUi.CreateStyle(new Color(0.1f, 0.12f, 0.17f, 0.95f), new Color(0.4f, 0.45f, 0.55f, 0.5f), 2, 14));
        button.Pressed += () => Operate(choose);
        parent.AddChild(button);

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in (ReadOnlySpan<string>)["margin_left", "margin_right", "margin_top", "margin_bottom"])
        {
            margin.AddThemeConstantOverride(side, 15);
        }

        button.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var outer = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddChild(outer);
        var rows = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 7);
        outer.AddChild(rows);
        if (blocked is not null)
        {
            rows.Modulate = new Color(1f, 1f, 1f, 0.5f);
        }

        AddCentered(outer, blocked ?? $"[ {number} ]", 16, blocked is null ? MenuUi.Gold : MenuUi.Warning);
        return rows;
    }

    private static void AddEmblem(Control parent, RestChoiceEmblem.Kind kind, Color tint) => parent.AddChild(new RestChoiceEmblem
    {
        Choice = kind, Tint = tint, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore,
    });

    private static void AddFiller(Control parent) =>
        parent.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });

    private static void AddBody(Control parent, string text) => AddCentered(parent, text, 15, new Color("dfe7f2"));

    private static void AddCentered(Control parent, string text, int size, Color color, int outline = 0) =>
        MenuUi.AddLabel(parent, text, size, color, outline).HorizontalAlignment = HorizontalAlignment.Center;

    private static void AddStat(Control parent, string name, string value)
    {
        var row = MenuUi.AddRow(parent);
        row.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(row, name, 15, MenuUi.Hint).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(row, value, 16, MenuUi.Good);
    }
}
