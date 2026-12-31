using System;
using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>X-1 を突破したときに開く、X-2 の行き先を選ぶ画面。選んだ結果は <see cref="RouteChosen"/> で伝えるだけで、ランの状態は変えない。</summary>
public partial class RouteSelectOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int RouteLayer = 30;
    private static readonly Vector2 CardSize = new(268f, 356f);

    /// <summary>連打中の誤操作を防ぐため、開いてから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.35f;

    private readonly List<Button> _cards = [];
    private Label _title = null!;
    private HBoxContainer _cardRow = null!;
    private float _age;

    /// <summary>行き先が選ばれた。引数は位置（0〜2）。</summary>
    public event Action<int>? RouteChosen;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = RouteLayer;
        Visible = false;
        var (_, rows) = MenuUi.AddCenteredOverlay(this, 0.6f);
        rows.AddThemeConstantOverride("separation", 16);
        _title = MenuUi.AddLabel(rows, "", 34, MenuUi.Gold, 10);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        MenuUi.AddLabel(rows, "次の行き先を選んでください", 17, Colors.White, 6).HorizontalAlignment = HorizontalAlignment.Center;
        _cardRow = MenuUi.AddRow(rows, 22);
        _cardRow.Alignment = BoxContainer.AlignmentMode.Center;
        _cardRow.CustomMinimumSize = new Vector2(0f, CardSize.Y + 12f);
        MenuUi.AddLabel(rows, "クリック、または数字キーで決定", 14, MenuUi.Hint, 5).HorizontalAlignment = HorizontalAlignment.Center;
    }

    /// <summary>並んでいる行き先を出す。</summary>
    public void Open(in RunState run)
    {
        _age = 0f;
        Visible = true;
        _title.Text = $"STAGE {run.Chapter}-{run.Stage + 1}  ルート選択";
        MenuUi.Clear(_cardRow);
        _cards.Clear();
        for (var i = 0; i < run.RouteCount; i++)
        {
            if (run.GetRouteNode(i) is { } node)
            {
                var card = CreateCard(i, node);
                _cards.Add(card);
                _cardRow.AddChild(card);
            }
        }

        Animate();
    }

    public void Close() => Visible = false;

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
            GetViewport().SetInputAsHandled();
            Choose(slot);
        }
    }

    private void Choose(int slot)
    {
        if (Visible && _age >= InputDelay && slot < _cards.Count && IsBlocked?.Invoke() != true)
        {
            RouteChosen?.Invoke(slot);
        }
    }

    /// <summary>左から順に浮かび上がらせる。</summary>
    private void Animate()
    {
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var shown = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((_age - (i * 0.07f)) / 0.22f, 0f, 1f));
            card.PivotOffset = CardSize * 0.5f;
            card.Scale = Vector2.One * Mathf.Lerp(card.Scale.X, Mathf.Lerp(0.86f, 1f, shown) * (card.IsHovered() ? 1.03f : 1f), 0.45f);
            card.Modulate = Colors.White with { A = shown };
        }
    }

    private Button CreateCard(int slot, NodeKind node)
    {
        var look = NodeLook.Get(node);
        var button = new Button { Name = $"Route{slot + 1}", CustomMinimumSize = CardSize, FocusMode = Control.FocusModeEnum.None, Scale = Vector2.One * 0.86f };
        foreach (var (state, light) in (ReadOnlySpan<(string, float)>)[("normal", 0f), ("hover", 0.1f), ("pressed", 0.02f)])
        {
            var style = MenuUi.CreateStyle(look.Color.Darkened(0.8f).Lightened(light) with { A = 0.98f }, look.Color.Lightened(light * 3f), 3, 14);
            style.ShadowColor = look.Color with { A = state == "hover" ? 0.55f : 0.25f };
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
        MenuUi.AddLabel(head, look.Tag, 14, look.Color).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(head, look.IsDummy ? "【準備中・ダミー】" : "通常戦", 13, look.IsDummy ? MenuUi.Warning : MenuUi.Hint);

        rows.AddChild(new NodeEmblem { Node = node, CustomMinimumSize = new Vector2(0f, 104f), MouseFilter = Control.MouseFilterEnum.Ignore });
        MenuUi.AddLabel(rows, look.Name, 23, Colors.White, 6).HorizontalAlignment = HorizontalAlignment.Center;
        var description = MenuUi.AddParagraph(rows, look.Description, 15, new Color("dfe7f2"));
        description.HorizontalAlignment = HorizontalAlignment.Center;
        description.VerticalAlignment = VerticalAlignment.Center;
        description.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var effect = MenuUi.AddLabel(rows, look.IsDummy ? $"仮効果 : {look.Effect}" : look.Effect, 14, look.Color.Lightened(0.35f));
        effect.HorizontalAlignment = HorizontalAlignment.Center;
        MenuUi.AddLabel(rows, $"[ {slot + 1} ]", 16, MenuUi.Gold).HorizontalAlignment = HorizontalAlignment.Center;
        return button;
    }
}
