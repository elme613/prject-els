using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>職業の枠1つ。紋章と職業名を表示し、空なら点線の枠に「未転職」と出す。カーソルを合わせると説明が出る。</summary>
public partial class JobSlotView : Control
{
    private const float Radius = 5f;
    private const float EmblemRadius = 15f;
    private const float TextX = 43f;

    private readonly FrostPanel _frost = new(Radius);
    private WeaponKind? _weapon;

    /// <summary>職業名の上に小さく出す、枠の名前。</summary>
    public string Caption { get; init; } = string.Empty;

    public override void _Ready()
    {
        AddChild(_frost);
        ShowFrame();
    }

    /// <param name="weapon">職業の武器。null なら空き枠にする。</param>
    public void SetJob(WeaponKind? weapon, string tooltip)
    {
        _weapon = weapon;
        TooltipText = tooltip;
        ShowFrame();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        var center = new Vector2(23f, Size.Y * 0.5f);
        HudStyle.DrawText(this, font, new Vector2(TextX, 15f), Caption, 10, HudStyle.Aqua with { A = _weapon is null ? 0.85f : 1f });
        if (_weapon is not { } weapon)
        {
            var faint = HudStyle.Aqua with { A = 0.75f };
            DrawDashedFrame(faint);
            DrawLine(center - new Vector2(6f, 0f), center + new Vector2(6f, 0f), faint, 1.5f, antialiased: true);
            DrawLine(center - new Vector2(0f, 6f), center + new Vector2(0f, 6f), faint, 1.5f, antialiased: true);
            HudStyle.DrawText(this, font, new Vector2(TextX, 33f), "未転職", 14, HudStyle.Ivory with { A = 0.85f });
            return;
        }

        var tint = GetColor(weapon);
        DrawCircle(center, EmblemRadius, tint.Darkened(0.6f), filled: true, antialiased: true);
        DrawArc(center, EmblemRadius, 0f, Mathf.Tau, 40, tint, 1.5f, antialiased: true);
        DrawSetTransform(center, Mathf.Pi * 0.25f);
        DrawWeapon(weapon, tint.Lightened(0.35f));
        DrawSetTransform(Vector2.Zero);
        HudStyle.DrawText(this, font, new Vector2(TextX, 33f), ViewParts.GetWeaponName(weapon), 15, Colors.White);
    }

    private static Color GetColor(WeaponKind weapon) => weapon switch
    {
        WeaponKind.Bow => new Color("7fd88a"),
        WeaponKind.Staff => new Color("b99cff"),
        _ => new Color("ffb27a"),
    };

    /// <summary>円の中心を原点に、上向きの武器を描く。</summary>
    private void DrawWeapon(WeaponKind weapon, Color accent)
    {
        var ink = Colors.White;
        switch (weapon)
        {
            case WeaponKind.Bow:
                DrawArc(new Vector2(0f, 3f), 10f, -Mathf.Pi, 0f, 20, accent, 2.2f, antialiased: true);
                DrawLine(new Vector2(-10f, 3f), new Vector2(10f, 3f), accent, 1f, antialiased: true);
                DrawLine(new Vector2(0f, 10f), new Vector2(0f, -8f), ink, 1.6f, antialiased: true);
                DrawColoredPolygon([new(0f, -13f), new(3.5f, -7f), new(-3.5f, -7f)], ink);
                break;
            case WeaponKind.Staff:
                DrawLine(new Vector2(0f, 12f), new Vector2(0f, -3f), ink, 2.2f, antialiased: true);
                DrawArc(new Vector2(0f, -6f), 5.5f, -0.25f * Mathf.Pi, 1.25f * Mathf.Pi, 18, ink, 1.6f, antialiased: true);
                HudStyle.FillDiamond(this, new Vector2(0f, -7.5f), new Vector2(3f, 4f), accent);
                break;
            default:
                DrawColoredPolygon([new(0f, -13f), new(3f, -9f), new(2.6f, 4f), new(-2.6f, 4f), new(-3f, -9f)], ink);
                DrawLine(new Vector2(-7f, 5f), new Vector2(7f, 5f), accent, 2.4f, antialiased: true);
                DrawLine(new Vector2(0f, 6f), new Vector2(0f, 12f), accent, 2.2f, antialiased: true);
                break;
        }
    }

    private void DrawDashedFrame(Color color)
    {
        var frame = new Rect2(Vector2.Zero, Size).Grow(-1f);
        var (left, top, right, bottom) = (frame.Position.X, frame.Position.Y, frame.End.X, frame.End.Y);
        DrawDashedLine(new Vector2(left + Radius, top), new Vector2(right - Radius, top), color, 1.2f, 5f);
        DrawDashedLine(new Vector2(left + Radius, bottom), new Vector2(right - Radius, bottom), color, 1.2f, 5f);
        DrawDashedLine(new Vector2(left, top + Radius), new Vector2(left, bottom - Radius), color, 1.2f, 5f);
        DrawDashedLine(new Vector2(right, top + Radius), new Vector2(right, bottom - Radius), color, 1.2f, 5f);
    }

    /// <summary>空き枠は地を薄くして縁を消し、点線に任せる。</summary>
    private void ShowFrame()
    {
        var strength = _weapon is null ? 0.75f : 1f;
        _frost.SetFill(HudStyle.DeepTeal with { A = 0.74f * strength }, HudStyle.DeepTeal.Lightened(0.06f) with { A = 0.66f * strength });
        _frost.SetBorder(HudStyle.Aqua with { A = _weapon is null ? 0f : 0.85f }, 1.2f);
    }
}
