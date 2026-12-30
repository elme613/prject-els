namespace Els.Sim;

/// <summary>1ティック分の論理ボタン。キー割り当てはView層の責務。</summary>
[Flags]
public enum InputButtons : uint
{
    None = 0,
    Left = 1u << 0,
    Right = 1u << 1,
    Up = 1u << 2,
    Down = 1u << 3,
    Jump = 1u << 4,
    AttackZ = 1u << 5,
    AttackX = 1u << 6,
    Skill1 = 1u << 7,
    Skill2 = 1u << 8,
    Skill3 = 1u << 9,
    Skill4 = 1u << 10,

    /// <summary>押し続けている間、方向入力でダッシュする（既定は Shift）。</summary>
    Dash = 1u << 11,

    /// <summary>やる気スタックを消費して本気モードになる（既定は Ctrl）。</summary>
    SeriousMode = 1u << 12,
}
