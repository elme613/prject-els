using System;
using System.Collections.Generic;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ショップのメニュー。並んだ商品から選ばせ、結果はイベントで伝えるだけで、ランの状態もコインも変えない。</summary>
public partial class ShopMenuOverlay : CanvasLayer
{
    internal static readonly Color HealColor = new("5fce80");
    internal static readonly Color SkillColor = new("f0a040");
    internal static readonly Color UnlockColor = new("57c4e8");

    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int MenuLayer = 30;

    /// <summary>連打中の誤操作を防ぐため、画面が替わってから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.25f;
    private const float FadeSeconds = 0.18f;

    /// <summary>商品1枚の高さと、横1280に収まるよう枚数で変える幅。</summary>
    private const float CardHeight = 348f;
    private const float CardWidth = 214f;
    private const float NarrowCardWidth = 190f;
    private static readonly Color Body = new("dfe7f2");

    private CenterContainer _center = null!;
    private RunState _run;
    private FighterState _player;
    private FighterSpec _spec = FighterSpec.Default;
    private float _age;
    private float _cardWidth = CardWidth;

    /// <summary>今買える商品。添字は棚の位置で、買えない棚は null。</summary>
    private readonly ShopItemDef?[] _choices = new ShopItemDef?[ShopCatalog.SlotCount];

    /// <summary>買える商品が選ばれた。</summary>
    public event Action<ShopItemDef>? ItemChosen;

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

    /// <summary>今の品揃えで開く。買った後や、装備が変わった後も、これで作り直す。</summary>
    /// <param name="message">買ったばかりの商品の結果。</param>
    public void Open(in RunState run, in FighterState player, FighterSpec spec, IReadOnlyList<ShopItemDef> stock, string? message = null)
    {
        (_run, _player, _spec) = (run, player, spec);
        _age = 0f;
        Visible = true;
        Array.Clear(_choices);
        MenuUi.Clear(_center);
        var look = ShopLook.Get(ShopCatalog.GetTimeOfDay(run.Chapter));
        var panel = new PanelContainer { Name = "Panel" };
        var style = MenuUi.CreateStyle(look.Color.Darkened(0.9f).Lerp(new Color(0.045f, 0.06f, 0.115f), 0.6f) with { A = 0.96f }, look.Color, 3, 16, 20f);
        style.ShadowColor = look.Color with { A = 0.24f };
        style.ShadowSize = 20;
        panel.AddThemeStyleboxOverride("panel", style);
        _center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        panel.AddChild(rows);

        AddCentered(rows, look.Title, 30, look.Color.Lightened(0.25f), 8);
        AddCentered(rows, look.Guide, 16, Colors.White);
        var coins = MenuUi.AddRow(rows, 8);
        coins.Alignment = BoxContainer.AlignmentMode.Center;
        MenuUi.AddLabel(coins, "所持コイン", 20, CoinIcon.TextColor, 5);
        coins.AddChild(CoinIcon.Create(22f));
        MenuUi.AddLabel(coins, run.Coins.ToString(), 20, CoinIcon.TextColor, 5);

        // 買う前と後で高さが変わらないよう、結果の行は空でも置いておく。
        AddCentered(rows, message ?? " ", 17, MenuUi.Good, 5);

        _cardWidth = stock.Count >= ShopCatalog.SlotCount ? NarrowCardWidth : CardWidth;
        var cards = MenuUi.AddRow(rows, 10);
        cards.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var item in stock)
        {
            AddItem(cards, item);
        }

        var foot = MenuUi.AddRow(rows, 16);
        foot.Alignment = BoxContainer.AlignmentMode.Center;
        MenuUi.AddButton(foot, "閉じる [ESC]", 18, new Vector2(220f, 46f), new Color("5b8fc9"), () => Operate(Leave));
        MenuUi.AddButton(foot, "次のステージへ進む", 18, new Vector2(250f, 46f), look.Color.Darkened(0.3f), () => Operate(() => DepartRequested?.Invoke()));
        _center.Modulate = Colors.White with { A = message is null ? 0f : 1f };
    }

    public void Close() => Visible = false;

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            _center.Modulate = Colors.White with { A = Mathf.Max(_center.Modulate.A, Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f))) };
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
            Key.Key5 or Key.Kp5 => 4,
            Key.Key6 or Key.Kp6 => 5,
            _ => -1,
        };
        if (key.PhysicalKeycode == Key.Escape)
        {
            // オプションが同じキーで開かないよう、ここで受け取りきる。
            GetViewport().SetInputAsHandled();
            Leave();
        }
        else if (slot >= 0)
        {
            GetViewport().SetInputAsHandled();
            Choose(slot);
        }
    }

    private void Leave()
    {
        Visible = false;
        Closed?.Invoke();
    }

    private void Operate(Action action)
    {
        if (CanOperate)
        {
            action();
        }
    }

    private void Choose(int slot)
    {
        if (CanOperate && _choices[slot] is { } item)
        {
            ItemChosen?.Invoke(item);
        }
    }

    /// <summary>買えない理由。買えるなら null。</summary>
    private string? GetBlockReason(ShopItemDef item) =>
        _run.IsShopItemPurchased(item.Slot) ? "SOLD OUT"
        : !ShopCatalog.IsUseful(item, _spec, _player) ? item.Kind == ShopItemKind.Heal ? "HP・MP 満タン" : "スキルなし"
        : _run.Coins < item.Price ? "コイン不足"
        : null;

    private void AddItem(Control parent, ShopItemDef item)
    {
        switch (item.Kind)
        {
            case ShopItemKind.UpgradeCard:
                AddUpgradeCard(parent, item);
                break;
            case ShopItemKind.SkillUpgrade:
                AddSkillUpgrade(parent, item);
                break;
            case ShopItemKind.SkillUnlock:
                AddSkillUnlock(parent, item);
                break;
            default:
                AddHeal(parent, item);
                break;
        }
    }

    private void AddUpgradeCard(Control parent, ShopItemDef item)
    {
        var card = UpgradeCatalog.Get(item.CardId);
        var color = ViewParts.GetRarityColor(card.Rarity);

        // 突破報酬のカードと同じく、Epic は金の枠で豪華に見せる。
        var border = card.Rarity == UpgradeRarity.Epic ? new Color("ffc94d") : color;
        var rows = AddCard(parent, item, color, border, card.Rarity.ToString().ToUpperInvariant(), $"所持 {_run.Cards[card.Id]} / {card.MaxStacks}");
        rows.AddChild(new UpgradeEmblem { Id = card.Id, Tint = color, Border = border, CustomMinimumSize = new Vector2(0f, 102f), MouseFilter = Control.MouseFilterEnum.Ignore });
        AddCentered(rows, card.DisplayName, 18, Colors.White, 5);
        AddDescription(rows, card.Description.Replace("、", "\n"));
    }

    private void AddSkillUpgrade(Control parent, ShopItemDef item)
    {
        var rows = AddCard(parent, item, SkillColor, SkillColor, "スキル強化", $"Lv +{item.SkillLevels}");
        if (_spec.Skills[item.SkillSlot] is not { } skill)
        {
            AddDescription(rows, $"スキル枠 {item.SkillSlot + 1}");
            return;
        }

        rows.AddChild(new TextureRect
        {
            Texture = SkillIcons.GetIcon(skill.MoveId),
            CustomMinimumSize = new Vector2(84f, 102f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        MenuUi.AddParagraph(rows, _spec.Moves[skill.MoveId].Name, 17).HorizontalAlignment = HorizontalAlignment.Center;
        var level = _run.GetShopEntrySkillLevel(item.SkillSlot);
        AddCentered(rows, $"Lv{level} → Lv{level + item.SkillLevels}", 19, MenuUi.Gold, 5);
        AddDescription(
            rows, $"与ダメ +{BuildModifiers.SkillUpgradeDamagePerLevel * item.SkillLevels * 100f:0}%\nCD -{BuildModifiers.SkillUpgradeCooldownPerLevel * item.SkillLevels * 100f:0}%");
    }

    /// <summary>未習得スキル。転職済みなら、進化した後の名前と説明を出す。</summary>
    private void AddSkillUnlock(Control parent, ShopItemDef item)
    {
        var skill = _spec.Skills.Pool[item.SkillIndex];

        // 長い説明が札に収まらなくても、カーソルを合わせれば全文を読める。
        var rows = AddCard(
            parent, item, UnlockColor, UnlockColor, "スキル習得", item.SkillLevels > 0 ? $"Lv{item.SkillLevels} 付き" : "", SkillIcons.Tooltip(skill, _spec.Moves));
        rows.AddChild(SkillIcons.CreateTexture(skill.MoveId, new Vector2(72f, 72f)));
        MenuUi.AddParagraph(rows, _spec.Moves[skill.MoveId].Name, 17).HorizontalAlignment = HorizontalAlignment.Center;
        AddCentered(rows, SkillIcons.Cost(skill), 13, MenuUi.Gold);
        AddDescription(rows, skill.Description, 12);
    }

    private void AddHeal(Control parent, ShopItemDef item)
    {
        var rows = AddCard(parent, item, HealColor, HealColor, "回復", "");
        rows.AddChild(new RestChoiceEmblem
        {
            Choice = RestChoiceEmblem.Kind.Heal, Tint = HealColor, CustomMinimumSize = new Vector2(0f, 102f), MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        AddCentered(rows, "商人の秘薬", 18, Colors.White, 5);
        AddDescription(rows, $"HP・MPを全回復\nHP {_player.Hp} / {_spec.MaxHp}\nMP {_player.Mp:0} / {_spec.MaxMp:0}");
    }

    /// <summary>商品の札を1枚足し、中身を縦に並べる入れ物を返す。価格と操作の案内は、ここで下端に付ける。</summary>
    /// <param name="tag">左上の種別。</param>
    /// <param name="note">右上の補足。</param>
    /// <param name="tooltip">カーソルを合わせたときに出す、詳しい説明。</param>
    private VBoxContainer AddCard(Control parent, ShopItemDef item, Color color, Color border, string tag, string note, string tooltip = "")
    {
        var blocked = GetBlockReason(item);
        _choices[item.Slot] = blocked is null ? item : null;
        var button = new Button
        {
            Name = $"Item{item.Slot + 1}", CustomMinimumSize = new Vector2(_cardWidth, CardHeight), FocusMode = Control.FocusModeEnum.None,
            Disabled = blocked is not null, TooltipText = tooltip,
        };
        foreach (var (state, light) in (ReadOnlySpan<(string, float)>)[("normal", 0f), ("hover", 0.1f), ("pressed", 0.02f)])
        {
            var style = MenuUi.CreateStyle(color.Darkened(0.77f).Lightened(light) with { A = 0.98f }, border.Lightened(light * 3f), 3, 14);
            style.ShadowColor = color with { A = state == "hover" ? 0.5f : 0.16f };
            style.ShadowSize = 10;
            button.AddThemeStyleboxOverride(state, style);
        }

        button.AddThemeStyleboxOverride("disabled", MenuUi.CreateStyle(new Color(0.1f, 0.12f, 0.17f, 0.95f), new Color(0.4f, 0.45f, 0.55f, 0.5f), 2, 14));
        button.Pressed += () => Choose(item.Slot);
        parent.AddChild(button);

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in (ReadOnlySpan<string>)["margin_left", "margin_right", "margin_top", "margin_bottom"])
        {
            margin.AddThemeConstantOverride(side, 13);
        }

        button.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var outer = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddChild(outer);
        var rows = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 5);
        outer.AddChild(rows);
        var head = MenuUi.AddRow(rows);
        head.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(head, tag, 14, border).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(head, note, 13, MenuUi.Hint);
        if (blocked is not null)
        {
            rows.Modulate = new Color(1f, 1f, 1f, 0.45f);
        }

        AddPrice(outer, item);
        AddCentered(outer, blocked ?? $"[ {item.Slot + 1} ] 購入", 16, blocked is null ? MenuUi.Gold : MenuUi.Warning);
        return rows;
    }

    /// <summary>払う価格。セール中は、線で消した元の価格と割引率を添える。</summary>
    private void AddPrice(Control parent, ShopItemDef item)
    {
        var row = MenuUi.AddRow(parent, 8);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.MouseFilter = Control.MouseFilterEnum.Ignore;
        row.AddChild(CoinIcon.Create(20f));
        if (item.IsDiscounted)
        {
            var original = MenuUi.AddLabel(row, item.OriginalPrice.ToString(), 15, MenuUi.Hint);
            original.Draw += () => original.DrawLine(
                new Vector2(-2f, original.Size.Y * 0.56f), new Vector2(original.Size.X + 2f, original.Size.Y * 0.5f), MenuUi.Warning, 2f, antialiased: true);
        }

        MenuUi.AddLabel(row, item.Price.ToString(), 22, _run.Coins >= item.Price || _run.IsShopItemPurchased(item.Slot) ? CoinIcon.TextColor : MenuUi.Warning, 5);
        if (item.IsDiscounted)
        {
            MenuUi.AddLabel(row, $"{100 - (item.Price * 100 / item.OriginalPrice)}%OFF", 13, new Color("ff9a4a"));
        }
    }

    private static void AddDescription(Control parent, string text, int size = 14)
    {
        var label = MenuUi.AddParagraph(parent, text, size, Body);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private static void AddCentered(Control parent, string text, int size, Color color, int outline = 0) =>
        MenuUi.AddLabel(parent, text, size, color, outline).HorizontalAlignment = HorizontalAlignment.Center;
}
