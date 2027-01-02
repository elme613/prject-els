namespace Els.Game.Character;

/// <summary>
/// キャラクター・武器・敵の面の材質。<see cref="LowPolyMeshBuilder.Part"/> で面ごとに指定し、<see cref="LowPolyShader"/> が質感を切り替える。
/// 値の <see cref="PartKinds.Step"/> 倍を、頂点カラーのアルファに入れて渡す。背景の <see cref="View.SurfaceKind"/> は 0.14 以下しか使わないので重ならない。
/// </summary>
internal enum PartKind
{
    /// <summary>石・殻・塗料など、どれにも当てはまらない面。</summary>
    Plain = 0,

    /// <summary>自分で光る面（炎や氷の刃・宝石・天使の輪）。</summary>
    Glow = 6,

    /// <summary>塗装した木（弓・杖の柄・こん棒）。</summary>
    Wood = 7,

    Hair = 8,

    /// <summary>服・フード・マントなどの布とフェルト。</summary>
    Felt = 9,

    /// <summary>毛糸の編み物（ニット帽・ミトン・くしゅくしゅソックス）。</summary>
    Knit = 10,

    /// <summary>靴・飾り玉などの、つやのあるエナメル。</summary>
    Gloss = 11,

    /// <summary>ベルト・握りなどの革。</summary>
    Leather = 12,

    /// <summary>刃・鍔・バックルなどの金属。</summary>
    Metal = 13,

    /// <summary>首や手足の肌。色ムラを付けず、面の間の角も立てない。</summary>
    Skin = 14,

    /// <summary>顔テクスチャを重ねる、頭の前面。</summary>
    Face = 20,
}

internal static class PartKinds
{
    /// <summary>頂点カラーのアルファに入れる、<see cref="PartKind"/> の番号1つ分。</summary>
    public const float Step = 0.05f;

    public static float ToAlpha(this PartKind part) => (int)part * Step;
}
