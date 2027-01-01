using System;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>戦闘に勝つたびに開く、3択の強化カードの画面。選んだ結果は <see cref="CardChosen"/> で伝えるだけで、ランの状態は変えない。</summary>
public partial class UpgradeDraftOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int DraftLayer = 30;
    private static readonly Vector2 CardSize = new(268f, 356f);

    /// <summary>連打中の誤操作を防ぐため、開いてから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.4f;

    private readonly Button[] _cards = new Button[UpgradeCatalog.DraftSize];
    private ColorRect _shade = null!;
    private Label _title = null!;
    private Label _guide = null!;
    private HBoxContainer _cardRow = null!;
    private Button _reroll = null!;
    private RunState _run;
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
    public void Open(in RunState run)
    {
        _run = run;
        _chosen = null;
        _age = 0f;
        Visible = true;
        _title.Text = $"STAGE {run.StageLabel}  突破！";
        _guide.Text = $"強化カードを1枚選んで{GetDestination(run)}へ";
        _reroll.Text = $"引き直す（残 {run.RerollsLeft} 回）";
        _reroll.Disabled = run.RerollsLeft <= 0;
        MenuUi.Clear(_cardRow);
        for (var i = 0; i < _cards.Length; i++)
        {
            _cards[i] = CreateCard(i, run.GetDraftCard(i));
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
        if (!CanChoose || _run.GetDraftCard(slot) == UpgradeId.None)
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

    private Button CreateCard(int slot, UpgradeId id)
    {
        var button = new Button { Name = $"Card{slot + 1}", CustomMinimumSize = CardSize, FocusMode = Control.FocusModeEnum.None, Scale = Vector2.One * 0.86f };
        if (id == UpgradeId.None)
        {
            button.Disabled = true;
            button.Text = "—";
            return button;
        }

        var card = UpgradeCatalog.Get(id);
        var color = ViewParts.GetRarityColor(card.Rarity);

        // Epic は紫の地に金の枠で、他よりはっきり豪華に見せる。
        var border = card.Rarity == UpgradeRarity.Epic ? new Color("ffc94d") : color;
        foreach (var (state, light) in (ReadOnlySpan<(string, float)>)[("normal", 0f), ("hover", 0.1f), ("pressed", 0.02f)])
        {
            var style = MenuUi.CreateStyle(color.Darkened(0.78f).Lightened(light) with { A = 0.98f }, border.Lightened(light * 3f), card.Rarity == UpgradeRarity.Epic ? 4 : 3, 14);
            style.ShadowColor = color with { A = state == "hover" ? 0.55f : card.Rarity == UpgradeRarity.Common ? 0.12f : 0.3f };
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

        var head = MenuUi.AddRow(rows);
        head.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(head, card.Rarity.ToString().ToUpperInvariant(), 14, border).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(head, card.Weapon is { } weapon ? $"{ViewParts.GetWeaponName(weapon)}専用" : "共通", 14, MenuUi.Hint);

        rows.AddChild(new UpgradeEmblem { Id = id, Tint = color, Border = border, CustomMinimumSize = new Vector2(0f, 104f), MouseFilter = Control.MouseFilterEnum.Ignore });
        MenuUi.AddLabel(rows, card.DisplayName, 21, Colors.White, 6).HorizontalAlignment = HorizontalAlignment.Center;
        var description = MenuUi.AddParagraph(rows, card.Description.Replace("、", "\n"), 15, new Color("dfe7f2"));
        description.HorizontalAlignment = HorizontalAlignment.Center;
        description.VerticalAlignment = VerticalAlignment.Center;
        description.SizeFlagsVertical = Control.SizeFlags.ExpandFill;

        var foot = MenuUi.AddRow(rows);
        foot.MouseFilter = Control.MouseFilterEnum.Ignore;
        MenuUi.AddLabel(foot, $"所持 {_run.Cards[id]} / {card.MaxStacks}", 14, MenuUi.Hint).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(foot, $"[ {slot + 1} ]", 16, MenuUi.Gold);
        return button;
    }
}
