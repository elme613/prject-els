using Godot;

namespace Els.Game.View;

/// <summary>背景の面の材質。<see cref="Character.LowPolyMeshBuilder.Surface"/> で面ごとに指定し、<see cref="SceneryShader"/> が質感を切り替える。</summary>
internal enum SurfaceKind
{
    /// <summary>石畳・石柱・祭壇など、加工された石。</summary>
    Stone,

    /// <summary>崖の岩肌・大岩・小石。</summary>
    Rock,

    /// <summary>踏み板・角材。木目は <see cref="Character.LowPolyMeshBuilder.GrainAxis"/> の向きに流れる。</summary>
    Wood,

    /// <summary>木の幹。</summary>
    Bark,

    /// <summary>土。</summary>
    Soil,

    /// <summary>樹冠・茂み・草の葉。</summary>
    Leaf,

    /// <summary>苔と芝。</summary>
    Moss,

    /// <summary>キノコなど、つるんとした柔らかい面。</summary>
    Smooth,
}

/// <summary>材質ごとの質感。</summary>
internal readonly record struct SurfacePreset
{
    /// <summary>使う凹凸の模様。</summary>
    public required SurfacePattern Pattern { get; init; }

    /// <summary>模様1枚分の大きさ(m)。</summary>
    public required float TileMeters { get; init; }

    /// <summary>縦（木目の長手）へ模様を引き伸ばす倍率。</summary>
    public float Stretch { get; init; } = 1f;

    /// <summary>法線マップの強さ。</summary>
    public required float NormalDepth { get; init; }

    /// <summary>ラフネスの下限（磨かれた出っ張り）と上限（窪み）。</summary>
    public required Vector2 Roughness { get; init; }

    /// <summary>鏡面反射の強さ。0.5 で一般的な非金属。</summary>
    public required float Specular { get; init; }

    /// <summary>凹凸の高さを、色の濃淡へ反映する強さ。</summary>
    public required float Relief { get; init; }

    /// <summary>裏から透ける光の割合。</summary>
    public float Backlight { get; init; }

    public SurfacePreset()
    {
    }

    public static SurfacePreset Get(SurfaceKind kind) => kind switch
    {
        SurfaceKind.Stone => new() { Pattern = SurfacePattern.Stone, TileMeters = 1.5f, NormalDepth = 0.75f, Roughness = new(0.65f, 0.85f), Specular = 0.45f, Relief = 0.4f },
        SurfaceKind.Rock => new() { Pattern = SurfacePattern.Stone, TileMeters = 2.6f, NormalDepth = 0.7f, Roughness = new(0.72f, 0.88f), Specular = 0.35f, Relief = 0.4f },
        SurfaceKind.Wood => new() { Pattern = SurfacePattern.Wood, TileMeters = 0.8f, Stretch = 2.2f, NormalDepth = 0.9f, Roughness = new(0.58f, 0.78f), Specular = 0.5f, Relief = 0.42f },
        SurfaceKind.Bark => new() { Pattern = SurfacePattern.Bark, TileMeters = 0.95f, Stretch = 1.5f, NormalDepth = 1f, Roughness = new(0.66f, 0.78f), Specular = 0.4f, Relief = 0.6f },
        SurfaceKind.Soil => new() { Pattern = SurfacePattern.Soil, TileMeters = 2.1f, NormalDepth = 0.85f, Roughness = new(0.85f, 0.95f), Specular = 0.2f, Relief = 0.42f },
        SurfaceKind.Leaf => new() { Pattern = SurfacePattern.Leaf, TileMeters = 1.5f, NormalDepth = 0.55f, Roughness = new(0.72f, 0.86f), Specular = 0.22f, Relief = 0.26f, Backlight = 0.3f },
        SurfaceKind.Moss => new() { Pattern = SurfacePattern.Moss, TileMeters = 1.1f, NormalDepth = 0.75f, Roughness = new(0.86f, 0.95f), Specular = 0.15f, Relief = 0.4f, Backlight = 0.2f },
        _ => new() { Pattern = SurfacePattern.Moss, TileMeters = 1.1f, NormalDepth = 0.12f, Roughness = new(0.5f, 0.62f), Specular = 0.45f, Relief = 0.06f, Backlight = 0.15f },
    };
}
