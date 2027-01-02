using System;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>ショップに滞在している間、画面の下に出す小さな操作バー。</summary>
public partial class ShopAreaBar : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、選択画面より奥に出す。</summary>
    private const int BarLayer = 20;
    private const float BottomMargin = 16f;

    private PanelContainer _panel = null!;
    private Label _status = null!;
    private Label _coins = null!;

    public event Action? MenuRequested;

    /// <summary>「次のステージへ進む」が押された。</summary>
    public event Action? DepartRequested;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = BarLayer;
        Visible = false;
        var look = NodeLook.Get(NodeKind.Shop);
        var anchor = new VBoxContainer { Name = "Anchor", MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        AddChild(anchor);
        anchor.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        anchor.OffsetBottom = -BottomMargin;
        _panel = new PanelContainer { Name = "Bar", SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        anchor.AddChild(_panel);
        var row = MenuUi.AddRow(_panel, 14);
        row.AddChild(new NodeEmblem { Node = NodeKind.Shop, Radius = 21f, CustomMinimumSize = new Vector2(42f, 42f), MouseFilter = Control.MouseFilterEnum.Ignore });
        var texts = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        texts.AddThemeConstantOverride("separation", 0);
        row.AddChild(texts);
        _status = MenuUi.AddLabel(texts, "", 16);
        var coins = MenuUi.AddRow(texts, 5);
        MenuUi.AddLabel(coins, "所持コイン", 14, CoinIcon.TextColor);
        coins.AddChild(CoinIcon.Create(15f));
        _coins = MenuUi.AddLabel(coins, "", 14, CoinIcon.TextColor);
        MenuUi.AddButton(row, "ショップを開く", 17, new Vector2(168f, 44f), look.Color.Darkened(0.15f), () => Request(MenuRequested));
        MenuUi.AddButton(row, "次のステージへ進む", 17, new Vector2(204f, 44f), new Color("5b8fc9"), () => Request(DepartRequested));
    }

    public void Open(in RunState run)
    {
        var look = ShopLook.Get(ShopCatalog.GetTimeOfDay(run.Chapter));
        _status.Text = $"STAGE {run.StageLabel}  {look.Label}";
        _status.AddThemeColorOverride("font_color", look.Color.Lightened(0.35f));
        _coins.Text = run.Coins.ToString();
        _panel.AddThemeStyleboxOverride("panel", MenuUi.CreateStyle(new Color(0.035f, 0.055f, 0.11f, 0.86f), look.Color with { A = 0.7f }, 2, 12, 10f));
        Visible = true;
    }

    public void Close() => Visible = false;

    private void Request(Action? action)
    {
        if (Visible && IsBlocked?.Invoke() != true)
        {
            action?.Invoke();
        }
    }
}
