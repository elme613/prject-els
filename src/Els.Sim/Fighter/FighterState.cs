namespace Els.Sim;

/// <summary>
/// ファイター1体の全状態。参照型を含まない値型なので、代入だけでスナップショット／ロールバックでき、
/// record struct の等値比較で全フィールドの一致を検証できる。
/// </summary>
public record struct FighterState
{
    public const byte PlayerTeam = 0;
    public const byte EnemyTeam = 1;

    /// <summary>杖を持って立ち止まってから、集中モードに入るまでのティック数。</summary>
    public const int MeditationStartTicks = 90;

    /// <summary>テレポート直後の与ダメージ強化が続くティック数（3秒）。</summary>
    public const int TeleportBuffDurationTicks = 180;

    /// <summary><see cref="MpGainBuffTimer"/> が残っている間の、MP回収量の倍率。</summary>
    public const float MpGainBuffScale = 2f;

    /// <summary>やる気ゲージが満タンになる量。満タンでスタックが1つ溜まる。</summary>
    public const float MotivationGaugeMax = 100f;

    /// <summary>やる気スタックの最大数。</summary>
    public const int MaxMotivationStacks = 3;

    /// <summary>本気モードへの変身にかかるティック数（0.5秒）。この間は暗転し、本人も動けない。</summary>
    public const int SeriousTransformTicks = 30;

    /// <summary>本気モード発動時の暗転のティック数（全体で1秒）。変身を引いた30fが、本人の有利フレームになる。</summary>
    public const int SeriousFreezeTicks = 60;

    /// <summary>本気モードの持続ティック数（20秒）。</summary>
    public const int SeriousModeTicks = 1200;

    /// <summary>本気モード中の与ダメージ倍率。</summary>
    public const float SeriousDamageScale = 1.25f;

    /// <summary>コアが露出している間の、被ダメージの倍率。</summary>
    public const float CoreExposedDamageScale = 1.5f;

    public int Tick;

    /// <summary>陣営（<see cref="PlayerTeam"/> / <see cref="EnemyTeam"/>）。同じ陣営の攻撃は当たらない。</summary>
    public byte Team;

    /// <summary>撃破後に復帰する位置。</summary>
    public float SpawnS;
    public float SpawnY;

    // --- 運動 ---
    public float S;
    public float Y;
    public float VelS;
    public float VelY;

    /// <summary>向き。+1 = s増加方向、-1 = s減少方向。</summary>
    public int Facing;

    public bool Grounded;

    // --- ステート ---
    public FighterLocomotionState Locomotion;

    /// <summary>現在のステートに入ってからの経過ティック。</summary>
    public int StateTicks;

    public int LandingTimer;

    /// <summary>
    /// ダッシュの勢いが残っているか。勢いの向きは <see cref="Facing"/> で表し、
    /// 空中で逆方向を入力すると解除される（<see cref="VelS"/> は一時的に逆向きに残る）。
    /// </summary>
    public bool DashMomentum;

    /// <summary>暗転スキル中に維持する、ダッシュコマンドの慣性速度。それ以外で出した場合は0（上書き）。</summary>
    public float SkillInertiaVelS;

    /// <summary>踏み込みの方向。技の途中で振り向いても踏み込み自体は元の方向へ進む。</summary>
    public int AttackStepDir;

    /// <summary>反転三角飛びを出せるか。ダッシュジャンプで得て、発動・上昇の減速（<see cref="FighterSpec.ReverseJumpMinVelY"/> 未満）・空中ダッシュ・急降下・着地で失う（1滞空1回）。</summary>
    public bool CanReverseJump;

    /// <summary>この滞空中に使った空中ジャンプの回数。着地で 0 に戻る。</summary>
    public int AirJumpsUsed;

    // --- 入力履歴 ---
    public InputButtons PrevButtons;

    /// <summary>左右同時押しを後押し優先で解決した移動方向（-1, 0, +1）。</summary>
    public int MoveDir;

    public int DoubleTapDir;
    public int DoubleTapTimer;
    public bool DoubleTapReleased;

    // --- 猶予・すり抜け ---
    public int JumpBufferTimer;
    public int CoyoteTimer;
    public int DropThroughTimer;

    /// <summary>すり抜け中の足場の高さ（<see cref="DropThroughTimer"/> &gt; 0 の間だけ有効）。</summary>
    public float DropThroughY;

    // --- 攻撃 ---
    public MoveId ActiveMove;

    /// <summary>技の経過ティック。出した瞬間が 1。空中技は <see cref="MoveDef.TotalTicks"/> で止まり、着地まで最後のポーズを保つ。</summary>
    public int MoveTick;

    /// <summary>今の技が1体以上に当たったか。ダッシュ・ジャンプキャンセルの条件になる。</summary>
    public bool MoveHitConnected;

    /// <summary>技を出すたびに増える番号。同じ攻撃が同じ相手に重ねて当たるのを防ぐ。</summary>
    public int AttackInstanceId;

    /// <summary>空中攻撃の動作と判定を保ったまま急降下しているか。次段への派生・着地・被弾で解ける。</summary>
    public bool AttackFastFalling;

    /// <summary>今の技はMP不足で出したため、飛び道具が出ないか。モーションと反動はそのまま取る。</summary>
    public bool MoveProjectileSuppressed;

    /// <summary>今の技を出した高さ。着地の衝撃を持つ技は、これより高い足場をすり抜けて落ちる。</summary>
    public float AttackStartY;

    /// <summary>今の技のスーパーアーマー区間（<see cref="MoveDef.HasSuperArmorAt"/>）にいるか。</summary>
    public bool MoveSuperArmor;

    /// <summary>技によらず付いたスーパーアーマーの残りティック。</summary>
    public int SuperArmorTimer;

    /// <summary>今の技を溜めているティック数。</summary>
    public int ChargeTicks;

    /// <summary>溜めている間に決めた発射角度（度）。上向きが正。技が終わると 0 に戻る。</summary>
    public float AimAngleDeg;

    // --- スキルの再使用待ち（残りティック） ---
    public int SkillCd0;
    public int SkillCd1;
    public int SkillCd2;
    public int SkillCd3;

    // --- 戦闘の先行入力 ---
    /// <summary>先行入力されたスキルのボタン（<see cref="SkillBufferTimer"/> &gt; 0 の間だけ有効）。</summary>
    public InputButtons SkillBufferButton;
    public int SkillBufferTimer;

    /// <summary>先行入力された本気モードの残りティック。スキルと同じくコマンド行動をキャンセルできる。</summary>
    public int SeriousBufferTimer;

    public InputButtons AttackBufferButton;
    public int AttackBufferTimer;

    /// <summary>技・ヒットストップ中に成立したダブルタップの方向（<see cref="DashBufferTimer"/> &gt; 0 の間だけ有効）。</summary>
    public int DashBufferDir;
    public int DashBufferTimer;

    // --- 被弾 ---
    public int Hp;

    /// <summary>残りヒットストップ。この間は入力の記録と、スキルの再使用待ち・MPの自然回復だけが進む。</summary>
    public int HitstopTimer;
    public int HitstunTimer;
    public int DownTimer;
    public int WakeupTimer;
    public int InvincibleTimer;

    /// <summary>蓄積ダウン値。</summary>
    public float Kd;
    public int KdResetTimer;

    /// <summary>次に着地したときダウンするか。</summary>
    public bool WillKnockdown;

    /// <summary>次に着地したとき一度跳ね返るか（叩き落とし）。</summary>
    public bool BounceOnLanding;

    /// <summary>最近受けた攻撃。同じ攻撃が重ねて当たるのを防ぐ。</summary>
    public HitHistory RecentHits;

    // --- コンボ・MP ---
    public int ComboCount;
    public int ComboTimer;
    public float Mp;

    /// <summary>攻撃を当てたとき・受けたときのMP回収量が増える残りティック。</summary>
    public int MpGainBuffTimer;

    /// <summary>やる気ゲージ（0〜<see cref="MotivationGaugeMax"/>）。満タンでスタックが1つ溜まり、ゲージは0に戻る。</summary>
    public float MotivationGauge;

    /// <summary>溜まっているやる気スタック（最大 <see cref="MaxMotivationStacks"/>）。</summary>
    public int MotivationStacks;

    /// <summary>本気モードへの変身の残りティック。0 より大きい間は動けない。</summary>
    public int SeriousTransformTimer;

    /// <summary>本気モードの残りティック。変身が終わってから減り始める。</summary>
    public int SeriousModeTimer;

    /// <summary>着地した瞬間に衝撃波を出す技を出しているか。技が終わっても着地まで残る。</summary>
    public bool PendingLandingShockwave;

    /// <summary>カウンターが成立して切り上げへ移ったか。成立するまで判定は出ない。</summary>
    public bool CounterTriggered;

    /// <summary>アーマゲドンブレードの巨大な剣が残る残りティック（30秒）。見た目だけに効く。</summary>
    public int GiantSwordTimer;

    /// <summary>本気モード中か（変身中は含まない）。</summary>
    public readonly bool IsSeriousMode => SeriousModeTimer > 0 && SeriousTransformTimer <= 0;

    /// <summary>今の与ダメージ倍率。</summary>
    public readonly float DamageScale => IsSeriousMode ? SeriousDamageScale : 1f;

    /// <summary>やる気ゲージを増やす。満タンごとにスタックが溜まり、最大まで溜まるとゲージも満タンで止まる。</summary>
    public void AddMotivation(float amount)
    {
        if (amount <= 0f || MotivationStacks >= MaxMotivationStacks)
        {
            return;
        }

        MotivationGauge += amount;
        while (MotivationGauge >= MotivationGaugeMax && MotivationStacks < MaxMotivationStacks)
        {
            MotivationGauge -= MotivationGaugeMax;
            MotivationStacks++;
        }

        if (MotivationStacks >= MaxMotivationStacks)
        {
            MotivationGauge = MotivationGaugeMax;
        }
    }

    /// <summary>
    /// 杖を持って地上で立ち止まっているティック数。<see cref="FighterSpec.MeditationStartTicks"/> に達すると集中モードに入り、
    /// 以降は <see cref="MeditationStartTicks"/> のまま止まる。
    /// </summary>
    public int MeditationTicks;

    /// <summary>テレポート直後の与ダメージ強化（<see cref="BuildModifiers.TeleportDamageMultiplier"/>）の残りティック。</summary>
    public int TeleportBuffTimer;

    /// <summary>コアが露出している残りティック。0 より大きい間は、被ダメージが <see cref="CoreExposedDamageScale"/> 倍になる。</summary>
    public int CoreExposedTimer;

    /// <summary>コアが露出しているか（エリアボスのギミックを避けた後の攻め時）。</summary>
    public readonly bool IsCoreExposed => CoreExposedTimer > 0;

    /// <summary>杖の集中モード中か。MPの自然回復が速くなる。</summary>
    public readonly bool IsMeditating => MeditationTicks >= MeditationStartTicks;

    /// <summary>急降下中か。空中攻撃を出しながらの急降下も含む。</summary>
    public readonly bool IsFastFalling => Locomotion == FighterLocomotionState.FastFall || AttackFastFalling;

    /// <summary>最後に受けた攻撃の <see cref="AttackInstanceId"/>。</summary>
    public readonly int LastHitAttackId => RecentHits.Slot0.AttackInstanceId;

    /// <summary>撃破されたか。復帰するまで行動できず、攻撃も当たらない。</summary>
    public readonly bool IsDefeated => Hp <= 0;

    /// <summary>復帰しないファイター（<see cref="FighterSpec.VanishesOnDefeat"/>）が、倒れて消えた後か。まだ出現していない枠もこの状態で表す。</summary>
    public readonly bool IsVanished => IsDefeated && Locomotion == FighterLocomotionState.Down && DownTimer <= 0;

    /// <summary>被弾してものけぞらず、行動を続けられるか。</summary>
    public readonly bool IsSuperArmor => MoveSuperArmor || SuperArmorTimer > 0;

    public readonly bool IsInvincible =>
        InvincibleTimer > 0 || IsDefeated
        || Locomotion is FighterLocomotionState.Down or FighterLocomotionState.Wakeup or FighterLocomotionState.Roll;

    /// <summary>のけぞり〜起き上がりの、操作を受け付けない状態か。</summary>
    public readonly bool IsReacting => Locomotion is FighterLocomotionState.Hitstun or FighterLocomotionState.Launch
        or FighterLocomotionState.Down or FighterLocomotionState.Wakeup or FighterLocomotionState.Roll;

    /// <summary>今のMP回収量の倍率。</summary>
    public readonly float MpGainScale => MpGainBuffTimer > 0 ? MpGainBuffScale : 1f;

    public readonly int GetSkillCooldown(int slot) => slot switch
    {
        0 => SkillCd0,
        1 => SkillCd1,
        2 => SkillCd2,
        3 => SkillCd3,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null),
    };

    public void SetSkillCooldown(int slot, int ticks)
    {
        switch (slot)
        {
            case 0: SkillCd0 = ticks; break;
            case 1: SkillCd1 = ticks; break;
            case 2: SkillCd2 = ticks; break;
            case 3: SkillCd3 = ticks; break;
            default: throw new ArgumentOutOfRangeException(nameof(slot), slot, null);
        }
    }

    /// <summary>全スキルの再使用待ちをなくす（デバッグ用）。</summary>
    public void ResetSkillCooldowns() => SkillCd0 = SkillCd1 = SkillCd2 = SkillCd3 = 0;

    /// <summary>HPを最大値まで回復する。撃破された後は生き返らない。</summary>
    internal void Heal(int amount, FighterSpec spec)
    {
        if (!IsDefeated)
        {
            Hp = Math.Min(Hp + amount, spec.MaxHp);
        }
    }

    /// <summary>HPとMPを最大まで戻す（デバッグ用）。</summary>
    public void RefillResources(FighterSpec spec)
    {
        Hp = spec.MaxHp;
        Mp = spec.MaxMp;
        MotivationGauge = MotivationGaugeMax;
        MotivationStacks = MaxMotivationStacks;
    }

    /// <summary>本床の上に立った初期状態を作る。</summary>
    /// <param name="hp">null なら <see cref="FighterSpec.Default"/> の最大HP。</param>
    public static FighterState CreateGrounded(LineMap map, float s, int facing = 1, byte team = PlayerTeam, int? hp = null) => new()
    {
        Team = team,
        Hp = hp ?? FighterSpec.Default.MaxHp,
        S = map.ClampS(s),
        Y = map.GroundY,
        SpawnS = map.ClampS(s),
        SpawnY = map.GroundY,
        Facing = facing < 0 ? -1 : 1,
        Grounded = true,
        Locomotion = FighterLocomotionState.Idle,
    };

    /// <summary>まだ出現していない枠を作る。当たりも押し出しも起きない。</summary>
    public static FighterState CreateVanished(LineMap map, float s, byte team = EnemyTeam) =>
        CreateGrounded(map, s, -1, team, hp: 0) with { Locomotion = FighterLocomotionState.Down };

    /// <summary>性能に応じたHPと初期MPで、本床の上に立った初期状態を作る。</summary>
    public static FighterState CreateGrounded(LineMap map, float s, FighterSpec spec, int facing = 1, byte team = PlayerTeam) =>
        CreateGrounded(map, s, facing, team, spec.MaxHp) with { Mp = spec.StartingMp };
}
