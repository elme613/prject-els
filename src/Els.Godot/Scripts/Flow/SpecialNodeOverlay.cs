using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>休憩・イベント・ショップに入ったときに開く、仮の画面。先へ進む操作は <see cref="Completed"/> で伝えるだけで、ランの状態は変えない。</summary>
public partial class SpecialNodeOverlay : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、オプションやロビーより奥に出す。</summary>
    private const int NodeLayer = 30;

    /// <summary>連打中の誤操作を防ぐため、開いてから進めるようになるまでの秒数。</summary>
    private const float InputDelay = 0.3f;
    private const float FadeSeconds = 0.25f;

    private CenterContainer _center = null!;
    private float _age;

    /// <summary>「次のステージへ進む」が押された。</summary>
    public event Action? Completed;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = NodeLayer;
        Visible = false;
        var (_, rows) = MenuUi.AddCenteredOverlay(this, 0.55f);
        _center = (CenterContainer)rows.GetParent();
        rows.QueueFree();
    }

    /// <param name="hp">今のHP。</param>
    /// <param name="shards">持ち帰り済みの遺跡シャード。このランのイベントで得た分は含まない。</param>
    public void Open(in RunState run, int hp, int maxHp, int shards)
    {
        _age = 0f;
        Visible = true;
        MenuUi.Clear(_center);
        var look = NodeLook.Get(run.Node);
        var panel = new PanelContainer { Name = "Panel", CustomMinimumSize = new Vector2(620f, 0f) };
        var style = MenuUi.CreateStyle(look.Color.Darkened(0.84f) with { A = 0.97f }, look.Color, 3, 16, 24f);
        style.ShadowColor = look.Color with { A = 0.28f };
        style.ShadowSize = 18;
        panel.AddThemeStyleboxOverride("panel", style);
        _center.AddChild(panel);
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 12);
        panel.AddChild(rows);

        AddCentered(rows, $"STAGE {run.StageLabel}", 16, look.Color);
        AddCentered(rows, look.Name, 34, Colors.White, 8);
        AddCentered(rows, "【ダミーマップ / 今後実装予定】", 17, MenuUi.Warning);
        rows.AddChild(new NodeEmblem { Node = run.Node, CustomMinimumSize = new Vector2(0f, 108f), MouseFilter = Control.MouseFilterEnum.Ignore });
        AddCentered(rows, look.Description.Replace("\n", ""), 16, new Color("dfe7f2"));

        var card = MenuUi.AddCard(rows, 8);
        AddStat(card, "現在のHP", $"{hp} / {maxHp}");
        AddStat(card, "所持シャード", run.BonusShards > 0 ? $"◆ {shards}（＋このラン {run.BonusShards}）" : $"◆ {shards}");
        card.AddChild(new HSeparator());
        AddStat(card, "仮効果", look.Effect, look.Color.Lightened(0.35f));
        AddStat(card, "", run.Node switch
        {
            NodeKind.Rest => $"進むと HP {hp} → {Math.Min(hp + (maxHp * RunRules.RestHealPercent / 100), maxHp)}",
            NodeKind.Event => $"進むと、ラン終了時の報酬に ◆ {RunRules.EventShards} を加算",
            _ => "まだ何も購入できません",
        }, MenuUi.Hint);

        var next = MenuUi.AddButton(rows, "次のステージへ進む", 22, new Vector2(320f, 58f), look.Color.Darkened(0.15f), Complete);
        next.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        AddCentered(rows, "[ Enter ] / [ Space ]", 14, MenuUi.Hint);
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
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Enter or Key.KpEnter or Key.Space }
            && IsBlocked?.Invoke() != true)
        {
            GetViewport().SetInputAsHandled();
            Complete();
        }
    }

    private void Complete()
    {
        if (Visible && _age >= InputDelay && IsBlocked?.Invoke() != true)
        {
            Completed?.Invoke();
        }
    }

    private void Animate() => _center.Modulate = Colors.White with { A = Mathf.SmoothStep(0f, 1f, Mathf.Min(_age / FadeSeconds, 1f)) };

    private static void AddCentered(Control parent, string text, int size, Color color, int outline = 0) =>
        MenuUi.AddLabel(parent, text, size, color, outline).HorizontalAlignment = HorizontalAlignment.Center;

    private static void AddStat(Control parent, string name, string value, Color? color = null)
    {
        var row = MenuUi.AddRow(parent);
        MenuUi.AddLabel(row, name, 16, MenuUi.Hint).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        MenuUi.AddLabel(row, value, 17, color);
    }
}
