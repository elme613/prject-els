using System;
using System.Collections.Generic;
using Godot;

namespace Els.Game.Character;

/// <summary>縦に積む楕円の断面。<paramref name="Color"/> はこの断面から次の断面までの帯の色（省略時は全体の色）。</summary>
internal readonly record struct Ring(float Y, float Rx, float Rz, float X = 0f, float Z = 0f, Color? Color = null);

/// <summary>
/// ローポリ用のメッシュビルダー。頂点を面ごとに分け、面法線と、シードで決まる面ごとのわずかな色ムラを付ける。
/// <see cref="CreateSoft"/> で作ると、同じ断面の指定のまま細かく割り、面の間をならした丸い形になる。キャラクターはこちらを使う。
/// </summary>
/// <remarks>
/// 法線は常に「表から見える側」を向く。マテリアルは両面描画で裏面の法線を反転するため、面の巻き順を気にせず積み上げられる。
/// </remarks>
internal sealed class LowPolyMeshBuilder(int seed)
{
    /// <summary>頂点カラーのアルファに入れる、背景の材質の番号1つ分。<see cref="PartKind"/> の印（0.3 以上）とは重ならない。</summary>
    private const float SurfaceStep = 0.02f;

    /// <summary>編み目1つ分の幅と高さ(m)。小さな画面でも毛糸に見えるよう、実物より太い糸にする。</summary>
    private const float StitchWidth = 0.02f;
    private const float StitchHeight = 0.0155f;

    /// <summary>1周の目の数をこの倍数にそろえて、編み目の畝の継ぎ目を隠す。</summary>
    private const int StitchTile = 8;

    /// <summary>編み目の UV に足しておく値。<see cref="LowPolyShader"/> が、UV のない面と見分けるために使う。</summary>
    private const float StitchOffset = StitchTile;

    /// <summary>これより短い断面の間は、縁や折り目とみなして割らない(m)。</summary>
    private const float MinRefinedLength = 0.012f;

    private readonly List<Vector3> _vertices = [];
    private readonly List<Vector3> _normals = [];
    private readonly List<Color> _colors = [];
    private readonly List<Vector2> _uvs = [];

    /// <summary>断面をふさぐフタの、三角ごとの最初の頂点。</summary>
    private readonly HashSet<int> _caps = [];

    /// <summary>三角ごとの、ならす相手にする面法線の最小の内積。1 より大きければ、ならさない。</summary>
    private readonly List<float> _creases = [];
    private readonly Random _random = new(seed);

    /// <summary>以降に追加する頂点へ掛ける変換。</summary>
    public Transform3D Transform { get; set; } = Transform3D.Identity;

    /// <summary>面ごとの明度のゆらぎ（±割合）。</summary>
    public float ValueJitter { get; set; } = 0.068f;

    /// <summary>面ごとの色相のゆらぎ（±、1で1周）。</summary>
    public float HueJitter { get; set; } = 0.012f;

    /// <summary>頂点を不規則にずらす量(m)。同じ位置の頂点は同じだけ動くので、面の間に隙間はできない。</summary>
    public float Wobble { get; set; }

    /// <summary>以降に追加する面を、照明によらず自分で光って見せるか。</summary>
    public bool Glowing { get; set; }

    /// <summary>以降に追加する面の、キャラクターの材質。<see cref="Glowing"/> のほうを優先する。</summary>
    public PartKind Part { get; set; }

    /// <summary>色ごとの材質。1つの断面の並びに、布と金具の帯が混ざる部品に使う。ここにない色の面は <see cref="Part"/> になる。</summary>
    public IReadOnlyDictionary<Color, PartKind>? Materials { get; init; }

    /// <summary>以降に追加する面を、隣の面とのなす角（度）がこれ以下なら、つながった曲面に見せる。0 なら角を立てる。肌には関係なく、いつもならす。</summary>
    public float Crease { get; set; }

    /// <summary>以降に追加する断面や球を、何倍に細かく割るか。断面の間は曲線でつなぐ。</summary>
    public int Detail { get; set; } = 1;

    /// <summary>以降に追加する頂点の色を、メッシュ内の位置に応じて変える関数。木の葉の高さグラデーションなどに使う。</summary>
    public Func<Vector3, Color, Color>? Tint { get; set; }

    /// <summary>以降に追加する面の背景の材質。<see cref="View.SceneryShader"/> だけが使う。</summary>
    public View.SurfaceKind Surface { get; set; }

    /// <summary>以降に追加する面の、木目が流れる向き（メッシュ内の座標）。0 なら縦。UV に詰めて <see cref="View.SceneryShader"/> へ渡す。</summary>
    public Vector3 GrainAxis { get; set; }

    /// <summary><see cref="GrainAxis"/> を付けた材の番号（-100〜100）。番号が違えば、隣り合う板でも木目がつながらない。</summary>
    public int GrainPiece { get; set; }

    /// <summary>以降に追加する四角面へ、四隅が 0〜1 の UV を振るか。面の縁を光らせるシェーダーに使う。</summary>
    public bool FaceUv { get; set; }

    /// <summary>できあがったメッシュ全体に最後に掛ける拡大率。体格に合わせて服ごと伸ばすときに使う。</summary>
    public Vector3 OutputScale { get; init; } = Vector3.One;

    /// <summary>ちびキャラの体・服・武器など、面の角を見せない丸い部品用のビルダーを作る。</summary>
    public static LowPolyMeshBuilder CreateSoft(int seed, PartKind part, Vector3? outputScale = null, IReadOnlyDictionary<Color, PartKind>? materials = null) =>
        new(seed) { Part = part, Crease = 52f, Detail = 2, ValueJitter = 0f, HueJitter = 0f, OutputScale = outputScale ?? Vector3.One, Materials = materials };

    /// <summary><see cref="Transform"/> を位置と角度（度）で置き換える。</summary>
    public LowPolyMeshBuilder At(Vector3 position, Vector3 rotationDegrees = default)
    {
        Transform = new Transform3D(Basis.FromEuler(rotationDegrees * (Mathf.Pi / 180f)), position);
        return this;
    }

    public LowPolyMeshBuilder AtOrigin()
    {
        Transform = Transform3D.Identity;
        return this;
    }

    /// <summary>追加済みの肌を、中心ほど濃く染める。縁は元の色へなじませる。</summary>
    public void Blush(Vector3 center, float radius, Color color)
    {
        for (var i = 0; i < _vertices.Count; i++)
        {
            if (IsSkin(i))
            {
                var weight = Mathf.SmoothStep(1f, 0f, Mathf.Min(_vertices[i].DistanceTo(center) / radius, 1f));
                _colors[i] = _colors[i].Lerp(color with { A = PartKind.Skin.ToAlpha() }, weight);
            }
        }
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color) => Emit(a, b, c, Jitter(color, 1f));

    /// <summary>四角面。2枚の三角の色をわずかに変え、塗りの筆致のように見せる。</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, bool flipDiagonal = false)
    {
        var (uvB, uvC, uvD) = FaceUv ? (Vector2.Right, Vector2.One, Vector2.Down) : default;
        Quad(a, b, c, d, color, flipDiagonal, default, uvB, uvC, uvD);
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, bool flipDiagonal, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
    {
        var face = Jitter(color, 0.8f);
        if (flipDiagonal)
        {
            Emit(a, b, d, Jitter(face, 0.35f), uvA, uvB, uvD);
            Emit(b, c, d, Jitter(face, 0.35f), uvB, uvC, uvD);
        }
        else
        {
            Emit(a, b, c, Jitter(face, 0.35f), uvA, uvB, uvC);
            Emit(a, c, d, Jitter(face, 0.35f), uvA, uvC, uvD);
        }
    }

    /// <summary>顔テクスチャを貼る四角面。材質は <see cref="PartKind.Face"/> になる。</summary>
    /// <param name="toNormal">頂点の法線。面の間で角が立たないよう、位置だけから決める。</param>
    public void FaceQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Func<Vector3, Vector2> toUv, Func<Vector3, Vector3> toNormal)
    {
        var face = color with { A = PartKind.Face.ToAlpha() };
        Smooth(a, b, c);
        Smooth(a, c, d);

        void Smooth(Vector3 p, Vector3 q, Vector3 r)
        {
            var first = _normals.Count;
            Emit(p, q, r, face, toUv(p), toUv(q), toUv(r));
            if (_normals.Count > first)
            {
                _normals[first] = toNormal(p);
                _normals[first + 1] = toNormal(q);
                _normals[first + 2] = toNormal(r);
            }
        }
    }

    /// <summary>同じ点数の断面を順につなぐ。</summary>
    /// <param name="bandColors">断面の間ごとの色。</param>
    /// <param name="closed">断面の最後の点と最初の点をつなぐか。</param>
    public void Loft(IReadOnlyList<Vector3[]> rings, Func<int, Color> bandColors, bool closed = true, bool capStart = false, bool capEnd = false)
    {
        var first = _vertices.Count;
        var stitches = Part == PartKind.Knit && !Glowing ? LayStitches(rings) : ((float Columns, float[] Rows)?)null;
        for (var i = 0; i + 1 < rings.Count; i++)
        {
            var from = rings[i];
            var to = rings[i + 1];
            var color = bandColors(i);
            var sides = closed ? from.Length : from.Length - 1;
            for (var side = 0; side < sides; side++)
            {
                var next = (side + 1) % from.Length;
                var flip = ((i + side) & 1) == 0;
                if (stitches is var (columns, rows))
                {
                    var (left, right) = (StitchOffset + (columns * side / from.Length), StitchOffset + (columns * (side + 1) / from.Length));
                    Quad(from[side], from[next], to[next], to[side], color, flip, new(left, rows[i]), new(right, rows[i]), new(right, rows[i + 1]), new(left, rows[i + 1]));
                    continue;
                }

                Quad(from[side], from[next], to[next], to[side], color, flip);
            }
        }

        if (capStart)
        {
            Cap(rings[0], bandColors(0), start: true);
        }

        if (capEnd)
        {
            Cap(rings[^1], bandColors(rings.Count - 2), start: false);
        }

        FaceOutward(first);
    }

    /// <summary>断面の並びに編み目を巻き付ける。1周の目の数と、断面ごとの段の位置。</summary>
    private static (float Columns, float[] Rows) LayStitches(IReadOnlyList<Vector3[]> rings)
    {
        var around = 0f;
        var rows = new float[rings.Count];
        for (var i = 0; i < rings.Count; i++)
        {
            var ring = rings[i];
            var (length, step) = (0f, 0f);
            for (var side = 0; side < ring.Length; side++)
            {
                length += ring[side].DistanceTo(ring[(side + 1) % ring.Length]);
                step += i == 0 ? 0f : ring[side].DistanceTo(rings[i - 1][side]);
            }

            around = Mathf.Max(around, length);
            rows[i] = i == 0 ? 0f : rows[i - 1] + (step / ring.Length / StitchHeight);
        }

        return (Mathf.Max(Mathf.Round(around / StitchWidth / StitchTile), 1f) * StitchTile, rows);
    }

    /// <summary>楕円の断面を縦に積む。胴体・靴・帽子・髪房・テーパー柱など、ほとんどの部品はこれで作る。</summary>
    /// <param name="power">断面の角ばり。1 で楕円、小さいほど四角に近づく。</param>
    public void Loft(int sides, Color color, ReadOnlySpan<Ring> rings, float power = 1f, bool capped = true) =>
        Stack(sides * Detail, color, Refine(rings), power, capped);

    /// <summary>断面の間を、<see cref="Detail"/> に合わせて曲線で補う。色の帯の境目と、縁の折り返しはそのまま残す。</summary>
    public ReadOnlySpan<Ring> Refine(ReadOnlySpan<Ring> rings)
    {
        if (Detail <= 1 || rings.Length < 2)
        {
            return rings;
        }

        var result = new List<Ring>();
        for (var i = 0; i + 1 < rings.Length; i++)
        {
            var (from, to) = (rings[i], rings[i + 1]);
            var length = Distance(from, to);
            var steps = length < MinRefinedLength ? 1 : Mathf.Min(Mathf.CeilToInt(length / (MinRefinedLength * 1.5f)), Detail + 1);

            // 両端の外側には、まっすぐ伸ばした先の断面があるものとして扱う。
            var before = i > 0 ? rings[i - 1] : Blend(from, to, -1f);
            var after = i + 2 < rings.Length ? rings[i + 2] : Blend(from, to, 2f);
            for (var step = 0; step < steps; step++)
            {
                result.Add(Curve(before, from, to, after, step / (float)steps) with { Color = from.Color });
            }
        }

        result.Add(rings[^1]);
        return result.ToArray();

        static float Distance(in Ring a, in Ring b) => Mathf.Sqrt(
            Square(b.Y - a.Y) + Mathf.Max(Square(b.Rx - a.Rx), Square(b.Rz - a.Rz)) + Square(b.X - a.X) + Square(b.Z - a.Z));

        static float Square(float value) => value * value;

        static Ring Blend(in Ring a, in Ring b, float t) => new(
            Mathf.Lerp(a.Y, b.Y, t), Mathf.Lerp(a.Rx, b.Rx, t), Mathf.Lerp(a.Rz, b.Rz, t), Mathf.Lerp(a.X, b.X, t), Mathf.Lerp(a.Z, b.Z, t));

        // 求心性の Catmull-Rom 曲線。断面の間隔が不ぞろいでも、行き過ぎて膨らんだり折り返したりしない。
        static Ring Curve(in Ring a, in Ring b, in Ring c, in Ring d, float t)
        {
            var t1 = Mathf.Sqrt(Mathf.Max(Distance(a, b), 1e-5f));
            var t2 = t1 + Mathf.Sqrt(Mathf.Max(Distance(b, c), 1e-5f));
            var t3 = t2 + Mathf.Sqrt(Mathf.Max(Distance(c, d), 1e-5f));
            var at = Mathf.Lerp(t1, t2, t);
            var (ab, bc, cd) = (Blend(a, b, at / t1), Blend(b, c, (at - t1) / (t2 - t1)), Blend(c, d, (at - t2) / (t3 - t2)));
            var point = Blend(Blend(ab, bc, at / t2), Blend(bc, cd, (at - t1) / (t3 - t1)), (at - t1) / (t2 - t1));
            return point with { Rx = Mathf.Max(point.Rx, 0.0006f), Rz = Mathf.Max(point.Rz, 0.0006f) };
        }
    }

    private void Stack(int sides, Color color, ReadOnlySpan<Ring> rings, float power, bool capped)
    {
        var points = new List<Vector3[]>(rings.Length);
        var colors = new Color[rings.Length];
        for (var i = 0; i < rings.Length; i++)
        {
            points.Add(CreateRing(sides, rings[i], power));
            colors[i] = rings[i].Color ?? color;
        }

        Loft(points, band => colors[band], closed: true, capped, capped);
    }

    public static Vector3[] CreateRing(int sides, in Ring ring, float power = 1f)
    {
        var points = new Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            // 平らな面が正面を向くよう、半面ぶん回しておく。
            var (sin, cos) = Mathf.SinCos((i + 0.5f) * Mathf.Tau / sides);
            points[i] = new Vector3(
                ring.X + (ring.Rx * SignedPow(sin, power)), ring.Y, ring.Z - (ring.Rz * SignedPow(cos, power)));
        }

        return points;
    }

    /// <summary>緯度・経度で分割した楕円体。</summary>
    public void Ellipsoid(Vector3 center, Vector3 radii, Color color, int sides = 8, int stacks = 5)
    {
        sides *= Detail;
        stacks *= Detail;
        Span<Ring> rings = stackalloc Ring[stacks + 1];
        for (var i = 0; i <= stacks; i++)
        {
            var (sin, cos) = Mathf.SinCos(Mathf.Pi * i / stacks);
            rings[i] = new Ring(center.Y - (radii.Y * cos), radii.X * sin, radii.Z * sin, center.X, center.Z);
        }

        Stack(sides, color, rings, power: 1f, capped: false);
    }

    /// <summary>正二十面体を細分した多面体球。もこもこ・ポンポンなど、向きのない塊に使う。</summary>
    /// <param name="subdivisions">0 なら、<see cref="Detail"/> や <see cref="Crease"/> によらず、宝石のように角の立った二十面体のままにする。</param>
    public void Icosphere(Vector3 center, Vector3 radii, Color color, int subdivisions = 1)
    {
        const float T = 1.618034f;
        ReadOnlySpan<Vector3> v =
        [
            new(-1, T, 0), new(1, T, 0), new(-1, -T, 0), new(1, -T, 0), new(0, -1, T), new(0, 1, T),
            new(0, -1, -T), new(0, 1, -T), new(T, 0, -1), new(T, 0, 1), new(-T, 0, -1), new(-T, 0, 1),
        ];
        ReadOnlySpan<int> f =
        [
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        ];
        var first = _vertices.Count;
        var crease = Crease;
        Crease = subdivisions > 0 ? crease : 0f;
        for (var i = 0; i < f.Length; i += 3)
        {
            Subdivide(v[f[i]].Normalized(), v[f[i + 1]].Normalized(), v[f[i + 2]].Normalized(), subdivisions > 0 ? subdivisions + Detail - 1 : 0);
        }

        Crease = crease;
        FaceOutward(first);

        void Subdivide(Vector3 a, Vector3 b, Vector3 c, int depth)
        {
            if (depth == 0)
            {
                Triangle(center + (a * radii), center + (b * radii), center + (c * radii), color);
                return;
            }

            var ab = (a + b).Normalized();
            var bc = (b + c).Normalized();
            var ca = (c + a).Normalized();
            Subdivide(a, ab, ca, depth - 1);
            Subdivide(ab, b, bc, depth - 1);
            Subdivide(ca, bc, c, depth - 1);
            Subdivide(ab, bc, ca, depth - 1);
        }
    }

    /// <summary>上下の縁を面取りした箱。バックル・ポケットなどの小物に使う。<see cref="Detail"/> が 2 以上なら、すべての角を丸める。</summary>
    public void Box(Vector3 center, Vector3 size, Color color, float bevel = 0f)
    {
        var half = size * 0.5f;
        if (Detail > 1)
        {
            var smallest = Mathf.Min(half.X, Mathf.Min(half.Y, half.Z));
            RoundedBox(center, half, Mathf.Clamp(bevel, smallest * 0.34f, smallest * 0.9f), color);
            return;
        }

        var inset = Mathf.Min(bevel, Mathf.Min(half.X, Mathf.Min(half.Y, half.Z)) * 0.9f);
        Vector3[] Rect(float y, float shrink) =>
        [
            center + new Vector3(-half.X + shrink, y, -half.Z + shrink),
            center + new Vector3(half.X - shrink, y, -half.Z + shrink),
            center + new Vector3(half.X - shrink, y, half.Z - shrink),
            center + new Vector3(-half.X + shrink, y, half.Z - shrink),
        ];
        List<Vector3[]> rings = inset > 0f
            ? [Rect(-half.Y, inset), Rect(-half.Y + inset, 0f), Rect(half.Y - inset, 0f), Rect(half.Y, inset)]
            : [Rect(-half.Y, 0f), Rect(half.Y, 0f)];
        Loft(rings, _ => color, closed: true, capStart: true, capEnd: true);
    }

    /// <summary>辺と角を、半径 <paramref name="radius"/> で丸めた箱。</summary>
    private void RoundedBox(Vector3 center, Vector3 half, float radius, Color color)
    {
        var first = _vertices.Count;
        var core = half - (Vector3.One * radius);
        ReadOnlySpan<(Vector3 Out, Vector3 Right, Vector3 Up)> faces =
        [
            (Vector3.Right, Vector3.Up, Vector3.Back), (Vector3.Left, Vector3.Back, Vector3.Up), (Vector3.Up, Vector3.Back, Vector3.Right),
            (Vector3.Down, Vector3.Right, Vector3.Back), (Vector3.Back, Vector3.Right, Vector3.Up), (Vector3.Forward, Vector3.Up, Vector3.Right),
        ];
        foreach (var (outward, right, up) in faces)
        {
            for (var i = 0; i < 9; i++)
            {
                var (x, y) = (i % 3, i / 3);
                Quad(Point(x, y), Point(x + 1, y), Point(x + 1, y + 1), Point(x, y + 1), color);
            }

            Vector3 Point(int x, int y)
            {
                var corner = (outward * half) + (right * half * Offset(x, half.Dot(right.Abs()))) + (up * half * Offset(y, half.Dot(up.Abs())));
                var inner = corner.Clamp(-core, core);
                return center + inner + ((corner - inner).Normalized() * radius);
            }
        }

        FaceOutward(first);

        // 1辺を、丸める両端と平らな中央に分ける。
        float Offset(int step, float extent) => step switch { 0 => -1f, 1 => (radius / extent) - 1f, 2 => 1f - (radius / extent), _ => 1f };
    }

    /// <summary>正面(-Z)を向いた多角形の板。輪郭は中心から見て凸に近い形にする。<see cref="Detail"/> が 2 以上なら、表の縁を丸める。</summary>
    public void Plate(ReadOnlySpan<Vector2> outline, float depth, Color color)
    {
        var front = new Vector3[outline.Length];
        var back = new Vector3[outline.Length];
        for (var i = 0; i < outline.Length; i++)
        {
            front[i] = new Vector3(outline[i].X, outline[i].Y, -depth);
            back[i] = new Vector3(outline[i].X, outline[i].Y, 0f);
        }

        if (Detail > 1)
        {
            var middle = Vector3.Zero;
            foreach (var point in front)
            {
                middle += point / front.Length;
            }

            Vector3[] Inset(float amount, float z) => Array.ConvertAll(front, point => point.MoveToward(middle, amount) with { Z = -z });
            Loft([Inset(depth * 0.55f, depth), Inset(depth * 0.16f, depth * 0.88f), Inset(0f, depth * 0.55f), back], _ => color, closed: true, capStart: true);
            return;
        }

        Loft([front, back], _ => color, closed: true, capStart: true);
    }

    public ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        if (_vertices.Count == 0)
        {
            return mesh;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = GetShadingNormals();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = GetSmoothNormals();
        var format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: format);
        return mesh;
    }

    /// <summary>
    /// <paramref name="first"/> 以降の塊が内向きに巻かれていたら裏返し、法線を外へ向ける。
    /// 本体は両面描画なので見た目は変わらず、裏面だけを描く輪郭線が正しく出る。
    /// </summary>
    private void FaceOutward(int first)
    {
        var center = Vector3.Zero;
        for (var i = first; i < _vertices.Count; i++)
        {
            center += _vertices[i];
        }

        center /= Math.Max(_vertices.Count - first, 1);
        var volume = 0f;
        for (var i = first; i < _vertices.Count; i += 3)
        {
            var (a, b, c) = (_vertices[i] - center, _vertices[i + 1] - center, _vertices[i + 2] - center);
            volume += a.Dot((c - a).Cross(b - a));
        }

        if (volume >= 0f)
        {
            return;
        }

        for (var i = first; i < _vertices.Count; i += 3)
        {
            (_vertices[i + 1], _vertices[i + 2]) = (_vertices[i + 2], _vertices[i + 1]);
            (_colors[i + 1], _colors[i + 2]) = (_colors[i + 2], _colors[i + 1]);
            (_uvs[i + 1], _uvs[i + 2]) = (_uvs[i + 2], _uvs[i + 1]);
            _normals[i] = _normals[i + 1] = _normals[i + 2] = -_normals[i];
        }
    }

    private static Vector3I Key(Vector3 point) => (Vector3I)(point * 10000f).Round();

    private bool IsSkin(int vertex) => _colors[vertex].A == PartKind.Skin.ToAlpha();

    /// <summary>
    /// 陰影に使う法線。ならさない面は面法線のままにし、肌は、同じ位置に集まる肌の面どうしで、それ以外は <see cref="Crease"/> より緩い角でつながる面どうしでならす。
    /// 肌のフタは、関節の継ぎ目に暗い輪が出ないよう平均に含めず、縁を側面の法線に合わせる。
    /// </summary>
    private Vector3[] GetShadingNormals()
    {
        var result = _normals.ToArray();

        // 同じ位置に集まる頂点を、番号の鎖でつなぐ。heads が鎖の先頭、next がその次の頂点。
        var heads = new Dictionary<Vector3I, int>();
        var next = new int[result.Length];
        var angles = new float[result.Length];
        for (var i = 0; i < result.Length; i++)
        {
            var first = i - (i % 3);
            if (!IsSmooth(i) || (IsSkin(i) && _caps.Contains(first)))
            {
                continue;
            }

            // 四角面の割り方で偏らないよう、頂点を挟む角の大きさで重み付けする。
            var (point, corner) = (_vertices[i], i % 3);
            angles[i] = (_vertices[first + ((corner + 1) % 3)] - point).AngleTo(_vertices[first + ((corner + 2) % 3)] - point);
            var key = Key(point);
            next[i] = heads.GetValueOrDefault(key, -1);
            heads[key] = i;
        }

        for (var i = 0; i < result.Length; i++)
        {
            if (!IsSmooth(i))
            {
                continue;
            }

            var skin = IsSkin(i);
            var sum = Vector3.Zero;
            for (var other = heads.GetValueOrDefault(Key(_vertices[i]), -1); other >= 0; other = next[other])
            {
                if (IsSkin(other) == skin && (skin || _normals[other].Dot(_normals[i]) >= _creases[i / 3]))
                {
                    sum += _normals[other] * angles[other];
                }
            }

            if (!sum.IsZeroApprox())
            {
                result[i] = sum.Normalized();
            }
        }

        return result;

        bool IsSmooth(int vertex) => IsSkin(vertex) || _creases[vertex / 3] <= 1f;
    }

    /// <summary>同じ位置の頂点の法線をならしたもの（頂点ごとに xyz）。輪郭線の押し出しに使う。</summary>
    private float[] GetSmoothNormals()
    {
        var sums = new Dictionary<Vector3I, Vector3>();
        for (var i = 0; i < _vertices.Count; i++)
        {
            var key = Key(_vertices[i]);
            sums[key] = sums.GetValueOrDefault(key) + _normals[i];
        }

        var result = new float[_vertices.Count * 3];
        for (var i = 0; i < _vertices.Count; i++)
        {
            var normal = sums[Key(_vertices[i])].Normalized();
            (result[i * 3], result[(i * 3) + 1], result[(i * 3) + 2]) = (normal.X, normal.Y, normal.Z);
        }

        return result;
    }

    /// <summary>断面をふさぐ。側面と表裏がそろうよう、始点と終点で巻き順を逆にする。</summary>
    private void Cap(Vector3[] ring, Color color, bool start)
    {
        var center = Vector3.Zero;
        foreach (var point in ring)
        {
            center += point;
        }

        center /= ring.Length;
        var face = Jitter(color, 0.7f);
        for (var i = 0; i < ring.Length; i++)
        {
            var first = _vertices.Count;
            var (from, to) = (ring[i], ring[(i + 1) % ring.Length]);
            Emit(center, start ? to : from, start ? from : to, Jitter(face, 0.4f));
            if (_vertices.Count > first)
            {
                _caps.Add(first);
            }
        }
    }

    private void Emit(Vector3 a, Vector3 b, Vector3 c, Color color, Vector2 uvA = default, Vector2 uvB = default, Vector2 uvC = default)
    {
        a = (Transform * Displace(a)) * OutputScale;
        b = (Transform * Displace(b)) * OutputScale;
        c = (Transform * Displace(c)) * OutputScale;

        // Godotは時計回りが表。
        var normal = (c - a).Cross(b - a);
        if (normal.LengthSquared() < 1e-13f)
        {
            return;
        }

        normal = normal.Normalized();
        if (!GrainAxis.IsZeroApprox())
        {
            // 木目の向きは表裏を問わないので、上向きにそろえれば x と z だけで表せる。
            var axis = GrainAxis.Normalized();
            uvA = uvB = uvC = (new Vector2(axis.X, axis.Z) * (axis.Y < 0f ? -1f : 1f)) + (Vector2.Right * (GrainPiece * 4f));
        }

        _vertices.AddRange([a, b, c]);
        _normals.AddRange([normal, normal, normal]);
        _creases.Add(Crease > 0f ? Mathf.Cos(Mathf.DegToRad(Crease)) : 2f);
        _colors.AddRange(Tint is null ? [color, color, color] : [Tinted(a), Tinted(b), Tinted(c)]);
        _uvs.AddRange([uvA, uvB, uvC]);

        // 面の種類の印（アルファ）は変えない。
        Color Tinted(Vector3 point) => Tint(point, color) with { A = color.A };
    }

    private Vector3 Displace(Vector3 point)
    {
        if (Wobble <= 0f)
        {
            return point;
        }

        // 計算誤差で同じ頂点が別々に動かないよう、0.1mm単位に丸めた座標から乱数を作る。
        var x = Mathf.RoundToInt(point.X * 10000f);
        var y = Mathf.RoundToInt(point.Y * 10000f);
        var z = Mathf.RoundToInt(point.Z * 10000f);
        return point + (new Vector3(Hash(x, y, z), Hash(y, z, x + 17), Hash(z, x, y + 31)) * Wobble);
    }

    private static float Hash(int x, int y, int z)
    {
        var h = unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)));
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return ((h ^ (h >> 16)) % 2001u / 1000f) - 1f;
    }

    /// <summary>色ムラ。頂点カラーのアルファには、キャラクターなら <see cref="Part"/>、背景なら <see cref="Surface"/> の番号を入れる。肌にはムラを付けない。</summary>
    private Color Jitter(Color color, float amount)
    {
        // 1枚の面の中で塗り直すときは、材質の印が付いた色が渡ってくるので、そのまま引き継ぐ。
        var part = Materials?.GetValueOrDefault(color with { A = 1f }, Part) ?? Part;
        var alpha = Materials is not null && color.A < 1f ? color.A : Glowing ? PartKind.Glow.ToAlpha() : part != PartKind.Plain ? part.ToAlpha() : (int)Surface * SurfaceStep;
        if (Part == PartKind.Skin || (Part != PartKind.Plain && ValueJitter == 0f && HueJitter == 0f))
        {
            return color with { A = alpha };
        }

        color.ToHsv(out var h, out var s, out var v);
        h = Mathf.PosMod(h + (Next() * HueJitter * amount), 1f);
        s = Mathf.Clamp(s * (1f + (Next() * 0.06f * amount)), 0f, 1f);
        v = Mathf.Clamp(v * (1f + (Next() * ValueJitter * amount)), 0f, 1f);
        return Color.FromHsv(h, s, v, alpha);
    }

    private float Next() => (_random.NextSingle() * 2f) - 1f;

    private static float SignedPow(float value, float power) =>
        power == 1f ? value : Mathf.Sign(value) * Mathf.Pow(Mathf.Abs(value), power);
}
