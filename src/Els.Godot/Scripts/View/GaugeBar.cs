using Godot;

namespace Els.Game.View;

/// <summary>名前と数値を重ねて描く横長のゲージ。</summary>
public partial class GaugeBar : Control
{
    private const int FontSize = 14;

    private float _value;
    private float _max = 1f;
    private string _caption = string.Empty;

    public string Caption
    {
        get => _caption;
        set
        {
            if (_caption != value)
            {
                _caption = value;
                QueueRedraw();
            }
        }
    }

    public Color FillColor { get; init; } = Colors.White;

    /// <summary>この量ごとに目盛り線を引く。0 なら引かない。</summary>
    public float TickInterval { get; init; }

    public void SetValue(float value, float max)
    {
        // 表示が変わるときだけ描き直す。
        if (Mathf.RoundToInt(value) == Mathf.RoundToInt(_value) && max == _max)
        {
            return;
        }

        _value = value;
        _max = max;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.07f, 0.9f));
        var inner = new Rect2(2f, 2f, Size.X - 4f, Size.Y - 4f);
        var fill = inner with { Size = new Vector2(inner.Size.X * Mathf.Clamp(_value / _max, 0f, 1f), inner.Size.Y) };
        DrawRect(fill, FillColor);
        DrawRect(fill with { Size = new Vector2(fill.Size.X, fill.Size.Y * 0.4f) }, new Color(1f, 1f, 1f, 0.22f));
        for (var tick = TickInterval; TickInterval > 0f && tick < _max; tick += TickInterval)
        {
            var x = inner.Position.X + (inner.Size.X * tick / _max);
            DrawLine(new Vector2(x, 2f), new Vector2(x, Size.Y - 2f), new Color(0f, 0f, 0f, 0.7f), 2f);
        }

        var font = GetThemeDefaultFont();
        var baseline = (Size.Y * 0.5f) + (FontSize * 0.36f);
        DrawText(font, new Vector2(8f, baseline), Caption, HorizontalAlignment.Left);
        DrawText(font, new Vector2(8f, baseline), $"{_value:0} / {_max:0}", HorizontalAlignment.Right);
    }

    private void DrawText(Font font, Vector2 position, string text, HorizontalAlignment alignment)
    {
        var width = Size.X - 16f;
        DrawStringOutline(font, position, text, alignment, width, FontSize, 5, new Color(0f, 0f, 0f, 0.85f));
        DrawString(font, position, text, alignment, width, FontSize);
    }
}
