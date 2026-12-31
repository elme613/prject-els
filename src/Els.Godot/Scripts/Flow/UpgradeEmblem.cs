using System;
using Els.Sim;
using Godot;

namespace Els.Game.Flow;

/// <summary>強化カードの種類を示す、線と面だけで描いた紋章。</summary>
public partial class UpgradeEmblem : Control
{
    public UpgradeId Id { get; init; }
    public Color Tint { get; init; }
    public Color Border { get; init; }

    public override void _Draw()
    {
        var center = Size * 0.5f;
        DrawCircle(center, 50f, Border with { A = 0.18f });
        DrawCircle(center, 45f, Tint.Darkened(0.55f));
        DrawArc(center, 45f, 0f, Mathf.Tau, 48, Border, 2.5f, antialiased: true);
        DrawSetTransform(center);
        var ink = Colors.White;
        var accent = Tint.Lightened(0.45f);
        switch (Id)
        {
            case UpgradeId.PowerCrest:
                Fill(ink, (0, -30), (20, -4), (8, -4), (8, 26), (-8, 26), (-8, -4), (-20, -4));
                break;
            case UpgradeId.ManaSpring:
                Fill(ink, (0, -30), (10, -10), (18, 6), (14, 20), (0, 27), (-14, 20), (-18, 6), (-10, -10));
                DrawArc(new Vector2(0f, 8f), 10f, 0.2f, 1.7f, 12, Tint.Darkened(0.3f), 3f, antialiased: true);
                break;
            case UpgradeId.GaleFeather:
                for (var i = 0; i < 3; i++)
                {
                    var y = -16f + (i * 15f);
                    Fill(i == 1 ? ink : accent, (-26 + (i * 5), y + 7), (14, y - 6), (27 - (i * 4), y - 9), (18, y + 4), (-6, y + 8));
                }

                break;
            case UpgradeId.GuardCrystal:
                Fill(ink, (0, -30), (24, -20), (22, 6), (0, 30), (-22, 6), (-24, -20));
                Fill(Tint.Darkened(0.25f), (0, -18), (13, -10), (0, 18), (-13, -10));
                break;
            case UpgradeId.ArmorBreaker:
                Fill(accent, (-4, -26), (-24, -20), (-22, 6), (-4, 26), (-10, 6), (0, 0));
                Fill(ink, (8, -26), (25, -20), (23, 6), (5, 28), (0, 10), (10, 0));
                break;
            case UpgradeId.ComboMastery:
                for (var i = 0; i < 3; i++)
                {
                    var x = -20f + (i * 16f);
                    Fill(i == 2 ? ink : accent, (x - 6, 24), (x + 14, -26), (x + 9, 2), (x + 1, 24));
                }

                break;
            case UpgradeId.VampiricEdge:
                Fill(ink, (0, 26), (-25, 0), (-23, -16), (-10, -21), (0, -11), (10, -21), (23, -16), (25, 0));
                Fill(new Color("e8405f"), (0, 17), (-9, 2), (0, -5), (9, 2));
                break;
            case UpgradeId.SkyWalker:
                Fill(ink, (0, -28), (18, -8), (0, -14), (-18, -8));
                Fill(accent, (0, -8), (18, 12), (0, 6), (-18, 12));
                Fill(ink with { A = 0.55f }, (0, 12), (18, 30), (0, 25), (-18, 30));
                break;
            case UpgradeId.Overdrive:
                Fill(ink, (6, -32), (-18, 4), (-2, 4), (-8, 32), (18, -6), (3, -6));
                break;
            case UpgradeId.IronGreatsword:
                Fill(ink, (0, -34), (8, -24), (7, 10), (-7, 10), (-8, -24));
                Fill(accent, (-19, 10), (19, 10), (19, 16), (-19, 16));
                Fill(accent, (-3, 16), (3, 16), (3, 31), (-3, 31));
                break;
            case UpgradeId.WideSlash:
                DrawArc(new Vector2(-12f, 0f), 34f, -1.15f, 1.15f, 24, ink, 9f, antialiased: true);
                DrawArc(new Vector2(-18f, 0f), 22f, -1f, 1f, 24, accent, 5f, antialiased: true);
                break;
            case UpgradeId.TripleShot:
                foreach (var angle in (ReadOnlySpan<float>)[-0.42f, 0f, 0.42f])
                {
                    DrawArrow(new Vector2(-24f, 0f), angle, 50f, angle == 0f ? ink : accent);
                }

                break;
            case UpgradeId.PiercingPrecision:
                DrawArc(new Vector2(4f, 0f), 20f, 0f, Mathf.Tau, 32, accent, 4f, antialiased: true);
                DrawArrow(new Vector2(-34f, 0f), 0f, 68f, ink);
                break;
            case UpgradeId.TwinFire:
                DrawFlame(new Vector2(-13f, 5f), 0.85f, accent);
                DrawFlame(new Vector2(12f, 0f), 1f, ink);
                break;
            case UpgradeId.DeepMeditation:
                DrawCircle(new Vector2(0f, -20f), 9f, ink);
                Fill(ink, (0, -10), (13, 2), (26, 18), (18, 25), (-18, 25), (-26, 18), (-13, 2));
                DrawArc(Vector2.Zero, 34f, -2.6f, -0.54f, 24, accent, 3f, antialiased: true);
                break;
        }
    }

    private void Fill(Color color, params ReadOnlySpan<(float X, float Y)> points)
    {
        var polygon = new Vector2[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            polygon[i] = new Vector2(points[i].X, points[i].Y);
        }

        DrawColoredPolygon(polygon, color);
        DrawPolyline([.. polygon, polygon[0]], color, 1f, antialiased: true);
    }

    private void DrawArrow(Vector2 from, float angle, float length, Color color)
    {
        var direction = Vector2.FromAngle(angle);
        var tip = from + (direction * length);
        var side = direction.Orthogonal() * 7f;
        DrawLine(from, tip - (direction * 8f), color, 4f, antialiased: true);
        DrawColoredPolygon([tip, tip - (direction * 14f) + side, tip - (direction * 14f) - side], color);
    }

    private void DrawFlame(Vector2 offset, float scale, Color color)
    {
        Vector2[] points = [new(2f, -30f), new(8f, -12f), new(15f, -16f), new(16f, 6f), new(9f, 20f), new(0f, 24f), new(-10f, 20f), new(-16f, 5f), new(-9f, -10f)];
        DrawColoredPolygon(Array.ConvertAll(points, point => (point * scale) + offset), color);
        DrawCircle(offset + new Vector2(0f, 9f * scale), 7f * scale, Tint.Darkened(0.2f));
    }
}
