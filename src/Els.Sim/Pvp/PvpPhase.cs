namespace Els.Sim;

/// <summary>対戦の進行段階。</summary>
public enum PvpPhase : byte
{
    /// <summary>開始前の合図。誰も操作できない。</summary>
    Countdown,
    Fighting,
    Finished,
}
