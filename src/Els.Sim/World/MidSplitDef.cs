namespace Els.Sim;

/// <summary>
/// 戦闘ステージの道中で、地上ルート（メインライン）と足場ルート（上ルート <c>Path3D</c>）が
/// 別の道へ分岐し、最後に合流する区間の定義。
/// </summary>
/// <param name="SplitStartS">分岐が始まる位置(s)。この点で両ルートの位置と向きが一致する。</param>
/// <param name="SplitEndS">合流が完了する位置(s)。この点で再び両ルートが1本に合流する。</param>
/// <param name="UpperLateralOffset">上ルートが奥行き方向へ離れる最大距離(m)。負が画面奥側。</param>
public readonly record struct MidSplitDef(float SplitStartS, float SplitEndS, float UpperLateralOffset = -3.8f)
{
    /// <summary>奥行きの差がこの距離(m)以下なら、同じ道の上にいるとみなす。</summary>
    public const float MergeLateralThreshold = 0.65f;

    public bool ContainsS(float s) => s >= SplitStartS && s <= SplitEndS;

    /// <summary>奥行きレーン（0 = 手前、それ以外 = 奥）の、メインラインからの横ずれ(m)。</summary>
    public float GetLateralOffset(float s, byte depthLane) =>
        depthLane != 0 && ContainsS(s) ? UpperLateralOffset * GetCurveWeight(s) : 0f;

    /// <summary>手前と奥の道が離れていて、行き来できない位置か。</summary>
    public bool IsDepthSeparated(float s) =>
        ContainsS(s) && MathF.Abs(UpperLateralOffset * GetCurveWeight(s)) > MergeLateralThreshold;

    /// <summary>2者の奥行きが揃っていて、押し合いや攻撃が届くか。同じ道の上なら、道の曲がりによる横ずれの差は問わない。</summary>
    public bool AreDepthsAligned(float sA, byte laneA, float sB, byte laneB) =>
        laneA == laneB
        || MathF.Abs(GetLateralOffset(sA, laneA) - GetLateralOffset(sB, laneB)) <= MergeLateralThreshold;

    /// <summary>
    /// 位置 <paramref name="s"/> における上ルートの横方向カーブ係数（0〜1）。
    /// 始点・終点で 0（かつ勾配 0）になり、中央区間は 1.0 を保って平行に離れた別ルートとして見える。
    /// </summary>
    public float GetCurveWeight(float s)
    {
        var span = SplitEndS - SplitStartS;
        if (span <= 0.001f || s <= SplitStartS || s >= SplitEndS)
        {
            return 0f;
        }

        var t = (s - SplitStartS) / span;
        const float transition = 0.28f;
        if (t < transition)
        {
            var u = t / transition;
            return u * u * (3f - (2f * u));
        }

        if (t > 1f - transition)
        {
            var u = (1f - t) / transition;
            return u * u * (3f - (2f * u));
        }

        return 1f;
    }
}