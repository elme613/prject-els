using Els.Game.View;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトルのメニューに使う、すりガラス風のピル型ボタン。選ばれている間はゴールドからシアンへ光り、左にひし形の目印が出る。</summary>
internal sealed partial class TitleMenuButton : Button
{
    private const float Sharpness = 12f;
    private static readonly Color IdleFill = HudStyle.DeepTeal.Lightened(0.08f) with { A = 0.7f };

    private readonly FrostPanel _frost = new(radius: 64f);

    /// <summary>選ばれている度合い（0〜1）と、押し込まれている度合い（0〜1）。</summary>
    private float _glow;
    private float _press;
    private float _time;

    /// <summary>キーかマウスで選ばれているか。</summary>
    public bool IsSelected { get; set; }

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.None;
        AddChild(_frost);
        foreach (var state in (System.ReadOnlySpan<string>)["normal", "hover", "pressed", "hover_pressed", "disabled", "focus"])
        {
            AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        }

        foreach (var state in (System.ReadOnlySpan<string>)["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color"])
        {
            AddThemeColorOverride(state, Colors.White);
        }

        AddThemeFontSizeOverride("font_size", 21);
        AddThemeConstantOverride("outline_size", 4);
        AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.15f, 0.18f, 0.55f));
        _glow = IsSelected ? 1f : 0f;
        ShowGlow();
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var blend = ViewParts.Damp(Sharpness, (float)delta);
        _glow = Mathf.Lerp(_glow, IsSelected ? 1f : 0f, blend);
        _press = Mathf.Lerp(_press, ButtonPressed ? 1f : 0f, blend);
        ShowGlow();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_glow < 0.01f)
        {
            return;
        }

        // 目印は、選ばれると左から滑り込んで、ゆっくり明滅する。
        var center = new Vector2(-24f - (10f * (1f - _glow)), Size.Y * 0.5f);
        var pulse = 0.5f + (0.5f * Mathf.Sin(_time * 3f));
        for (var i = 3; i >= 1; i--)
        {
            HudStyle.FillDiamond(this, center, Vector2.One * (9f + (i * (3f + pulse))), HudStyle.Champagne with { A = 0.13f * _glow });
        }

        HudStyle.DrawFadingLine(this, new Vector2(-2f, center.Y), center + new Vector2(10f, 0f), HudStyle.Champagne with { A = _glow });
        HudStyle.StrokeDiamond(this, center, new Vector2(10f, 10f), HudStyle.Champagne with { A = _glow }, 1.3f);
        HudStyle.FillDiamond(this, center, new Vector2(5.5f, 5.5f), HudStyle.Ivory with { A = _glow });
    }

    /// <summary>選択と押し込みを、色と光だけで見せる。拡縮すると文字が震え、当たりの端でホバーも揺れる。</summary>
    private void ShowGlow()
    {
        var shade = 0.22f * _press;
        _frost.SetFill(
            IdleFill.Lerp(new Color("d9ab72") with { A = 0.88f }, _glow).Darkened(shade),
            IdleFill.Lerp(new Color("22b3c6") with { A = 0.9f }, _glow).Darkened(shade));
        _frost.SetBorder(HudStyle.Aqua.Lerp(HudStyle.Ivory, _glow) with { A = 0.5f + (0.5f * _glow) }, 1.2f + (0.5f * _glow));
        _frost.SetInnerLine(HudStyle.Aqua.Lerp(HudStyle.Ivory, _glow) with { A = 0.28f + (0.22f * _glow) });
        _frost.SetGlow(HudStyle.Champagne with { A = 0.6f * _glow * (1f - (0.5f * _press)) });
    }
}
