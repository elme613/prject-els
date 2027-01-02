using Godot;

namespace Els.Game.View;

/// <summary>戦闘HUDとタイトルで揃える、色・文字・飾りの描き方。明るい森の上に直接載せても読めるよう、文字には細い縁と影を付ける。</summary>
internal static class HudStyle
{
    public static readonly Color Champagne = new("f0dcae");
    public static readonly Color Ivory = new("fbf6e8");
    public static readonly Color Aqua = new("9fdcdc");
    public static readonly Color Coral = new("ff9a86");

    /// <summary>枠の下地。透かして使う。</summary>
    public static readonly Color DeepTeal = new("143640");

    private static readonly Color Ink = new(0.02f, 0.09f, 0.11f);

    /// <summary>細い縁と、下へ落ちる影の付いた文字を描く。</summary>
    public static void DrawText(
        CanvasItem canvas, Font font, Vector2 baseline, string text, int size, Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Left, float width = -1f)
    {
        canvas.DrawStringOutline(font, baseline + new Vector2(0f, 1.5f), text, alignment, width, size, 5, Ink with { A = 0.28f * color.A });
        canvas.DrawStringOutline(font, baseline, text, alignment, width, size, 3, Ink with { A = 0.72f * color.A });
        canvas.DrawString(font, baseline, text, alignment, width, size, color);
    }

    /// <summary><see cref="DrawText"/> と同じ見た目を、ラベルに付ける。</summary>
    public static void ApplyText(Label label, int size, Color color)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeConstantOverride("outline_size", 3);
        label.AddThemeColorOverride("font_outline_color", Ink with { A = 0.72f });
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        label.AddThemeConstantOverride("shadow_outline_size", 5);
        label.AddThemeColorOverride("font_shadow_color", Ink with { A = 0.3f });
    }

    /// <summary>半透明の地に細い線を回した、ピル型の枠。</summary>
    public static StyleBoxFlat CreatePill(Color accent, float horizontalMargin = 11f, float verticalMargin = 2f)
    {
        var style = new StyleBoxFlat
        {
            BgColor = DeepTeal.Lerp(accent, 0.1f) with { A = 0.72f }, BorderColor = accent with { A = 0.85f }, AntiAliasingSize = 0.8f,
            ContentMarginLeft = horizontalMargin, ContentMarginRight = horizontalMargin, ContentMarginTop = verticalMargin, ContentMarginBottom = verticalMargin,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(32);
        return style;
    }

    /// <summary>縦長にもできる、ひし形を塗る。</summary>
    public static void FillDiamond(CanvasItem canvas, Vector2 center, Vector2 radius, Color color) =>
        canvas.DrawColoredPolygon([center - new Vector2(0f, radius.Y), center + new Vector2(radius.X, 0f), center + new Vector2(0f, radius.Y), center - new Vector2(radius.X, 0f)], color);

    public static void StrokeDiamond(CanvasItem canvas, Vector2 center, Vector2 radius, Color color, float width)
    {
        var top = center - new Vector2(0f, radius.Y);
        canvas.DrawPolyline([top, center + new Vector2(radius.X, 0f), center + new Vector2(0f, radius.Y), center - new Vector2(radius.X, 0f), top], color, width, antialiased: true);
    }

    /// <summary>中央にひし形を置き、左右へ薄れていく水平の飾り線。</summary>
    public static void DrawDivider(CanvasItem canvas, Vector2 center, float halfWidth, Color color, float diamond = 5f, float lineWidth = 1.2f)
    {
        foreach (var side in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            DrawFadingLine(canvas, center + new Vector2(side * (diamond + 5f), 0f), center + new Vector2(side * halfWidth, 0f), color, lineWidth);
        }

        StrokeDiamond(canvas, center + Vector2.Down, Vector2.One * diamond, Ink with { A = 0.35f * color.A }, lineWidth + 1f);
        StrokeDiamond(canvas, center, Vector2.One * diamond, color, lineWidth);
    }

    /// <summary>始点では濃く、終点で消える線。明るい背景でも見えるよう、すぐ下に影を添える。</summary>
    public static void DrawFadingLine(CanvasItem canvas, Vector2 from, Vector2 to, Color color, float width = 1.2f)
    {
        var middle = from.Lerp(to, 0.5f);
        var ink = Ink with { A = 0.35f * color.A };
        canvas.DrawPolylineColors([from + Vector2.Down, middle + Vector2.Down, to + Vector2.Down], [ink, ink with { A = ink.A * 0.7f }, ink with { A = 0f }], width + 0.6f, antialiased: true);
        canvas.DrawPolylineColors([from, middle, to], [color, color with { A = color.A * 0.8f }, color with { A = 0f }], width, antialiased: true);
    }
}
