namespace Els.Sim;

/// <summary>ライン座標(s, y)上の軸平行な矩形。判定とデバッグ描画の両方が同じ値を使う。</summary>
public readonly record struct CombatBox(float MinS, float MaxS, float MinY, float MaxY)
{
    public float CenterS => (MinS + MaxS) * 0.5f;

    public float CenterY => (MinY + MaxY) * 0.5f;

    public float Width => MaxS - MinS;

    public float Height => MaxY - MinY;

    public static CombatBox GetHurtbox(in FighterState state, FighterSpec spec)
    {
        var halfWidth = spec.HurtboxWidth * 0.5f;
        return new CombatBox(state.S - halfWidth, state.S + halfWidth, state.Y, state.Y + spec.HurtboxHeight);
    }

    /// <summary>攻撃判定が出ているティックなら、その矩形を返す。</summary>
    public static bool TryGetHitbox(in FighterState state, FighterSpec spec, out CombatBox box) =>
        TryGetHitbox(state, spec, out box, out _, out _);

    /// <summary>攻撃判定が出ているティックなら、その矩形と定義を返す。</summary>
    /// <param name="hitIndex">何段目の判定か（0始まり）。</param>
    public static bool TryGetHitbox(
        in FighterState state, FighterSpec spec, out CombatBox box, out HitboxDef def, out int hitIndex)
    {
        box = default;
        def = default;
        hitIndex = 0;
        if (state.ActiveMove == MoveId.None || !spec.Moves[state.ActiveMove].TryGetHitboxAt(state.MoveTick, out def, out hitIndex))
        {
            return false;
        }

        var s = state.S + (state.Facing * def.OffsetS);
        var y = state.Y + def.OffsetY;
        box = new CombatBox(s - (def.Width * 0.5f), s + (def.Width * 0.5f), y - (def.Height * 0.5f), y + (def.Height * 0.5f));
        return true;
    }

    public bool Overlaps(in CombatBox other) =>
        MinS <= other.MaxS && other.MinS <= MaxS && MinY <= other.MaxY && other.MinY <= MaxY;

    /// <summary>重なっている2つの矩形の共通部分。ヒット演出の位置に使う。</summary>
    public CombatBox Intersect(in CombatBox other) => new(
        MathF.Max(MinS, other.MinS),
        MathF.Min(MaxS, other.MaxS),
        MathF.Max(MinY, other.MinY),
        MathF.Min(MaxY, other.MaxY));
}
