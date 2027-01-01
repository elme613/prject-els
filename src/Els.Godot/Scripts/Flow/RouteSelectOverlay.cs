using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// X-1 と X-2 を突破したときに開く、チャプター全体の分岐を見渡して次の行き先を選ぶマップ。
/// 選んだ結果は <see cref="RouteChosen"/> で伝えるだけで、ランの状態は変えない。
/// </summary>
public partial class RouteSelectOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int RouteLayer = 30;

    /// <summary>連打中の誤操作を防ぐため、開いてから選べるようになるまでの秒数。</summary>
    private const float InputDelay = 0.35f;
    private const float FadeSeconds = 0.2f;

    private static readonly Vector2 MapSize = new(872f, 552f);
    private static readonly Vector2 SideSize = new(312f, 552f);
    private static readonly Color Bronze = new("a9824c");
    private static readonly Color Parchment = new("f0e2c4");
    private static readonly Color Faded = new("b9a684");

    /// <summary>凡例に並べる順。</summary>
    private static readonly NodeKind[] LegendKinds =
        [NodeKind.Battle, NodeKind.EliteBoss, NodeKind.Rest, NodeKind.Event, NodeKind.Shop, NodeKind.LargeBoss, NodeKind.AreaBoss];

    private PanelContainer _panel = null!;
    private Label _world = null!;
    private Label _title = null!;
    private Label _hp = null!;
    private Label _shards = null!;
    private RouteMapCanvas _map = null!;
    private PanelContainer _detail = null!;
    private RunState _run;
    private float _age;

    /// <summary>行き先が選ばれた。引数は位置（0〜2）。</summary>
    public event Action<int>? RouteChosen;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = RouteLayer;
        Visible = false;
        var (_, outer) = MenuUi.AddCenteredOverlay(this, 0.62f);
        _panel = new PanelContainer { Name = "Panel", MouseFilter = Control.MouseFilterEnum.Ignore };
        var style = MenuUi.CreateStyle(new Color(0.095f, 0.075f, 0.055f, 0.97f), Bronze, 3, 14, 16f);
        style.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        style.ShadowSize = 20;
        _panel.AddThemeStyleboxOverride("panel", style);
        outer.AddChild(_panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 10);
        _panel.AddChild(rows);

        AddHeader(rows);
        var body = MenuUi.AddRow(rows, 14);
        _map = new RouteMapCanvas { Name = "Map", CustomMinimumSize = MapSize, Size = MapSize };
        body.AddChild(_map);
        _map.NodePressed += Choose;
        _map.HoverChanged += ShowDetail;
        var side = new VBoxContainer { Name = "Side", CustomMinimumSize = SideSize };
        side.AddThemeConstantOverride("separation", 10);
        body.AddChild(side);
        _detail = new PanelContainer { Name = "Detail", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        side.AddChild(_detail);
        AddLegend(side);
    }

    /// <summary>今のチャプターのマップを開く。</summary>
    /// <param name="chosenStage2Slot">同じチャプターの X-2 で選んだ位置。まだ選んでいないか、分からなければ null。</param>
    /// <param name="shards">持ち帰り済みの遺跡シャード。このランのイベントで得た分は含まない。</param>
    public void Open(in RunState run, int? chosenStage2Slot, int hp, int maxHp, int shards)
    {
        _run = run;
        _age = 0f;
        Visible = true;
        _world.Text = $"WORLD 1 : {WorldCatalog.Get(run.WorldId).DisplayName} — CHAPTER {run.Chapter} / {RunRules.ChapterCount}";
        _title.Text = $"STAGE {run.Chapter}-{run.Stage + 1}  進路選択";
        _hp.Text = $"HP  {hp} / {maxHp}";
        _hp.AddThemeColorOverride("font_color", hp * 10 <= maxHp * 3 ? MenuUi.Warning : MenuUi.Good);
        _shards.Text = run.BonusShards > 0 ? $"シャード  ◆ {shards}（＋このラン {run.BonusShards}）" : $"シャード  ◆ {shards}";
        _map.Build(run, chosenStage2Slot);
        ShowDetail();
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
        if (Visible && _age >= InputDelay && _run.GetRouteNode(slot) is not null && IsBlocked?.Invoke() != true)
        {
            RouteChosen?.Invoke(slot);
        }
    }

    private void Animate() => _panel.Modulate = Colors.White with { A = Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f)) };

    private void AddHeader(Control parent)
    {
        var head = MenuUi.AddRow(parent, 16);
        var titles = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titles.AddThemeConstantOverride("separation", 0);
        head.AddChild(titles);
        _world = MenuUi.AddLabel(titles, "", 15, Faded);
        _title = MenuUi.AddLabel(titles, "", 28, MenuUi.Gold);
        _hp = AddChip(head);
        _shards = AddChip(head);
        _shards.AddThemeColorOverride("font_color", new Color("9fe8ff"));
    }

    private static Label AddChip(Control parent)
    {
        var chip = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        chip.AddThemeStyleboxOverride("panel", CreateBox(8f));
        parent.AddChild(chip);
        return MenuUi.AddLabel(chip, "", 18);
    }

    private static StyleBoxFlat CreateBox(float margin) =>
        MenuUi.CreateStyle(new Color("1f1810"), Bronze with { A = 0.55f }, 1, 8, margin);

    // --- 右側のパネル ---
    /// <summary>マウスの乗ったノードか、なければ選べる先頭のノードを、右上に詳しく出す。</summary>
    private void ShowDetail()
    {
        MenuUi.Clear(_detail);
        if ((_map.Hovered ?? _map.FirstSelectable) is not { } node)
        {
            return;
        }

        var look = NodeLook.Get(node.Kind);
        var style = MenuUi.CreateStyle(look.Color.Darkened(0.84f), look.Color with { A = 0.8f }, 2, 10, 14f);
        _detail.AddThemeStyleboxOverride("panel", style);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 7);
        _detail.AddChild(rows);

        var head = MenuUi.AddRow(rows, 12);
        head.AddChild(new NodeEmblem { Node = node.Kind, Radius = 30f, CustomMinimumSize = new Vector2(60f, 60f), MouseFilter = Control.MouseFilterEnum.Ignore });
        var names = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        names.AddThemeConstantOverride("separation", 0);
        head.AddChild(names);
        MenuUi.AddLabel(names, look.Tag, 14, look.Color);
        MenuUi.AddLabel(names, look.Name, 23);
        if (look.IsDummy)
        {
            MenuUi.AddLabel(rows, "【準備中・ダミー】", 14, MenuUi.Warning);
        }

        MenuUi.AddLabel(rows, look.Description, 15, Parchment);
        rows.AddChild(new HSeparator());
        MenuUi.AddLabel(rows, look.IsDummy ? "仮効果" : "効果", 13, Faded);
        MenuUi.AddParagraph(rows, look.Effect, 16, look.Color.Lightened(0.4f));

        var guide = MenuUi.AddLabel(rows, node.State switch
        {
            RouteNodeState.Selectable => $"クリック / [ {node.Slot + 1} ] キーで決定",
            RouteNodeState.Cleared => "踏破済み",
            RouteNodeState.Skipped => "選ばなかった道",
            _ => "この先の行き先（まだ選べません）",
        }, 15, node.State == RouteNodeState.Selectable ? MenuUi.Gold : Faded);
        guide.HorizontalAlignment = HorizontalAlignment.Center;
        guide.VerticalAlignment = VerticalAlignment.Bottom;
        guide.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    private static void AddLegend(Control parent)
    {
        var panel = new PanelContainer { Name = "Legend" };
        panel.AddThemeStyleboxOverride("panel", CreateBox(10f));
        parent.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 3);
        panel.AddChild(rows);
        MenuUi.AddLabel(rows, "凡例", 15, MenuUi.Gold).HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var kind in LegendKinds)
        {
            var look = NodeLook.Get(kind);
            var row = MenuUi.AddRow(rows, 8);
            row.AddChild(new NodeEmblem { Node = kind, Radius = 13f, CustomMinimumSize = new Vector2(26f, 26f), MouseFilter = Control.MouseFilterEnum.Ignore });
            MenuUi.AddLabel(row, look.ShortName, 14, Parchment).CustomMinimumSize = new Vector2(88f, 0f);
            MenuUi.AddLabel(row, look.Meaning, 13, Faded);
        }
    }
}
