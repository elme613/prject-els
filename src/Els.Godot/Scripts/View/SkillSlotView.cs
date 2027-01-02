using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>スキル枠1つ。キー・アイコン・消費MPと、使えない理由（MP不足・再使用待ち）を表示する。カーソルを合わせると説明が出る。</summary>
public partial class SkillSlotView : Control
{
    /// <summary>技名を1行に収めるために許す、最も小さい文字。</summary>
    private const int MinNameFontSize = 9;

    private const float Radius = 5f;

    /// <summary>アイコンの絵の、暗い地の色だけを透かす。枠のすりガラスに絵だけが載って見える。</summary>
    private const string IconCode = """
        shader_type canvas_item;

        uniform float dim = 0.0;

        void fragment() {
            // 縮小で輪郭がぎざぎざにならないよう、1画素ぶんの範囲を平均する。
            vec2 step_x = dFdx(UV) / 4.0;
            vec2 step_y = dFdy(UV) / 4.0;
            vec4 sum = vec4(0.0);
            for (int x = 0; x < 4; x++) {
                for (int y = 0; y < 4; y++) {
                    vec4 art = texture(TEXTURE, UV + step_x * (float(x) - 1.5) + step_y * (float(y) - 1.5));
                    float alpha = art.a * smoothstep(0.24, 0.42, max(art.r, max(art.g, art.b)));
                    sum += vec4(art.rgb * alpha, alpha);
                }
            }

            vec3 color = sum.rgb / max(sum.a, 0.0001);
            color = mix(color, vec3(dot(color, vec3(0.3, 0.59, 0.11))) + 0.06, dim * 0.6);
            COLOR = vec4(color, sum.a / 16.0 * (1.0 - dim * 0.3));
        }
        """;

    private static Shader? _iconShader;

    private readonly FrostPanel _frost = new(Radius);
    private readonly ShaderMaterial _iconMaterial = new() { Shader = _iconShader ??= new Shader { Code = IconCode } };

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

    /// <summary>ラン中の、まだスキルの入っていない枠か。キーだけを薄く出す。</summary>
    public bool IsEmpty { get; init; }

    public string SkillName { get; init; } = string.Empty;

    /// <summary>スキルアイコン。なければ技名を文字で出す。</summary>
    public Texture2D? Icon { get; init; }

    public float MpCost { get; init; }

    public int CooldownTicks { get; init; } = 1;

    /// <summary>休憩マップで上げた強化レベル。1以上なら金色のバッジを出す。</summary>
    public int UpgradeLevel { get; init; }

    public Color Accent { get; init; } = Colors.White;

    /// <summary>枠の色（暗転スキルはシャンパンゴールド、通常スキルは淡い水色）。</summary>
    public Color FrameColor { get; init; } = Colors.White;

    public override void _Ready()
    {
        AddChild(_frost);
        _frost.SetFill(HudStyle.DeepTeal with { A = 0.74f }, HudStyle.DeepTeal.Lightened(0.06f) with { A = 0.66f });
        if (Icon is not null)
        {
            var icon = new TextureRect
            {
                Name = "Icon", Texture = Icon, Material = _iconMaterial, ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            };
            AddChild(icon);
            icon.SetAnchorsPreset(LayoutPreset.FullRect);

            // 下の消費MPに絵がかからないよう、少し上へ寄せる。
            (icon.OffsetLeft, icon.OffsetTop, icon.OffsetRight, icon.OffsetBottom) = (4f, 1f, -4f, -7f);
        }

        ShowState();
    }

    public void SetState(float mp, int cooldown)
    {
        if (IsEmpty)
        {
            return;
        }

        var state = (mp >= MpCost, Mathf.CeilToInt(cooldown * 10f / FighterSim.TicksPerSecond));
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        _cooldownRatio = (float)cooldown / CooldownTicks;
        ShowState();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        if (IsEmpty)
        {
            HudStyle.DrawText(this, font, new Vector2(5f, 15f), $"[{Key}]", 12, HudStyle.Champagne with { A = 0.5f });
            HudStyle.DrawText(this, font, new Vector2(0f, (Size.Y * 0.5f) + 10f), "空き", 13, Colors.White with { A = 0.5f }, HorizontalAlignment.Center, Size.X);
            return;
        }

        var cooling = _shown.CooldownTenths > 0;
        if (Icon is null)
        {
            DrawRect(new Rect2(Radius, 20f, Size.X - (Radius * 2f), 1f), Accent with { A = 0.7f });
            DrawSkillName(font);
        }

        if (cooling)
        {
            // 残り時間の割合だけ、上から幕を下ろす。
            var inner = new Rect2(2f, 2f, Size.X - 4f, (Size.Y - 4f) * _cooldownRatio);
            DrawRect(inner, new Color(0.02f, 0.07f, 0.09f, 0.55f));
            DrawRect(new Rect2(2f, inner.End.Y - 1f, inner.Size.X, 1f), HudStyle.Aqua with { A = 0.8f });
        }

        HudStyle.DrawText(this, font, new Vector2(5f, 15f), $"[{Key}]", 12, cooling ? HudStyle.Champagne with { A = 0.7f } : HudStyle.Champagne);
        HudStyle.DrawText(
            this, font, new Vector2(0f, Size.Y - 5f), $"MP {MpCost:0}", 12, _shown.Enough ? Colors.White : HudStyle.Coral, HorizontalAlignment.Center, Size.X);
        if (cooling)
        {
            HudStyle.DrawText(this, font, new Vector2(0f, (Size.Y * 0.5f) + 8f), $"{_shown.CooldownTenths * 0.1f:0.0}", 21, HudStyle.Ivory, HorizontalAlignment.Center, Size.X);
        }

        if (UpgradeLevel > 0)
        {
            DrawUpgradeBadge(font);
        }
    }

    /// <summary>右上の角に、強化レベルの金色のバッジを描く。</summary>
    private void DrawUpgradeBadge(Font font)
    {
        var badge = new Rect2(Size.X - 23f, -3f, 26f, 17f);
        DrawRect(badge.Grow(1.5f), new Color("5a3a08"));
        DrawRect(badge, new Color("ffd45a"));
        DrawString(font, badge.Position + new Vector2(0f, 13f), $"+{UpgradeLevel}", HorizontalAlignment.Center, badge.Size.X, 13, new Color("3a2200"));
    }

    /// <summary>使えるなら枠を光らせ、使えなければ枠と絵を沈ませる。</summary>
    private void ShowState()
    {
        var ready = !IsEmpty && _shown is { Enough: true, CooldownTenths: 0 };
        _frost.SetBorder(ready ? FrameColor : (_shown.Enough ? HudStyle.Aqua : HudStyle.Coral) with { A = 0.45f }, ready ? 1.5f : 1.1f);
        _frost.SetGlow(FrameColor with { A = ready ? 0.3f : 0f });
        _iconMaterial.SetShaderParameter("dim", ready ? 0f : 1f);
    }

    /// <summary>技名を描く。1行で小さくなりすぎる長い名前は、2行に分ける。</summary>
    private void DrawSkillName(Font font)
    {
        var width = Size.X - 4f;
        if (SkillName.Length * MinNameFontSize <= width)
        {
            DrawName(font, 41f, SkillName, Mathf.Min((int)(width / Mathf.Max(SkillName.Length, 1)), 12));
            return;
        }

        // 小書きの文字や長音が行の先頭に来ないよう、区切りを後ろへずらす。
        var half = (SkillName.Length + 1) / 2;
        while (half < SkillName.Length - 1 && "ァィゥェォッャュョー".Contains(SkillName[half]))
        {
            half++;
        }

        var fontSize = Mathf.Min((int)(width / half), 11);
        DrawName(font, 34f, SkillName[..half], fontSize);
        DrawName(font, 46f, SkillName[half..], fontSize);
    }

    private void DrawName(Font font, float baseline, string text, int fontSize) =>
        HudStyle.DrawText(this, font, new Vector2(0f, baseline), text, fontSize, Colors.White, HorizontalAlignment.Center, Size.X);
}
