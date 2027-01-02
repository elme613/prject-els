using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>休憩マップと、1-1 の前の準備エリアに滞在している間、画面の下に出す小さな操作バー。</summary>
public partial class RestCampBar : CanvasLayer
{
    /// <summary>戦闘のHUDより手前、選択画面より奥に出す。</summary>
    private const int BarLayer = 20;
    private const float BottomMargin = 16f;

    private Label _status = null!;
    private Label _guide = null!;
    private Button _depart = null!;
    private Button _title = null!;

    public event Action? MenuRequested;

    /// <summary>「次のステージへ進む」か「1-1 へ出撃！」が押された。</summary>
    public event Action? DepartRequested;

    /// <summary>準備エリアの「タイトルへ」が押された。受け取る側がなければ、ボタンを出さない。</summary>
    public event Action? TitleRequested;

    /// <summary>手前の画面が開いていて、操作を受け付けないか。</summary>
    public Func<bool>? IsBlocked { get; set; }

    public override void _Ready()
    {
        Layer = BarLayer;
        Visible = false;
        var look = NodeLook.Get(NodeKind.Rest);
        var anchor = new VBoxContainer { Name = "Anchor", MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        AddChild(anchor);
        anchor.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        anchor.OffsetBottom = -BottomMargin;
        var panel = new PanelContainer { Name = "Bar", SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        panel.AddThemeStyleboxOverride("panel", MenuUi.CreateStyle(new Color(0.035f, 0.055f, 0.11f, 0.86f), look.Color with { A = 0.7f }, 2, 12, 10f));
        anchor.AddChild(panel);
        var row = MenuUi.AddRow(panel, 14);
        row.AddChild(new NodeEmblem { Node = NodeKind.Rest, Radius = 21f, CustomMinimumSize = new Vector2(42f, 42f), MouseFilter = Control.MouseFilterEnum.Ignore });
        var texts = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        texts.AddThemeConstantOverride("separation", 0);
        row.AddChild(texts);
        _status = MenuUi.AddLabel(texts, "", 16, look.Color.Lightened(0.35f));
        _guide = MenuUi.AddLabel(texts, "", 13, MenuUi.Hint);
        MenuUi.AddButton(row, "焚き火メニュー", 17, new Vector2(168f, 44f), new Color("e0813a"), () => Request(MenuRequested));
        _depart = MenuUi.AddButton(row, "次のステージへ進む", 17, new Vector2(204f, 44f), look.Color.Darkened(0.2f), () => Request(DepartRequested));
        _title = MenuUi.AddButton(row, "タイトルへ", 17, new Vector2(116f, 44f), new Color("5f6b80"), () => Request(TitleRequested));
    }

    public void Open(in RunState run)
    {
        _status.Text = run.CanUseRestAction ? $"STAGE {run.StageLabel}  休憩行動：あと 1 回" : $"STAGE {run.StageLabel}  休憩行動済み";
        _guide.Text = run.CanUseRestAction ? "回復・転職・スキル強化から1つ選べます" : "奥のカカシで、自由に試し撃ちできます";
        _guide.Visible = true;
        _depart.Text = "次のステージへ進む";
        _title.Visible = false;
        Visible = true;
    }

    /// <summary>1-1 の前の準備エリア用の案内とボタンで開く。</summary>
    public void OpenPrep()
    {
        _status.Text = "準備エリア（1-1 前） — 焚き火で職業・着せ替え・成長の準備ができます";
        _guide.Visible = false;
        _depart.Text = "1-1 へ出撃！";
        _title.Visible = TitleRequested is not null;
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
