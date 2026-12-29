namespace Els.Sim;

/// <summary>
/// 複数ファイターを同時に1ティック進め、体同士の押し出しと攻撃の当たりを解決する。
/// 状態は渡された <see cref="FighterState"/> の列だけで、これをコピーすればワールド全体を巻き戻せる。
/// </summary>
public static class CombatWorld
{
    /// <summary>作業領域をスタックに置くための上限。</summary>
    public const int MaxFighters = 16;

    /// <summary>当て続けている間、コンボ数を保持するティック数。</summary>
    public const int ComboTimeoutTicks = 90;

    /// <summary>ダウン確定時に最低限浮かせる初速。</summary>
    private const float KnockdownLaunchVelocity = 7f;

    /// <summary>空中の相手に浮かせのない技を当てたときの、落ちすぎを防ぐ浮き。</summary>
    private const float JuggleVelocity = 5.5f;

    /// <summary>押し出しの反復回数。3体以上が並んだときの押し合いを落ち着かせる。</summary>
    private const int PushIterations = 3;

    /// <summary>この距離以下の重なり・ずれは無視する。計算誤差で毎ティック動き続けるのを防ぐ。</summary>
    private const float PushEpsilon = 1e-4f;

    /// <param name="fighters">全ファイターの状態。その場で次のティックへ更新する。</param>
    /// <param name="inputs">各ファイターの入力。<paramref name="fighters"/> と同じ並び。</param>
    /// <param name="specs">各ファイターの性能。<paramref name="fighters"/> と同じ並び。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。</param>
    public static void Step(
        Span<FighterState> fighters,
        ReadOnlySpan<InputFrame> inputs,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events)
    {
        var count = fighters.Length;
        if (count > MaxFighters || inputs.Length != count || specs.Length != count || events.Length != count)
        {
            throw new ArgumentException($"各列の長さは同じで、{MaxFighters} 以下である必要があります。");
        }

        for (var i = 0; i < count; i++)
        {
            fighters[i] = FighterSim.Step(fighters[i], inputs[i], specs[i], map, out events[i]);
        }

        ResolvePushboxes(fighters, specs, map);
        ResolveHits(fighters, specs, events);
    }

    /// <summary>高さの重なる体同士を水平に押し離す。ダウン中・無敵中の相手と、頭上を飛び越える相手はすり抜ける。</summary>
    private static void ResolvePushboxes(Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map)
    {
        for (var iteration = 0; iteration < PushIterations; iteration++)
        {
            var moved = false;
            for (var a = 0; a < fighters.Length; a++)
            {
                for (var b = a + 1; b < fighters.Length; b++)
                {
                    moved |= PushApart(ref fighters[a], specs[a], ref fighters[b], specs[b], map);
                }
            }

            if (!moved)
            {
                return;
            }
        }
    }

    /// <returns>重なっていて押し離したら true。</returns>
    private static bool PushApart(ref FighterState a, FighterSpec aSpec, ref FighterState b, FighterSpec bSpec, LineMap map)
    {
        if (a.IsInvincible || b.IsInvincible || a.Y >= b.Y + bSpec.HurtboxHeight || b.Y >= a.Y + aSpec.HurtboxHeight)
        {
            return false;
        }

        // a から b への向き。ぴったり重なっているときは、並び順の早い a を左へ押す。
        var dir = b.S - a.S <= -PushEpsilon ? -1f : 1f;
        var overlap = ((aSpec.PushboxWidth + bSpec.PushboxWidth) * 0.5f) - (dir * (b.S - a.S));
        if (overlap <= PushEpsilon)
        {
            return false;
        }

        // 半分ずつ離し、壁際で a が下がれなかった分は b が、b が下がれなかった分は a が引き受ける。
        var aS = map.ClampS(a.S - (dir * overlap * 0.5f));
        var bS = map.ClampS(b.S + (dir * (overlap - MathF.Abs(aS - a.S))));
        a.S = map.ClampS(a.S - (dir * (overlap - MathF.Abs(bS - b.S))));
        b.S = bS;
        return true;
    }

    /// <summary>
    /// 全組み合わせの当たりを調べてからまとめて適用する。相打ちの結果が配列の並び順で変わらないようにするため。
    /// </summary>
    private static void ResolveHits(Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, Span<FighterEvents> events)
    {
        var count = fighters.Length;
        Span<Attack> attacks = stackalloc Attack[count];
        Span<bool> hits = stackalloc bool[count * count];
        var anyHit = false;

        for (var a = 0; a < count; a++)
        {
            ref readonly var attacker = ref fighters[a];
            if (attacker.HitstopTimer > 0 || !CombatBox.TryGetHitbox(attacker, specs[a], out var hitbox))
            {
                continue;
            }

            attacks[a] = new Attack(specs[a].Moves[attacker.ActiveMove].Hitbox, attacker.Facing, attacker.AttackInstanceId);
            for (var t = 0; t < count; t++)
            {
                ref readonly var target = ref fighters[t];
                if (t == a
                    || target.IsInvincible
                    || target.LastHitAttackId == attacker.AttackInstanceId
                    || !hitbox.Overlaps(CombatBox.GetHurtbox(target, specs[t])))
                {
                    continue;
                }

                hits[(a * count) + t] = true;
                anyHit = true;
            }
        }

        if (!anyHit)
        {
            return;
        }

        // 相打ちで攻撃側の更新が被弾側の技中断を打ち消さないよう、攻撃側を先にすべて適用する。
        for (var i = 0; i < hits.Length; i++)
        {
            if (hits[i])
            {
                var a = i / count;
                ApplyToAttacker(ref fighters[a], attacks[a].Hitbox, specs[a], ref events[a]);
            }
        }

        for (var i = 0; i < hits.Length; i++)
        {
            if (hits[i])
            {
                var t = i % count;
                ApplyToTarget(ref fighters[t], attacks[i / count], specs[t], ref events[t]);
            }
        }
    }

    private static void ApplyToAttacker(ref FighterState attacker, in HitboxDef hitbox, FighterSpec spec, ref FighterEvents events)
    {
        attacker.HitstopTimer = Math.Max(attacker.HitstopTimer, hitbox.HitstopTicks);
        attacker.MoveHitConnected = true;
        attacker.ComboCount++;
        attacker.ComboTimer = ComboTimeoutTicks;
        attacker.Mp = MathF.Min(spec.MaxMp, attacker.Mp + hitbox.MpGain);
        events |= FighterEvents.HitLanded;
    }

    private static void ApplyToTarget(ref FighterState target, in Attack attack, FighterSpec spec, ref FighterEvents events)
    {
        ref readonly var hitbox = ref attack.Hitbox;
        var airborne = !target.Grounded;
        FighterSim.InterruptByHit(ref target);

        target.LastHitAttackId = attack.InstanceId;
        target.HitstopTimer = Math.Max(target.HitstopTimer, hitbox.HitstopTicks);
        target.HitstunTimer = hitbox.HitstunTicks;
        target.Kd += hitbox.KnockdownValue;
        target.KdResetTimer = spec.KdResetDelayFrames;
        target.Facing = -attack.Facing;
        target.VelS = attack.Facing * hitbox.KnockbackS;
        target.StateTicks = 0;
        events |= FighterEvents.HitReceived;

        var spiked = airborne && hitbox.LaunchY < 0f;
        var knockdown = target.Kd >= spec.KdMax || hitbox.ForceKnockdown;
        if (knockdown)
        {
            target.WillKnockdown = true;
            events |= FighterEvents.KnockedDown;
        }

        if (!knockdown && !airborne && hitbox.LaunchY <= 0f)
        {
            target.Locomotion = FighterLocomotionState.Hitstun;
            return;
        }

        target.Locomotion = FighterLocomotionState.Launch;
        target.Grounded = false;
        target.BounceOnLanding = spiked;
        target.VelY = spiked ? hitbox.LaunchY
            : knockdown ? MathF.Max(hitbox.LaunchY, KnockdownLaunchVelocity)
            : hitbox.LaunchY > 0f ? hitbox.LaunchY
            : MathF.Max(target.VelY, JuggleVelocity);
        events |= FighterEvents.Launched;
    }

    /// <summary>当たりを調べた時点の攻撃内容。相打ちで攻撃者の状態が変わっても参照できるよう控えておく。</summary>
    private readonly struct Attack(HitboxDef hitbox, int facing, int instanceId)
    {
        public readonly HitboxDef Hitbox = hitbox;
        public readonly int Facing = facing;
        public readonly int InstanceId = instanceId;
    }
}
