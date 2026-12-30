namespace Els.Sim;

/// <summary>1ティック中に起きた出来事。演出用の出力であり、Simの状態には含めない。</summary>
[Flags]
public enum FighterEvents : uint
{
    None = 0,
    Jumped = 1u << 0,
    DashJumped = 1u << 1,
    DashStarted = 1u << 2,
    FastFallStarted = 1u << 3,
    Landed = 1u << 4,
    DroppedThrough = 1u << 5,
    LeftGround = 1u << 6,

    /// <summary>反転三角飛び。<see cref="Jumped"/> と同時に立つ。</summary>
    ReverseJumped = 1u << 7,

    AttackStarted = 1u << 8,

    /// <summary>自分の攻撃が当たった。</summary>
    HitLanded = 1u << 9,

    /// <summary>攻撃を受けた。</summary>
    HitReceived = 1u << 10,

    /// <summary>攻撃を受けて浮いた。</summary>
    Launched = 1u << 11,

    /// <summary>着地後のダウンが確定した。</summary>
    KnockedDown = 1u << 12,
    WakeupStarted = 1u << 13,

    /// <summary>急降下、または急降下攻撃のまま着地した。<see cref="Landed"/> と同時に立つ。</summary>
    FastFallLanded = 1u << 14,

    /// <summary>攻撃を受けたが、スーパーアーマーで耐えて行動を続けた。このとき <see cref="HitReceived"/> は立たない。</summary>
    SuperArmorAbsorbed = 1u << 15,

    /// <summary>スキルを出した。<see cref="AttackStarted"/> と同時に立つ。</summary>
    SkillActivated = 1u << 16,

    /// <summary>HPが尽きた。</summary>
    Defeated = 1u << 17,

    /// <summary>撃破から復帰し、初期位置へ移った。</summary>
    Respawned = 1u << 18,

    /// <summary>瞬間移動した。位置が不連続に変わるので、描画の補間を切る目印にする。</summary>
    Teleported = 1u << 19,

    /// <summary>やる気スタックを消費して本気モードへの変身を始めた。</summary>
    SeriousModeActivated = 1u << 20,
}
