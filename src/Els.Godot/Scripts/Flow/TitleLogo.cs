using Els.Game.View;
using Godot;

namespace Els.Game.Flow;

/// <summary>タイトルのロゴ。副題・飾り線・「PROJECT ◆ ELS」・下の幾何学模様を、中心をそろえて描く。</summary>
internal sealed partial class TitleLogo : Control
{
    private const string Subtitle = "森の遺跡ローグライトアクション";

    /// <summary>副題・ロゴの文字の下端と、各飾り線の高さ。</summary>
    private const float TopLineY = 8f;
    private const float SubtitleY = 42f;
    private const float MiddleLineY = 62f;
    private const float LogoY = 146f;
    private const float OrnamentY = 170f;

    /// <summary>頭文字と、続く小さな大文字の大きさ。</summary>
    private const int InitialSize = 75;
    private const int SmallCapSize = 60;

    /// <summary>結晶を置くために、2つの単語の間に空ける幅。</summary>
    private const float CrystalGap = 42f;

    private Font _serif = null!;
    private FontVariation _spaced = null!;
    private float _crystalX;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _serif = new FontVariation
        {
            BaseFont = new SystemFont
            {
                FontNames = ["Palatino Linotype", "Book Antiqua", "Constantia", "Georgia", "Times New Roman"], FontWeight = 400,
                Antialiasing = TextServer.FontAntialiasing.Gray, SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
            },
            SpacingGlyph = 1,
        };
        _spaced = new FontVariation { BaseFont = GetThemeDefaultFont(), SpacingGlyph = 2 };

        var width = Measure("P", "ROJECT") + CrystalGap + Measure("E", "LS");
        var left = (Size.X - width) * 0.5f;
        var right = left + Measure("P", "ROJECT") + CrystalGap;
        _crystalX = right - (CrystalGap * 0.5f);
        AddChild(new Letters { Name = "Letters", Font = _serif, Words = [(left, "P", "ROJECT"), (right, "E", "LS")], MouseFilter = MouseFilterEnum.Ignore });
        AddChild(new Crystal { Name = "Crystal", Position = new Vector2(_crystalX, LogoY - 23f), MouseFilter = MouseFilterEnum.Ignore });
    }

    public override void _Draw()
    {
        var center = Size.X * 0.5f;
        HudStyle.DrawDivider(this, new Vector2(center, TopLineY), 130f, HudStyle.Champagne with { A = 0.85f }, 3.5f);
        HudStyle.DrawText(this, _spaced, new Vector2(0f, SubtitleY), Subtitle, 21, HudStyle.Ivory, HorizontalAlignment.Center, Size.X);
        HudStyle.DrawDivider(this, new Vector2(center, MiddleLineY), 195f, HudStyle.Champagne);
        DrawOrnament(new Vector2(center, OrnamentY));
    }

    private float Measure(string initial, string rest) =>
        _serif.GetStringSize(initial, HorizontalAlignment.Left, -1f, InitialSize).X + _serif.GetStringSize(rest, HorizontalAlignment.Left, -1f, SmallCapSize).X;

    /// <summary>ロゴを受ける、二重の山形と左右へ伸びる線。</summary>
    private void DrawOrnament(Vector2 center)
    {
        var gold = HudStyle.Champagne;
        var ink = new Color(0.02f, 0.09f, 0.11f, 0.3f);
        foreach (var (half, drop, alpha) in (System.ReadOnlySpan<(float, float, float)>)[(64f, 28f, 1f), (50f, 19f, 0.7f)])
        {
            var offset = 28f - drop - (drop < 28f ? 3f : 0f);
            var y = center.Y + (drop < 28f ? 6f : 0f);
            Vector2[] chevron = [new(center.X - half, y), new(center.X - drop - 2f, y), new(center.X, y + drop), new(center.X + drop + 2f, y), new(center.X + half, y)];
            DrawPolyline(System.Array.ConvertAll(chevron, point => point + Vector2.Down), ink with { A = ink.A * alpha }, 2f, antialiased: true);
            DrawPolyline(chevron, gold with { A = alpha }, 1.3f, antialiased: true);
            foreach (var side in (System.ReadOnlySpan<float>)[-1f, 1f])
            {
                HudStyle.DrawFadingLine(this, new Vector2(center.X + (side * half), y), new Vector2(center.X + (side * (210f - offset)), y), gold with { A = alpha });
            }
        }

        var gem = center + new Vector2(0f, 8f);
        HudStyle.FillDiamond(this, gem, new Vector2(5f, 6.5f), HudStyle.Aqua with { A = 0.75f });
        HudStyle.StrokeDiamond(this, gem, new Vector2(7f, 9f), HudStyle.Ivory, 1.2f);
    }

    /// <summary>白から下へシャンパンゴールドに移る、ロゴの文字。</summary>
    private sealed partial class Letters : Control
    {
        private const string Code = """
            shader_type canvas_item;

            uniform float top;
            uniform float bottom;
            varying float height;

            void vertex() {
                height = (VERTEX.y - top) / (bottom - top);
            }

            void fragment() {
                vec3 warm = mix(vec3(1.0), vec3(0.96, 0.86, 0.66), smoothstep(0.3, 1.0, height));
                COLOR.rgb *= warm;
            }
            """;

        private static Shader? _shader;

        public required Font Font { get; init; }

        public required (float X, string Initial, string Tail)[] Words { get; init; }

        public override void _Ready()
        {
            // 影は地の色のまま描きたいので、色を変える本体とは別の面に描く。
            var shadow = new Control { Name = "Shadow", ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore };
            shadow.Draw += () =>
            {
                foreach (var (size, alpha) in (System.ReadOnlySpan<(int, float)>)[(22, 0.05f), (15, 0.07f), (9, 0.11f), (4, 0.3f)])
                {
                    DrawWords((position, text, fontSize) => shadow.DrawStringOutline(Font, position + new Vector2(0f, 2.5f), text, HorizontalAlignment.Left, -1f, fontSize, size, new Color(0.03f, 0.12f, 0.13f, alpha)));
                }
            };
            AddChild(shadow);
            var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
            material.SetShaderParameter("top", LogoY - 53f);
            material.SetShaderParameter("bottom", LogoY);
            Material = material;
        }

        public override void _Draw() =>
            DrawWords((position, text, size) =>
            {
                // 細い書体なので、同じ色の縁でわずかに太らせる。
                DrawStringOutline(Font, position, text, HorizontalAlignment.Left, -1f, size, 1, Colors.White);
                DrawString(Font, position, text, HorizontalAlignment.Left, -1f, size, Colors.White);
            });

        private void DrawWords(System.Action<Vector2, string, int> draw)
        {
            foreach (var (x, initial, tail) in Words)
            {
                draw(new Vector2(x, LogoY), initial, InitialSize);
                draw(new Vector2(x + Font.GetStringSize(initial, HorizontalAlignment.Left, -1f, InitialSize).X, LogoY), tail, SmallCapSize);
            }
        }
    }

    /// <summary>2つの単語の間で、ゆっくり呼吸するように光るターコイズの結晶。</summary>
    private sealed partial class Crystal : Control
    {
        /// <summary>明るさが一巡する秒数。</summary>
        private const float BreathSeconds = 4.2f;
        private static readonly Vector2 Radius = new(9f, 21f);
        private static readonly Color Light = new("d2fffb");
        private static readonly Color Body = new("3fd6d8");
        private static readonly Color Deep = new("1590a6");

        private readonly GradientTexture2D _halo = new()
        {
            Gradient = new Gradient { Offsets = [0f, 0.35f, 1f], Colors = [new Color("7ff6f0"), new Color("4fe0e4") with { A = 0.35f }, new Color("4fe0e4") with { A = 0f }] },
            Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        };

        private float _time;

        public override void _Process(double delta)
        {
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var breath = 0.5f + (0.5f * Mathf.Sin(_time * Mathf.Tau / BreathSeconds));
            var halo = new Vector2(34f, 50f) * (0.92f + (0.14f * breath));
            DrawTextureRect(_halo, new Rect2(-halo, halo * 2f), tile: false, Colors.White with { A = 0.42f + (0.38f * breath) });

            // 正面の稜線を境に、面ごとに明るさを変える。
            Vector2 top = new(0f, -Radius.Y), right = new(Radius.X, 0f), bottom = new(0f, Radius.Y), left = new(-Radius.X, 0f);
            var ridge = new Vector2(-2f, 2f);
            DrawColoredPolygon([top, ridge, left], Body.Lerp(Light, 0.55f + (0.3f * breath)));
            DrawColoredPolygon([top, right, ridge], Body.Lerp(Light, 0.12f + (0.2f * breath)));
            DrawColoredPolygon([left, ridge, bottom], Body);
            DrawColoredPolygon([ridge, right, bottom], Deep.Lerp(Body, 0.35f * breath));
            DrawPolyline([top, ridge, bottom], Light with { A = 0.75f }, 1f, antialiased: true);
            DrawPolyline([left, ridge, right], Light with { A = 0.45f }, 1f, antialiased: true);
            HudStyle.StrokeDiamond(this, Vector2.Zero, Radius, Light, 1.2f);
        }
    }
}
