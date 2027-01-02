using System;
using Godot;
using Godot.Collections;

namespace Els.Game.View;

/// <summary>
/// スキルアイコン1つ。カーソルを合わせると説明が出て、ドラッグして別の枠やアイコンへ落とせる。
/// アイコン画像がなければ技名を文字で出す。
/// </summary>
public partial class SkillIconView : Control
{
    private Texture2D? _icon;
    private bool _selected;
    private bool _locked;
    private bool _hover;

    /// <summary>アイコン画像。なければ null。</summary>
    public Texture2D? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            QueueRedraw();
        }
    }

    /// <summary>アイコンがないときに出す技名。</summary>
    public string FallbackText { get; set; } = string.Empty;

    /// <summary>枠の色。</summary>
    public Color Accent { get; set; } = Colors.White;

    /// <summary>選択中の枠か。</summary>
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            QueueRedraw();
        }
    }

    /// <summary>まだ習得していないスキルか。暗くして鍵を重ね、クリックもドラッグも受け付けない。</summary>
    public bool Locked
    {
        get => _locked;
        set
        {
            _locked = value;
            QueueRedraw();
        }
    }

    /// <summary>ドラッグで運ぶ中身（"kind" と "index" の辞書）。</summary>
    public Dictionary? DragData { get; set; }

    /// <summary>クリックされた。</summary>
    public event Action? Clicked;

    /// <summary>別のアイコンが落とされた。引数は運ばれてきた中身。</summary>
    public event Action<Dictionary>? Dropped;

    public override void _Ready()
    {
        MouseEntered += () =>
        {
            _hover = true;
            QueueRedraw();
        };
        MouseExited += () =>
        {
            _hover = false;
            QueueRedraw();
        };
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!Locked && @event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            Clicked?.Invoke();
        }
    }

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (DragData is null || Locked)
        {
            return default;
        }

        Control preview = Icon is not null
            ? new TextureRect
            {
                Texture = Icon,
                CustomMinimumSize = new Vector2(72f, 72f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                Modulate = new Color(1f, 1f, 1f, 0.85f),
            }
            : new Label { Text = FallbackText };
        SetDragPreview(preview);
        return DragData;
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) =>
        !Locked && data.VariantType == Variant.Type.Dictionary;

    public override void _DropData(Vector2 atPosition, Variant data) =>
        Dropped?.Invoke(data.AsGodotDictionary());

    public override void _Draw()
    {
        var area = new Rect2(Vector2.Zero, Size);
        DrawRect(area, new Color(0.08f, 0.1f, 0.16f, 0.95f));
        if (Icon is not null)
        {
            // 正方形に切り取って枠いっぱいに敷く。
            var side = Mathf.Min(Icon.GetWidth(), Icon.GetHeight());
            var source = new Rect2((Icon.GetWidth() - side) * 0.5f, (Icon.GetHeight() - side) * 0.5f, side, side);
            DrawTextureRectRegion(Icon, area.Grow(-3f), source);
        }
        else
        {
            var font = GetThemeDefaultFont();
            DrawMultilineString(
                font, new Vector2(2f, Size.Y * 0.42f), FallbackText,
                HorizontalAlignment.Center, Size.X - 4f, 14, -1, Colors.White);
        }

        if (Locked)
        {
            DrawRect(area, new Color(0.03f, 0.04f, 0.08f, 0.76f));
            DrawLock(area.GetCenter());
            DrawRect(area, new Color(0.45f, 0.5f, 0.6f, 0.7f), filled: false, width: 2f);
            return;
        }

        var border = Selected ? new Color("ffd166") : _hover ? Colors.White : Accent;
        DrawRect(area, border, filled: false, width: Selected || _hover ? 3f : 2f);
    }

    /// <summary>未習得を示す錠前を描く。</summary>
    private void DrawLock(Vector2 center)
    {
        var color = new Color("c9d3e2");
        DrawArc(center + new Vector2(0f, -5f), 9f, Mathf.Pi, Mathf.Tau, 20, color, 4f, antialiased: true);
        DrawRect(new Rect2(center.X - 14f, center.Y - 5f, 28f, 21f), color);
        DrawCircle(center + new Vector2(0f, 4f), 3.5f, new Color(0.08f, 0.1f, 0.16f));
    }
}
