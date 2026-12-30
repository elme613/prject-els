namespace Els.Sim;

/// <summary>ダンジョンの進行段階。</summary>
public enum DungeonPhase : byte
{
    Wave1,

    /// <summary>エリア1を制圧し、エリア2へ移動中。</summary>
    GoToWave2,
    Wave2,

    /// <summary>エリア2を制圧し、ボスエリアへ移動中。</summary>
    GoToBoss,

    /// <summary>ボスの登場演出。互いに行動できない。</summary>
    BossIntro,
    BossFight,
    StageClear,
    GameOver,
}
