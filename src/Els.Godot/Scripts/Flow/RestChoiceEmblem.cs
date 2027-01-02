using Godot;

namespace Els.Game.Flow;

/// <summary>焚き火メニューの3択に添える、線と面だけで描いた紋章。</summary>
public partial class RestChoiceEmblem : Control
{
    public enum Kind
    {
        Heal,
        ClassChange,
        SkillUpgrade,
    }

    public Kind Choice { get; init; }

    public Color Tint { get; init; } = Colors.White;

    public override void _Draw()
    {
        var center = Size * 0.5f;
        var light = Tint.Lightened(0.5f);
        DrawCircle(center, 40f, Tint with { A = 0.16f });
        DrawCircle(center, 35f, Tint.Darkened(0.6f));
        DrawArc(center, 35f, 0f, Mathf.Tau, 48, Tint, 2.5f, antialiased: true);
        DrawSetTransform(center);
        switch (Choice)
        {
            case Kind.Heal:
                // 回復の十字。
                DrawRect(new Rect2(-6.5f, -20f, 13f, 40f), light);
                DrawRect(new Rect2(-20f, -6.5f, 40f, 13f), light);
                break;
            case Kind.ClassChange:
                // 重なり合う2つの職業の印。
                DrawColoredPolygon([new(-9f, -19f), new(8f, 0f), new(-9f, 19f), new(-26f, 0f)], Tint);
                DrawColoredPolygon([new(9f, -19f), new(26f, 0f), new(9f, 19f), new(-8f, 0f)], light with { A = 0.85f });
                DrawColoredPolygon([new(0f, -9f), new(8f, 0f), new(0f, 9f), new(-8f, 0f)], Colors.White);
                break;
            default:
                // 上へ重なる2つの矢羽根。
                foreach (var (y, color) in ((float, Color)[])[(6f, Tint), (-9f, light)])
                {
                    DrawColoredPolygon([new(0f, y - 13f), new(21f, y + 5f), new(21f, y + 15f), new(0f, y - 2f)], color);
                    DrawColoredPolygon([new(0f, y - 13f), new(0f, y - 2f), new(-21f, y + 15f), new(-21f, y + 5f)], color);
                }

                break;
        }

        DrawSetTransform(Vector2.Zero);
    }
}
