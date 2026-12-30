using System;
using System.Collections.Generic;
using Godot;

namespace Els.Game.Character;

/// <summary>
/// 顔の絵（透過テクスチャ）を用意する。<c>res://Textures/Faces/{FaceStyle}_{Expression}.png</c> があればそれを使い、
/// なければ起動時に自動で描いて使い回す。
/// </summary>
/// <remarks>
/// 画像は頭の正面の幅約52cm・高さ約49cm（拡大前の頭のメッシュで45×42cm）に対応し、中央がほぼ頭の中心、左右は見る側から見たとおりの向き。
/// 肌は頭のメッシュ側の色なので、目・眉・口・頬だけを描いて残りは透明にする。
/// </remarks>
public static class FaceTextureGenerator
{
    private const int Size = 256;
    private const string Directory = "res://Textures/Faces";

    /// <summary>目の中心の位置（画像の幅を1、中央を原点とする）。</summary>
    private const float EyeX = 0.2f;
    private const float EyeY = -0.085f;

    /// <summary>目の大きさ。引きのカメラでも表情が読めるよう、大きめに描く。</summary>
    private const float EyeScale = 1.14f;

    private static readonly Color Ink = new("2b1a22");
    private static readonly Color White = new("fffdf8");
    private static readonly Color EyeShadow = new(0.93f, 0.45f, 0.2f, 0.5f);
    private static readonly Color Blush = new(0.96f, 0.36f, 0.38f, 0.42f);
    private static readonly Color MouthRed = new("c2474d");

    private static readonly Dictionary<(FaceStyle, FaceExpression), Texture2D> Cache = [];

    public static Texture2D Get(FaceStyle style, FaceExpression expression)
    {
        if (!Cache.TryGetValue((style, expression), out var texture))
        {
            texture = Load(style, expression) ?? Generate(style, expression);
            Cache[(style, expression)] = texture;
        }

        return texture;
    }

    /// <summary>全部の顔を先に用意し、着せ替えや表情の切替でゲームが止まらないようにする。</summary>
    public static void Preload()
    {
        foreach (var style in Enum.GetValues<FaceStyle>())
        {
            foreach (var expression in Enum.GetValues<FaceExpression>())
            {
                Get(style, expression);
            }
        }
    }

    /// <summary>差し替え用のPNG。Godotに取り込む前の、置いただけのファイルも読めるようにする。</summary>
    private static Texture2D? Load(FaceStyle style, FaceExpression expression)
    {
        var path = $"{Directory}/{style}_{expression}.png";
        if (ResourceLoader.Exists(path))
        {
            return ResourceLoader.Load<Texture2D>(path);
        }

        if (!FileAccess.FileExists(path) || Image.LoadFromFile(ProjectSettings.GlobalizePath(path)) is not { } image)
        {
            return null;
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private static ImageTexture Generate(FaceStyle style, FaceExpression expression)
    {
        var canvas = new Canvas(Size);
        DrawCheeks(canvas, expression);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 目は「外側が +x」の座標で描き、左右で反転する。
            canvas.Place(side * EyeX, EyeY, side, EyeScale);
            DrawEye(canvas, style, expression);
        }

        canvas.Place(0f, 0f, 1);
        DrawMouth(canvas, style, expression);
        return canvas.ToTexture();
    }

    private static void DrawEye(Canvas c, FaceStyle style, FaceExpression expression)
    {
        switch (expression)
        {
            case FaceExpression.Blink:
                DrawClosedEye(c, style);
                break;
            case FaceExpression.Hurt:
                // ぎゅっとつぶった > <。
                c.Stroke(Ink, 0.034f, new(0.085f, 0.068f), new(-0.075f, 0f), new(0.09f, -0.058f));
                break;
            default:
                DrawOpenEye(c, style, expression == FaceExpression.Action);
                break;
        }
    }

    private static void DrawClosedEye(Canvas c, FaceStyle style)
    {
        // たれ目は外側を下げ、ジト目は少し上げる。
        var tilt = style switch { FaceStyle.Gentle => -0.022f, FaceStyle.Drowsy => 0.012f, _ => 0f };
        c.Fill(EyeShadow with { A = 0.3f }, p => Mathf.Max(Ellipse(p, new(0f, 0.01f), new(0.092f, 0.062f)), -p.Y - 0.03f));
        Span<Vector2> arc = stackalloc Vector2[9];
        for (var i = 0; i < arc.Length; i++)
        {
            var t = (i / 4f) - 1f;
            arc[i] = new Vector2(t * 0.1f, -0.045f + (t * t * 0.042f) + (t * tilt));
        }

        c.Stroke(Ink, 0.026f, arc);
        c.Stroke(Ink, 0.015f, new(0.088f, -0.02f + tilt), new(0.12f, -0.042f + tilt));
        c.Stroke(Ink, 0.015f, new(0.06f, -0.036f + tilt), new(0.08f, -0.066f + tilt));
    }

    private static void DrawOpenEye(Canvas c, FaceStyle style, bool action)
    {
        // まぶたの線の、内側と外側の高さ。気合顔では内側を下げてつり目にする。
        var (radii, iris, lidIn, lidOut, irisColor) = style switch
        {
            FaceStyle.Drowsy => (new Vector2(0.105f, 0.09f), 0.066f, 0.016f, 0.036f, new Color("6b6a48")),
            FaceStyle.Wide => (new Vector2(0.098f, 0.106f), 0.03f, 0.2f, 0.2f, new Color("35232b")),
            FaceStyle.Cute => (new Vector2(0.098f, 0.112f), 0.09f, 0.085f, 0.085f, new Color("a8455c")),
            _ => (new Vector2(0.102f, 0.094f), 0.07f, 0.074f, 0.026f, new Color("4f7a74")),
        };
        if (action)
        {
            (lidIn, lidOut) = style == FaceStyle.Wide ? (0.035f, 0.105f) : (Mathf.Min(lidIn, 0.012f), Mathf.Max(lidOut, 0.066f));
        }

        // まぶたより下だけを残す。
        float Lid(Vector2 p) => p.Y - Mathf.Lerp(lidIn, lidOut, (p.X / (radii.X * 2f)) + 0.5f);
        float Eye(Vector2 p) => Mathf.Max(Ellipse(p, Vector2.Zero, radii), Lid(p));
        var hasLid = style != FaceStyle.Wide || action;

        if (hasLid)
        {
            c.Fill(EyeShadow, p => Mathf.Max(Ellipse(p, new(0f, 0.012f), radii * new Vector2(1f, 1.04f)), -Lid(p)));
        }

        // 太い輪郭。まぶた側は後で1本の太線にするので、下側は細めにする。
        var outline = style == FaceStyle.Wide ? 0.032f : 0.01f;
        c.Fill(Ink, p => Eye(p) - outline);
        c.Fill(White, Eye);

        // 影になる白目の上側。
        c.Fill(new Color(0.55f, 0.5f, 0.68f, 0.35f), p => Mathf.Max(Eye(p), -Lid(p) - 0.022f));

        var irisCenter = new Vector2(-0.008f, style switch { FaceStyle.Drowsy => -0.012f, FaceStyle.Cute => -0.006f, _ => -0.008f });
        var irisRadii = style == FaceStyle.Cute ? new Vector2(0.074f, 0.094f) : Vector2.One * iris;
        c.Fill(Ink, p => Mathf.Max(Ellipse(p, irisCenter, irisRadii), Eye(p)));
        if (style != FaceStyle.Wide)
        {
            c.Fill(irisColor, p => Mathf.Max(Ellipse(p, irisCenter, irisRadii * 0.82f), Eye(p)));
            c.Fill(irisColor.Lightened(0.35f), p => Mathf.Max(
                Mathf.Max(Ellipse(p, irisCenter - new Vector2(0f, irisRadii.Y * 0.38f), irisRadii * new Vector2(0.62f, 0.4f)), Eye(p)), Lid(p)));
            c.Fill(Ink, p => Mathf.Max(Ellipse(p, irisCenter + new Vector2(0f, irisRadii.Y * 0.1f), irisRadii * 0.42f), Eye(p)));
        }

        // ハイライトは左右の目で同じ側に入れる。
        var glint = c.Side * -0.026f;
        switch (style)
        {
            case FaceStyle.Cute:
                c.Fill(White, p => Ellipse(p, new(glint, 0.034f), new(0.027f, 0.032f)));
                c.Fill(White, p => Ellipse(p, new(-glint, -0.048f), new(0.014f, 0.015f)));
                break;
            case FaceStyle.Wide:
                c.Fill(White, p => Ellipse(p, new(-0.008f + (glint * 0.4f), 0.003f), new(0.009f, 0.009f)));
                break;
            default:
                c.Fill(White, p => Mathf.Max(Ellipse(p, new(glint, 0.014f), new(0.015f, 0.016f)), Lid(p)));
                break;
        }

        if (hasLid)
        {
            // 上まぶたの太い線と、目尻のはね。
            var inner = new Vector2(-radii.X * 1.02f, Mathf.Lerp(lidIn, lidOut, -0.01f));
            var outer = new Vector2(radii.X * 1.08f, Mathf.Lerp(lidIn, lidOut, 1.04f));
            if (style == FaceStyle.Cute && !action)
            {
                Span<Vector2> arc = stackalloc Vector2[11];
                for (var i = 0; i < arc.Length; i++)
                {
                    var angle = Mathf.DegToRad(Mathf.Lerp(158f, 12f, i / 10f));
                    arc[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radii * 1.04f;
                }

                c.Stroke(Ink, 0.032f, arc);
                c.Stroke(Ink, 0.02f, arc[^1], new(0.128f, 0.05f));
                c.Stroke(Ink, 0.016f, arc[^2], new(0.12f, 0.078f));
            }
            else
            {
                var bow = style == FaceStyle.Gentle ? 0.022f : 0.007f;
                c.Stroke(Ink, 0.032f, inner, ((inner + outer) * 0.5f) + new Vector2(0f, bow), outer);
                c.Stroke(Ink, 0.018f, outer, outer + new Vector2(0.018f, style == FaceStyle.Gentle && !action ? -0.024f : 0.012f));
            }
        }

        if (style is FaceStyle.Drowsy or FaceStyle.Gentle)
        {
            // 目尻の下まつ毛。
            c.Stroke(Ink, 0.013f, new(0.086f, -0.05f), new(0.108f, -0.082f));
            c.Stroke(Ink, 0.013f, new(0.06f, -0.074f), new(0.074f, -0.108f));
        }

        if (action)
        {
            // 内側へ下がる、きりっとした眉。
            c.Stroke(Ink, 0.022f, new(-0.085f, 0.104f), new(0.085f, 0.154f));
        }
        else if (style is FaceStyle.Cute or FaceStyle.Gentle)
        {
            var slope = style == FaceStyle.Gentle ? -0.016f : 0.004f;
            c.Stroke(Ink with { A = 0.75f }, 0.013f, new(-0.05f, 0.15f - slope), new(0.01f, 0.162f), new(0.06f, 0.15f + slope));
        }
    }

    private static void DrawCheeks(Canvas c, FaceExpression expression)
    {
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            c.Place(side * 0.265f, -0.225f, side);
            c.Fill(Blush, p => Ellipse(p, Vector2.Zero, new(0.07f, 0.036f)), softness: 0.03f);
            if (expression == FaceExpression.Hurt)
            {
                for (var i = -1; i <= 1; i++)
                {
                    c.Stroke(Blush with { A = 0.9f }, 0.008f, new((i * 0.026f) + 0.006f, 0.02f), new((i * 0.026f) - 0.006f, -0.02f));
                }
            }
        }
    }

    private static void DrawMouth(Canvas c, FaceStyle style, FaceExpression expression)
    {
        const float Y = -0.262f;
        if (expression == FaceExpression.Hurt)
        {
            c.Stroke(Ink, 0.018f, new(-0.052f, Y - 0.012f), new(-0.026f, Y + 0.012f), new(0f, Y - 0.008f), new(0.026f, Y + 0.012f), new(0.052f, Y - 0.012f));
            return;
        }

        if (expression == FaceExpression.Action)
        {
            // 「やあっ」と開いた口。
            float Mouth(Vector2 p) => Mathf.Max(Ellipse(p, new(0f, Y + 0.014f), new(0.05f, 0.056f)), p.Y - (Y + 0.02f));
            c.Fill(Ink, p => Mouth(p) - 0.013f);
            c.Fill(MouthRed, Mouth);
            c.Fill(new Color("f08a86"), p => Mathf.Max(Mouth(p), Ellipse(p, new(0f, Y - 0.044f), new(0.034f, 0.024f))));
            return;
        }

        switch (style)
        {
            case FaceStyle.Wide:
                c.Fill(Ink, p => Ellipse(p, new(0f, Y), new(0.025f, 0.018f)));
                c.Fill(MouthRed, p => Ellipse(p, new(0f, Y - 0.002f), new(0.014f, 0.008f)));
                break;
            case FaceStyle.Cute:
                // ωの口。
                c.Stroke(Ink, 0.014f, new(-0.046f, Y + 0.012f), new(-0.034f, Y - 0.005f), new(-0.014f, Y - 0.006f), new(0f, Y + 0.009f),
                    new(0.014f, Y - 0.006f), new(0.034f, Y - 0.005f), new(0.046f, Y + 0.012f));
                break;
            case FaceStyle.Gentle:
                c.Stroke(Ink, 0.014f, new(-0.036f, Y + 0.007f), new(-0.014f, Y - 0.006f), new(0.014f, Y - 0.006f), new(0.036f, Y + 0.007f));
                break;
            default:
                // への字。
                c.Stroke(Ink, 0.015f, new(-0.036f, Y - 0.008f), new(-0.01f, Y + 0.006f), new(0.014f, Y + 0.006f), new(0.038f, Y - 0.006f));
                break;
        }
    }

    /// <summary>楕円までのおおよその符号付き距離（内側が負）。</summary>
    private static float Ellipse(Vector2 p, Vector2 center, Vector2 radii)
    {
        var d = p - center;
        var k0 = (d / radii).Length();
        var k1 = (d / (radii * radii)).Length();
        return k1 < 1e-5f ? -Mathf.Min(radii.X, radii.Y) : k0 * (k0 - 1f) / k1;
    }

    /// <summary>符号付き距離から、縁の滑らかな図形を塗り重ねるキャンバス。</summary>
    private sealed class Canvas(int size)
    {
        /// <summary>乗算済みアルファの画素。</summary>
        private readonly Vector4[] _pixels = new Vector4[size * size];
        private Vector2 _origin;
        private float _scale = 1f;

        /// <summary>左右反転。+1 なら +x が見る側の右、-1 なら左。</summary>
        public int Side { get; private set; } = 1;

        public void Place(float x, float y, int side, float scale = 1f)
        {
            _scale = scale;
            _origin = new Vector2(x, y);
            Side = side;
        }

        /// <param name="softness">縁をぼかす幅。0 なら1画素分だけなめらかにする。</param>
        public void Fill(Color color, Func<Vector2, float> distance, float softness = 0f)
        {
            // 目や口の周りだけを走査する。外周は、顔の外へ色が伸びないよう必ず透明に残す。
            const float Reach = 0.24f;
            var x0 = Mathf.Clamp(ToPixel(_origin.X - Reach), 1, size - 1);
            var x1 = Mathf.Clamp(ToPixel(_origin.X + Reach), 1, size - 1);
            var y0 = Mathf.Clamp(ToPixel(-_origin.Y - Reach), 1, size - 1);
            var y1 = Mathf.Clamp(ToPixel(-_origin.Y + Reach * 1.5f), 1, size - 1);
            var width = Mathf.Max(softness, 1f / (size * _scale));
            for (var y = y0; y < y1; y++)
            {
                for (var x = x0; x < x1; x++)
                {
                    var point = new Vector2(((x + 0.5f) / size) - 0.5f, 0.5f - ((y + 0.5f) / size)) - _origin;
                    point = new Vector2(point.X * Side, point.Y) / _scale;
                    var coverage = Mathf.Clamp(0.5f - (distance(point) / width), 0f, 1f) * color.A;
                    if (coverage > 0f)
                    {
                        ref var pixel = ref _pixels[(y * size) + x];
                        pixel = (pixel * (1f - coverage)) + (new Vector4(color.R, color.G, color.B, 1f) * coverage);
                    }
                }
            }
        }

        public void Stroke(Color color, float width, params ReadOnlySpan<Vector2> points)
        {
            var line = points.ToArray();
            Fill(color, p =>
            {
                var nearest = float.MaxValue;
                for (var i = 0; i + 1 < line.Length; i++)
                {
                    var segment = line[i + 1] - line[i];
                    var t = Mathf.Clamp((p - line[i]).Dot(segment) / segment.LengthSquared(), 0f, 1f);
                    nearest = Mathf.Min(nearest, p.DistanceSquaredTo(line[i] + (segment * t)));
                }

                return Mathf.Sqrt(nearest) - (width * 0.5f);
            });
        }

        public ImageTexture ToTexture()
        {
            var data = new byte[size * size * 4];
            for (var i = 0; i < _pixels.Length; i++)
            {
                var pixel = _pixels[i];

                // 透明な画素にも線の色を入れておき、縮小時に縁が白く抜けるのを防ぐ。
                var color = pixel.W > 0f ? new Color(pixel.X / pixel.W, pixel.Y / pixel.W, pixel.Z / pixel.W) : Ink;
                data[(i * 4) + 0] = (byte)color.R8;
                data[(i * 4) + 1] = (byte)color.G8;
                data[(i * 4) + 2] = (byte)color.B8;
                data[(i * 4) + 3] = (byte)Mathf.RoundToInt(Mathf.Clamp(pixel.W, 0f, 1f) * 255f);
            }

            var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, data);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        private int ToPixel(float value) => Mathf.RoundToInt((value + 0.5f) * size);
    }
}
