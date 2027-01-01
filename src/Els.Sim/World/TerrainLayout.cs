namespace Els.Sim;

/// <summary>地面の起伏の型。</summary>
public enum GroundShape : byte
{
    Flat,
    Uphill,
    Downhill,
    SteppedAscent,
    SteppedDescent,
    HillRidge,
    ValleyArena,
}

/// <summary>足場の配置の型。</summary>
public enum PlatformTemplate : byte
{
    CentralCanopy,
    SteppingStones,
    StairsRight,
    StairsLeft,
    TwinTowers,
    LowBridge,

    /// <summary>左右の高台と、中央の広い空間。</summary>
    ArenaWings,

    /// <summary>1段目と2段目を交互に渡っていく足場。</summary>
    Zigzag,

    /// <summary>両端の下がったアーチ橋の連なり。</summary>
    ArchBridges,

    /// <summary>道中分岐: 跳び乗るデッキと、中央の2段目。</summary>
    SplitStandard,

    /// <summary>道中分岐: デッキの両側に2段目の櫓が立つ。</summary>
    SplitTowers,

    /// <summary>道中分岐: デッキの上に、長い2段目が続く。</summary>
    SplitSkyway,
}

/// <summary>1ステージ分の地形。足場の高さは <paramref name="GroundProfile"/> の起伏に合わせてある。</summary>
/// <param name="GroundProfile">地面の起伏。平地なら空。</param>
public sealed record TerrainLayout(
    PlatformDef[] Platforms, MidSplitDef? MidSplit, GroundPoint[] GroundProfile, GroundShape Shape, PlatformTemplate Template);
