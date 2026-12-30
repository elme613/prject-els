namespace Els.Sim;

/// <summary>武器種。攻撃ボタンで出る技と、4つのスキル枠の中身が変わる。</summary>
public enum WeaponKind : byte
{
    /// <summary>大剣。</summary>
    Greatsword = 0,

    /// <summary>弓。Z は蹴り、X は矢。</summary>
    Bow = 1,

    /// <summary>杖。Z は殴り、X は火球。</summary>
    Staff = 2,
}
