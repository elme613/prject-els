using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>スキル枠1つ。キー・アイコン・消費MPと、使えない理由（MP不足・再使用待ち）を表示する。カーソルを合わせると説明が出る。</summary>
public partial class SkillSlotView : Control
{
    /// <summary>技名を1行に収めるために許す、最も小さい文字。</summary>
    private const int MinNameFontSize = 9;

    private static readonly Color Dim = new(0.02f, 0.02f, 0.05f, 0.62f);

    private (bool Enough, int CooldownTenths) _shown = (true, 0);
    private float _cooldownRatio;

    private string _key = string.Empty;

    /// <summary>割り当てキー表示。操作方式の切替で書き換わる。</summary>
    public string Key
    {
        get => _key;
        set
        {
            _key = value;
            QueueRedraw();
        }
    }

    public string SkillName { get; init; } = string.Empty;

    /// <summary>スキルアイコン。なければ技名を文字で出す。</summary>
    public Texture2D? Icon { get; init; }

    public float MpCost { get; init; }

    public int CooldownTicks { get; init; } = 1;

    public Color Accent { get; init; } = Colors.White;

    /// <summary>枠の色（暗転スキルは黄色、通常スキルはオレンジ）。</summary>
    public Color FrameColor { get; init; } = Colors.White;

    public void SetState(float mp, int cooldown)
    {
        var state = (mp >= MpCost, Mathf.CeilToInt(cooldown * 10f / FighterSim.TicksPerSecond));
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        _cooldownRatio = (float)cooldown / CooldownTicks;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var ready = _shown is { Enough: true, CooldownTenths: 0 };
        var area = new Rect2(Vector2.Zero, Size);
        var font = GetThemeDefaultFont();
        DrawRect(area, new Color(0.08f, 0.1f, 0.16f, 0.95f));

        if (Icon is not null)
        {
            // アイコンは潰さず正方形のまま枠いっぱいに敷き、キーとMPはその上に重ねる。
            var side = Mathf.Min(Icon.GetWidth(), Icon.GetHeight());
            var source = new Rect2((Icon.GetWidth() - side) * 0.5f, (Icon.GetHeight() - side) * 0.5f, side, side);
            var iconSide = Mathf.Min(Size.X, Size.Y);
            var iconRect = new Rect2((Size.X - iconSide) * 0.5f, (Size.Y - iconSide) * 0.5f, iconSide, iconSide);
            DrawTextureRectRegion(Icon, iconRect, source);
        }
        else
        {
            DrawRect(area with { Size = new Vector2(Size.X, 20f) }, Accent with { A = 0.55f });
            DrawSkillName(font);
        }

        if (!ready)
        {
            DrawRect(area, Dim);
        }

        if (_shown.CooldownTenths > 0)
        {
            // 残り時間の割合だけ、上から幕を下ろす。
            DrawRect(area with { Size = new Vector2(Size.X, Size.Y * _cooldownRatio) }, new Color(0f, 0f, 0f, 0.45f));
        }

        // キーとMPは、半透明の帯を敷いてアイコンの上に読めるように出す。
        DrawRect(new Rect2(0f, 0f, Size.X, 18f), new Color(0f, 0f, 0f, 0.45f));
        DrawRect(new Rect2(0f, Size.Y - 16f, Size.X, 16f), new Color(0f, 0f, 0f, 0.45f));
        TextAt(font, new Vector2(4f, 14f), $"[{Key}]", 13, Colors.White, HorizontalAlignment.Left);
        TextAt(
            font, new Vector2(0f, Size.Y - 4f), $"MP {MpCost:0}", 11,
            _shown.Enough ? new Color("8fd0ff") : new Color("ff6a5a"), HorizontalAlignment.Center);

        if (_shown.CooldownTenths > 0)
        {
            Text(font, (Size.Y * 0.5f) + 8f, $"{_shown.CooldownTenths * 0.1f:0.0}", 22, new Color("ffe08a"));
        }

        DrawRect(area, ready ? FrameColor : FrameColor.Darkened(0.5f), filled: false, width: 3f);
    }

    /// <summary>技名を描く。1行で小さくなりすぎる長い名前は、2行に分ける。</summary>
    private void DrawSkillName(Font font)
    {
        var width = Size.X - 4f;
        if (SkillName.Length * MinNameFontSize <= width)
        {
            Text(font, 41f, SkillName, Mathf.Min((int)(width / Mathf.Max(SkillName.Length, 1)), 12), Colors.White);
            return;
        }

        // 小書きの文字や長音が行の先頭に来ないよう、区切りを後ろへずらす。
        var half = (SkillName.Length + 1) / 2;
        while (half < SkillName.Length - 1 && "ァィゥェォッャュョー".Contains(SkillName[half]))
        {
            half++;
        }

        var fontSize = Mathf.Min((int)(width / half), 11);
        Text(font, 34f, SkillName[..half], fontSize, Colors.White);
        Text(font, 46f, SkillName[half..], fontSize, Colors.White);
    }

    private void Text(Font font, float baseline, string text, int fontSize, Color color) =>
        TextAt(font, new Vector2(0f, baseline), text, fontSize, color, HorizontalAlignment.Center);

    private void TextAt(Font font, Vector2 position, string text, int fontSize, Color color, HorizontalAlignment alignment)
    {
        DrawStringOutline(font, position, text, alignment, Size.X - position.X, fontSize, 4, new Color(0f, 0f, 0f, 0.8f));
        DrawString(font, position, text, alignment, Size.X - position.X, fontSize, color);
    }
}
