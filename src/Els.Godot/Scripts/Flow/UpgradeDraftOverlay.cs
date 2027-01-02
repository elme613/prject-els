using System;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>戦闘に勝つたびに開く、強化カードと未習得スキルの3択の画面。選んだ結果は <see cref="CardChosen"/> で伝えるだけで、ランの状態は変えない。</summary>
public partial class UpgradeDraftOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int DraftLayer = 30;
    private static readonly Vector2 CardSize = new(268f, 372f);

    /// <summary>連打中の誤操作を防ぐため、開いてから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.4f;

    private readonly Button[] _cards = new Button[UpgradeCatalog.DraftSize];
    private ColorRect _shade = null!;
    private Label _title = null!;
    private Label _guide = null!;
    private HBoxContainer _cardRow = null!;
    private Button _reroll = null!;
    private RunState _run;
    private FighterSpec _spec = FighterSpec.Default;
    private float _age;

    /// <summary>選び終わって、画面の切り替わりを待っているか。</summary>
    private int? _chosen;

    /// <summary>カードが選ばれた。引数は位置（0〜2）。</summary>
    public event Action<int>? CardChosen;

    public event Action? RerollRequested;

    /// <summary>手前の画面が開いていて、キーを受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = DraftLayer;
        Visible = false;
        (_shade, var rows) = MenuUi.AddCenteredOverlay(this, 0.66f);
        rows.AddThemeConstantOverride("separation", 16);
        _title = MenuUi.AddLabel(rows, "", 34, MenuUi.Gold, 10);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _guide = MenuUi.AddLabel(rows, "", 17, Colors.White, 6);
        _guide.HorizontalAlignment = HorizontalAlignment.Center;
        _cardRow = MenuUi.AddRow(rows, 22);
        _cardRow.Alignment = BoxContainer.AlignmentMode.Center;
        _cardRow.CustomMinimumSize = new Vector2(0f, CardSize.Y + 12f);
        _reroll = MenuUi.AddButton(rows, "", 17, new Vector2(260f, 44f), new Color("5b8fc9"), () =>
        {
            if (CanChoose)
            {
                RerollRequested?.Invoke();
            }
        });
        _reroll.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
    }

    private bool CanChoose => Visible && _chosen is null && _age >= InputDelay;

    /// <summary>並んでいるカードを出す。引き直した後も、これで並べ直す。</summary>
    /// <param name="spec">カードと転職を反映した、プレイヤーの性能。未習得スキルの名前と性能を引く。</param>
    public void Open(in RunState run, FighterSpec spec)
    {
        (_run, _spec) = (run, spec);
        _chosen = null;
        _age = 0f;
        Visible = true;
        _title.Text = $"STAGE {run.StageLabel}  突破！";
        var hasSkill = (run.DraftSkill0 | run.DraftSkill1 | run.DraftSkill2) != 0;
        _guide.Text = $"{(hasSkill ? "強化カードかスキル" : "強化カード")}を1枚選んで{GetDestination(run)}へ";
        _reroll.Text = $"引き直す（残 {run.RerollsLeft} 回）";
        _reroll.Disabled = run.RerollsLeft <= 0;
        MenuUi.Clear(_cardRow);
        for (var i = 0; i < _cards.Length; i++)
        {
            _cards[i] = run.GetDraftSkill(i) is { } skillIndex ? CreateSkillCard(i, skillIndex) : CreateUpgradeCard(i, run.GetDraftCard(i));
            _cardRow.AddChild(_cards[i]);
        }

        Animate();
    }

    public void Close() => Visible = false;

    /// <summary>カードを選んだ後の行き先。</summary>
    private static string GetDestination(in RunState run) => run.Stage switch
    {
        < RunRules.StagesPerChapter - 1 => "進路選択",
        RunRules.StagesPerChapter - 1 => "大型ボス戦",
        _ when run.Chapter >= RunRules.ChapterCount => "最奥のエリアボス",
        _ => "次のチャプター",
    };

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _age += (float)delta;
            Animate();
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
            _ => -1,
        };
        if (slot >= 0)
        {
            Choose(slot);
            GetViewport().SetInputAsHandled();
        }
    }

    private void Choose(int slot)
    {
        if (!CanChoose || !_run.HasDraftChoice(slot))
        {
            return;
        }

        _chosen = slot;
        CardChosen?.Invoke(slot);
    }

    /// <summary>左から順に浮かび上がらせ、選んだカードだけを残して目立たせる。</summary>
    private void Animate()
    {
        for (var i = 0; i < _cards.Length; i++)
        {
            var card = _cards[i];
            var shown = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((_age - (i * 0.07f)) / 0.22f, 0f, 1f));
            var dimmed = _chosen is { } chosen && chosen != i;
            card.PivotOffset = CardSize * 0.5f;
            var scale = Mathf.Lerp(0.86f, 1f, shown) * (_chosen == i ? 1.06f : _chosen is null && card.IsHovered() ? 1.03f : 1f);
            card.Scale = Vector2.One * Mathf.Lerp(card.Scale.X, scale, 0.45f);
            card.Modulate = Colors.White with { A = dimmed ? 0.3f : shown };
        }
    }

    private static Button CreateButton(int slot) =>
        new() { Name = $"Card{slot + 1}", CustomMinimumSize = CardSize, FocusMode = Control.FocusModeEnum.None, Scale = Vector2.One * 0.86f };

    private Button CreateUpgradeCard(int slot, UpgradeId id)
    {
        if (id == UpgradeId.None)
        {
            var empty = CreateButton(slot);
            empty.Disabled = true;
            empty.Text = "—";
            return empty;
        }

        var card = UpgradeCatalog.Get(id);
        var color = ViewParts.GetRarityColor(card.Rarity);

        // Epic は紫の地に金の枠で、他よりはっきり豪華に見せる。
        var border = card.Rarity == UpgradeRarity.Epic ? new Color("ffc94d") : color;
        var (button, rows) = CreateFrame(slot, color, border, card.Rarity == UpgradeRarity.Epic ? 4 : 3, card.Rarity == UpgradeRarity.Common ? 0.12f : 0.3f);

        var head = MenuUi.AddRow(rows);
        head.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(head, card.Rarity.ToString().ToUpperInvariant(), 14, border).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(head, card.Weapon is { } weapon ? $"{ViewParts.GetWeaponName(weapon)}専用" : "共通", 14, MenuUi.Hint);

        rows.AddChild(new UpgradeEmblem { Id = id, Tint = color, Border = border, CustomMinimumSize = new Vector2(0f, 104f), MouseFilter = Control.MouseFilterEnum.Ignore });
        MenuUi.AddLabel(rows, card.DisplayName, 21, Colors.White, 6).HorizontalAlignment = HorizontalAlignment.Center;
        AddDescription(rows, card.Description.Replace("、", "\n"), 15);
        AddFoot(rows, slot, $"所持 {_run.Cards[id]} / {card.MaxStacks}");
        return button;
    }

    /// <summary>未習得スキルの札。転職済みなら、進化した後の名前と説明を出す。</summary>
    private Button CreateSkillCard(int slot, int skillIndex)
    {
        var skill = _spec.Skills.Pool[skillIndex];
        var color = ShopMenuOverlay.SkillColor;
        var (button, rows) = CreateFrame(slot, color, color, 4, 0.34f);

        // 長い説明が札に収まらなくても、カーソルを合わせれば全文を読める。
        button.TooltipText = SkillIcons.Tooltip(skill, _spec.Moves);
        var head = MenuUi.AddRow(rows);
        head.MouseFilter = Control.MouseFilterEnum.Ignore;
        var badge = MenuUi.AddLabel(head, "SKILL", 14, new Color("2a1600"));
        badge.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = color, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            ContentMarginLeft = 8f, ContentMarginRight = 8f,
        });
        var category = MenuUi.AddLabel(
            head, skill.IsSubClass ? $"職業2・{SkillIcons.Category(skill)}" : SkillIcons.Category(skill), 14, MenuUi.Hint);
        category.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        category.HorizontalAlignment = HorizontalAlignment.Right;

        rows.AddChild(SkillIcons.CreateTexture(skill.MoveId, new Vector2(88f, 88f)));
        MenuUi.AddLabel(rows, _spec.Moves[skill.MoveId].Name, 20, Colors.White, 6).HorizontalAlignment = HorizontalAlignment.Center;
        MenuUi.AddLabel(rows, SkillIcons.Cost(skill), 14, MenuUi.Gold).HorizontalAlignment = HorizontalAlignment.Center;
        AddDescription(rows, skill.Description, 13);
        AddFoot(rows, slot, _run.SkillSlots.FirstEmptySlot is var empty and >= 0 ? $"枠{empty + 1} に装備" : "習得（Tab で装備）");
        return button;
    }

    /// <summary>札の下地と枠を作り、中身を縦に並べる入れ物と一緒に返す。</summary>
    private (Button Button, VBoxContainer Rows) CreateFrame(int slot, Color color, Color border, int borderWidth, float glow)
    {
        var button = CreateButton(slot);
        foreach (var (state, light) in (ReadOnlySpan<(string, float)>)[("normal", 0f), ("hover", 0.1f), ("pressed", 0.02f)])
        {
            var style = MenuUi.CreateStyle(color.Darkened(0.78f).Lightened(light) with { A = 0.98f }, border.Lightened(light * 3f), borderWidth, 14);
            style.ShadowColor = color with { A = state == "hover" ? 0.55f : glow };
            style.ShadowSize = 12;
            button.AddThemeStyleboxOverride(state, style);
        }

        button.Pressed += () => Choose(slot);
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in (ReadOnlySpan<string>)["margin_left", "margin_right", "margin_top", "margin_bottom"])
        {
            margin.AddThemeConstantOverride(side, 18);
        }

        button.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 8);
        margin.AddChild(rows);
        return (button, rows);
    }

    private static void AddDescription(Control rows, string text, int size)
    {
        var description = MenuUi.AddParagraph(rows, text, size, new Color("dfe7f2"));
        description.HorizontalAlignment = HorizontalAlignment.Center;
        description.VerticalAlignment = VerticalAlignment.Center;
        description.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private static void AddFoot(Control rows, int slot, string note)
    {
        var foot = MenuUi.AddRow(rows);
        foot.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(foot, note, 14, MenuUi.Hint).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(foot, $"[ {slot + 1} ]", 16, MenuUi.Gold);
    }
}
