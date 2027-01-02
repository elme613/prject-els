using Godot;

namespace Els.Game.View;

/// <summary>名前と数値を重ねて描く、斜めカットの横長のゲージ。</summary>
public partial class GaugeBar : Control
{
    private const int FontSize = 14;

    private readonly SlantedGauge _gauge = new();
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

    /// <summary>右端へ向けて移っていく色。なければ <see cref="FillColor"/> を少し明るくする。</summary>
    public Color? FillEndColor { get; init; }

    /// <summary>この量ごとに目盛り線を引く。0 なら引かない。</summary>
    public float TickInterval { get; init; }

    public override void _Ready()
    {
        AddChild(_gauge);
        _gauge.SetFill(FillColor, FillEndColor ?? FillColor.Lightened(0.3f));
        ShowRatio();
    }

    public void SetValue(float value, float max)
    {
        // 表示が変わるときだけ描き直す。
        if (Mathf.RoundToInt(value) == Mathf.RoundToInt(_value) && max == _max)
        {
            return;
        }

        _value = value;
        _max = max;
        ShowRatio();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        var margin = SlantedGauge.GetSlant(Size.Y) + 5f;
        var baseline = new Vector2(margin, (Size.Y * 0.5f) + (FontSize * 0.36f));
        var width = Size.X - (margin * 2f);
        HudStyle.DrawText(this, font, baseline, Caption, FontSize, Colors.White);
        HudStyle.DrawText(this, font, baseline, $"{_value:0} / {_max:0}", FontSize, Colors.White, HorizontalAlignment.Right, width);
    }

    private void ShowRatio()
    {
        _gauge.SetRatio(Mathf.Clamp(_value / _max, 0f, 1f));
        _gauge.SetTick(TickInterval / _max);
    }
}
