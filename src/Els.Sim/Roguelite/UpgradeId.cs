namespace Els.Sim;

/// <summary>強化カードの種類。値は保存と <see cref="UpgradeStackCounts"/> の詰め方に使うので、並びを変えない。</summary>
public enum UpgradeId : byte
{
    /// <summary>カードなし（抽選の空き枠）。</summary>
    None,

    // --- 共通 ---
    PowerCrest,
    ManaSpring,
    GaleFeather,
    GuardCrystal,
    ArmorBreaker,
    ComboMastery,
    VampiricEdge,
    SkyWalker,
    Overdrive,

    // --- 大剣 ---
    IronGreatsword,
    WideSlash,

    // --- 弓 ---
    TripleShot,
    PiercingPrecision,

    // --- 杖 ---
    TwinFire,
    DeepMeditation,
}

/// <summary>カードの希少度。高いほど抽選に出にくい。</summary>
public enum UpgradeRarity : byte
{
    Common,
    Rare,
    Epic,
}
