using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// チャプターごとの色と光。「森の古代遺跡」の形はそのままに、空・霧・太陽・葉・石・結晶の色だけを替えて時間帯の違いを見せる。
/// </summary>
internal sealed record StageTheme
{
    // --- 太陽（月） ---
    public required Color SunColor { get; init; }
    public required float SunEnergy { get; init; }

    /// <summary>光の向き（度）。X が見下ろす角度、Y が画面右からの回り込み。</summary>
    public required Vector2 SunAngles { get; init; }

    // --- 空と霧 ---
    public required Color SkyTop { get; init; }
    public required Color SkyHorizon { get; init; }
    public required Color SkyGround { get; init; }
    public required Color FogColor { get; init; }
    public required float FogDensity { get; init; }

    // --- 背景の塗り ---
    /// <summary>葉・草・苔を寄せる2色。木ごとに、この間の色を選ぶ。</summary>
    public Color FoliageA { get; init; } = Colors.White;
    public Color FoliageB { get; init; } = Colors.White;

    /// <summary>葉を上の2色へ寄せる強さ。0 なら元の色のまま。</summary>
    public float FoliageShift { get; init; }

    /// <summary>寄せた葉の明るさの倍率。</summary>
    public float FoliageValue { get; init; } = 1f;

    /// <summary>石・土・木に掛ける色。</summary>
    public Color SurfaceTint { get; init; } = Colors.White;

    /// <summary>影の側の、上を向いた面と下を向いた面の色（リニア）。</summary>
    public Vector3 SkyShade { get; init; } = new(0.325f, 0.35f, 0.42f);
    public Vector3 GroundShade { get; init; } = new(0.30f, 0.245f, 0.175f);

    // --- 結晶 ---
    public Color Crystal { get; init; } = new("5fe3e0");
    public Color CrystalDeep { get; init; } = new(0.03f, 0.46f, 0.55f);
    public Color CrystalBody { get; init; } = new(0.08f, 0.74f, 0.77f);
    public Color CrystalEdge { get; init; } = new(0.50f, 0.96f, 0.96f);
    public Color CrystalRidge { get; init; } = new(0.90f, 1f, 0.99f);
    public float CrystalGlow { get; init; } = 0.85f;

    /// <summary>結晶の周りを照らす光の倍率。</summary>
    public float CrystalLight { get; init; } = 1f;

    // --- 空気感 ---
    public Color ShaftColor { get; init; } = new(1f, 0.92f, 0.70f);
    public float ShaftStrength { get; init; } = 0.66f;
    public Color[] MoteColors { get; init; } = [new("ffb838"), new("ffdc80"), new("bff5b0")];

    /// <summary>CH.1 と練習場・オンライン。陽だまりの森の朝。光と空は PrototypeStage.tscn・ForestEnvironment.tres の値と同じ。</summary>
    public static StageTheme Morning { get; } = new()
    {
        SunColor = new Color(1f, 0.925f, 0.78f),
        SunEnergy = 1.2f,
        SunAngles = new Vector2(-44f, 40f),
        SkyTop = new Color(0.25f, 0.53f, 0.82f),
        SkyHorizon = new Color(0.72f, 0.87f, 0.9f),
        SkyGround = new Color(0.3f, 0.4f, 0.3f),
        FogColor = new Color(0.66f, 0.78f, 0.76f),
        FogDensity = 0.5f,
    };

    /// <summary>CH.2。黄昏の苔遺跡。</summary>
    public static StageTheme Dusk { get; } = new()
    {
        SunColor = new Color(1f, 0.72f, 0.46f),
        SunEnergy = 1.4f,
        SunAngles = new Vector2(-27f, 56f),
        SkyTop = new Color(0.36f, 0.33f, 0.56f),
        SkyHorizon = new Color(1f, 0.64f, 0.36f),
        SkyGround = new Color(0.42f, 0.27f, 0.2f),
        FogColor = new Color(0.93f, 0.6f, 0.4f),
        FogDensity = 0.58f,
        FoliageA = new Color("c9702c"),
        FoliageB = new Color("66743a"),
        FoliageShift = 0.8f,
        FoliageValue = 0.9f,
        SurfaceTint = new Color(0.74f, 0.79f, 0.84f),
        SkyShade = new Vector3(0.33f, 0.27f, 0.36f),
        GroundShade = new Vector3(0.3f, 0.2f, 0.17f),
        Crystal = new Color("ffb640"),
        CrystalDeep = new Color(0.66f, 0.25f, 0.03f),
        CrystalBody = new Color(0.98f, 0.58f, 0.1f),
        CrystalEdge = new Color(1f, 0.78f, 0.32f),
        CrystalRidge = new Color(1f, 0.93f, 0.66f),
        ShaftColor = new Color(1f, 0.68f, 0.34f),
        ShaftStrength = 0.6f,
        MoteColors = [new("ff8a30"), new("ffc25c"), new("ffe0a0")],
    };

    /// <summary>CH.3。月光の聖域。</summary>
    public static StageTheme Moonlight { get; } = new()
    {
        SunColor = new Color(0.66f, 0.79f, 1f),
        SunEnergy = 0.95f,
        SunAngles = new Vector2(-50f, -34f),
        SkyTop = new Color(0.04f, 0.06f, 0.2f),
        SkyHorizon = new Color(0.33f, 0.34f, 0.62f),
        SkyGround = new Color(0.1f, 0.11f, 0.22f),
        FogColor = new Color(0.36f, 0.34f, 0.6f),
        FogDensity = 0.62f,
        FoliageA = new Color("2a7a70"),
        FoliageB = new Color("37647c"),
        FoliageShift = 0.85f,
        FoliageValue = 0.5f,
        SurfaceTint = new Color(0.74f, 0.8f, 1f),
        SkyShade = new Vector3(0.2f, 0.24f, 0.42f),
        GroundShade = new Vector3(0.15f, 0.15f, 0.27f),
        Crystal = new Color("a99bff"),
        CrystalDeep = new Color(0.25f, 0.17f, 0.68f),
        CrystalBody = new Color(0.44f, 0.38f, 0.98f),
        CrystalEdge = new Color(0.62f, 0.66f, 1f),
        CrystalRidge = new Color(0.84f, 0.88f, 1f),
        CrystalGlow = 1f,
        CrystalLight = 1.35f,
        ShaftColor = new Color(0.58f, 0.72f, 1f),
        ShaftStrength = 0.34f,
        MoteColors = [new("8fa8ff"), new("c8b4ff"), new("d8f4ff")],
    };

    /// <summary>エリアボスの最奥聖域。深い蒼の中に、金の光とシアンの結晶を浮かべる。</summary>
    public static StageTheme Sanctum { get; } = new()
    {
        SunColor = new Color(1f, 0.83f, 0.5f),
        SunEnergy = 1.05f,
        SunAngles = new Vector2(-40f, 50f),
        SkyTop = new Color(0.02f, 0.05f, 0.17f),
        SkyHorizon = new Color(0.1f, 0.3f, 0.5f),
        SkyGround = new Color(0.04f, 0.09f, 0.18f),
        FogColor = new Color(0.1f, 0.24f, 0.42f),
        FogDensity = 0.72f,
        FoliageA = new Color("1f5a72"),
        FoliageB = new Color("274a78"),
        FoliageShift = 0.85f,
        FoliageValue = 0.5f,
        SurfaceTint = new Color(0.72f, 0.78f, 0.98f),
        SkyShade = new Vector3(0.14f, 0.23f, 0.42f),
        GroundShade = new Vector3(0.19f, 0.16f, 0.2f),
        Crystal = new Color("4ff2ff"),
        CrystalDeep = new Color(0.02f, 0.42f, 0.66f),
        CrystalBody = new Color(0.1f, 0.8f, 0.94f),
        CrystalEdge = new Color(1f, 0.9f, 0.56f),
        CrystalGlow = 1.15f,
        CrystalLight = 1.5f,
        ShaftColor = new Color(1f, 0.8f, 0.42f),
        ShaftStrength = 0.46f,
        MoteColors = [new("ffc84a"), new("ffe79c"), new("6ff0ff")],
    };

    /// <summary>休憩マップ。月明かりだけの暗い森で、焚き火の暖かい光を引き立てる。</summary>
    public static StageTheme RestNight { get; } = new()
    {
        SunColor = new Color(0.56f, 0.72f, 1f),
        SunEnergy = 0.5f,
        SunAngles = new Vector2(-48f, -38f),
        SkyTop = new Color(0.012f, 0.022f, 0.075f),
        SkyHorizon = new Color(0.07f, 0.115f, 0.25f),
        SkyGround = new Color(0.03f, 0.045f, 0.09f),
        FogColor = new Color(0.06f, 0.1f, 0.21f),
        FogDensity = 0.66f,
        FoliageA = new Color("1f4f52"),
        FoliageB = new Color("274a63"),
        FoliageShift = 0.8f,
        FoliageValue = 0.5f,
        SurfaceTint = new Color(0.68f, 0.76f, 0.96f),
        SkyShade = new Vector3(0.1f, 0.14f, 0.27f),
        GroundShade = new Vector3(0.07f, 0.075f, 0.14f),
        Crystal = new Color("7fb4ff"),
        CrystalDeep = new Color(0.08f, 0.2f, 0.6f),
        CrystalBody = new Color(0.22f, 0.46f, 0.95f),
        CrystalEdge = new Color(0.5f, 0.74f, 1f),
        CrystalRidge = new Color(0.82f, 0.92f, 1f),
        CrystalLight = 0.8f,
        ShaftColor = new Color(0.5f, 0.68f, 1f),
        ShaftStrength = 0.16f,
        MoteColors = [new("ffd873"), new("d8f08a"), new("9fc4ff")],
    };

    public static StageTheme Get(int chapter, NodeKind node) => node switch
    {
        NodeKind.AreaBoss => Sanctum,
        NodeKind.Rest => RestNight,
        _ => chapter switch
        {
            2 => Dusk,
            >= 3 => Moonlight,
            _ => Morning,
        },
    };
}

/// <summary>フロアごとの風景の型。</summary>
internal enum SceneryArchetype
{
    /// <summary>密林。木々と草花が豊かで、遺跡は控えめ。</summary>
    DenseForest,

    /// <summary>遺跡回廊。石柱・アーチ・石垣が並び、木は少なめ。</summary>
    RuinCorridor,

    /// <summary>クリスタル群生地。大小の結晶が道沿いと奥に点在する。</summary>
    CrystalGrove,

    /// <summary>見晴らしの尾根。中景を開け、遠くの木々と空を見せる。</summary>
    OpenRidge,
}

/// <summary>風景の型ごとの、飾りの密度と配置。</summary>
internal readonly record struct SceneryDensity
{
    /// <summary>木と茂みの間隔(m)と、木を植える奥行きの範囲。</summary>
    public required float TreeStep { get; init; }
    public required float TreeNear { get; init; }
    public required float TreeFar { get; init; }
    public required float BushStep { get; init; }

    public required float GrassStep { get; init; }
    public required float MushroomStep { get; init; }

    public required int Pillars { get; init; }
    public required int Arches { get; init; }

    /// <summary>崩れた石垣の数。</summary>
    public int Walls { get; init; }
    public required float RubbleStep { get; init; }

    /// <summary>結晶の群れの間隔(m)・大きさの上限・奥行きの上限。</summary>
    public required float CrystalStep { get; init; }
    public required float CrystalSize { get; init; }
    public required float CrystalFar { get; init; }

    /// <summary>奥の草地が上る勾配と、遠くの丘の高さの倍率。下げるほど空が広く見える。</summary>
    public float BackSlope { get; init; } = DefaultBackSlope;
    public float HillScale { get; init; } = 1f;

    public const float DefaultBackSlope = 0.085f;

    public SceneryDensity()
    {
    }

    /// <summary>練習場・オンライン。</summary>
    public static SceneryDensity Default { get; } = new()
    {
        TreeStep = 0.85f, TreeNear = 4.2f, TreeFar = 13f, BushStep = 1.3f, GrassStep = 0.4f, MushroomStep = 2.7f,
        Pillars = 9, Arches = 2, RubbleStep = 6f, CrystalStep = 5.3f, CrystalSize = 1.25f, CrystalFar = 5.3f,
    };

    /// <summary>休憩マップ。野営地の周りを空け、奥の木々の間から夜空を覗かせる。</summary>
    public static SceneryDensity RestCamp { get; } = Default with
    {
        TreeStep = 0.95f, TreeNear = 9.5f, TreeFar = 16f, BushStep = 1f, GrassStep = 0.24f, MushroomStep = 2.2f, Pillars = 0, Arches = 0,
        BackSlope = -0.02f, HillScale = 0.55f,
    };

    public static SceneryDensity Get(SceneryArchetype archetype) => archetype switch
    {
        SceneryArchetype.DenseForest => Default with
        {
            TreeStep = 0.56f, TreeNear = 4f, BushStep = 0.75f, GrassStep = 0.27f, MushroomStep = 1.5f,
            Pillars = 3, Arches = 0, RubbleStep = 11f, CrystalStep = 9.5f, CrystalSize = 0.9f,
        },
        SceneryArchetype.RuinCorridor => Default with
        {
            TreeStep = 1.9f, TreeNear = 8f, BushStep = 2.4f, GrassStep = 0.55f, MushroomStep = 5f,
            Pillars = 17, Arches = 4, Walls = 7, RubbleStep = 2.9f, CrystalStep = 8f, CrystalSize = 1f,
        },
        SceneryArchetype.CrystalGrove => Default with
        {
            TreeStep = 1.35f, TreeNear = 7f, BushStep = 2f, GrassStep = 0.5f, MushroomStep = 3.4f,
            Pillars = 4, Arches = 0, RubbleStep = 7f, CrystalStep = 1.05f, CrystalSize = 3f, CrystalFar = 8.5f,
        },
        _ => Default with
        {
            TreeStep = 2.1f, TreeNear = 12.5f, TreeFar = 16.5f, BushStep = 3.2f, GrassStep = 0.32f, MushroomStep = 4.2f,
            Pillars = 2, Arches = 1, RubbleStep = 9f, CrystalStep = 10f, CrystalSize = 0.9f, BackSlope = -0.05f, HillScale = 0.5f,
        },
    };
}
