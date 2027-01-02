namespace Els.Sim;

/// <summary>
/// 複数ファイターを同時に1ティック進め、体同士の押し出しと攻撃の当たり、スキルの暗転を解決する。
/// 状態は渡された <see cref="FighterState"/> の列と <see cref="WorldState"/> だけで、これをコピーすればワールド全体を巻き戻せる。
/// </summary>
public static class CombatWorld
{
    /// <summary>
    /// 作業領域をスタックに置くための上限。4人協力の 4 + 雑魚 18 + ボス 1 が収まる数にする。
    /// <see cref="ProjectileState.HitTargets"/> が1人1ビットなので、32 より増やせない。
    /// </summary>
    public const int MaxFighters = 24;

    /// <summary>飛び道具の枠の推奨数。連射と矢の雨が重なっても足りる。</summary>
    public const int MaxProjectiles = 32;

    /// <summary>当て続けている間、コンボ数を保持するティック数。</summary>
    public const int ComboTimeoutTicks = 90;

    /// <summary>ダウン確定時に最低限浮かせる初速。</summary>
    private const float KnockdownLaunchVelocity = 7f;

    /// <summary>空中の相手に浮かせのない技を当てたときの、落ちすぎを防ぐ浮き。</summary>
    private const float JuggleVelocity = 5.5f;

    /// <summary>スーパーアーマーで耐えた側にかかるヒットストップの上限。</summary>
    private const int SuperArmorHitstopTicks = 3;

    /// <summary>押し出しの反復回数。3体以上が並んだときの押し合いを落ち着かせる。</summary>
    private const int PushIterations = 3;

    /// <summary>この距離以下の重なり・ずれは無視する。計算誤差で毎ティック動き続けるのを防ぐ。</summary>
    private const float PushEpsilon = 1e-4f;

    /// <summary>
    /// 対戦用の1ティック。同じ陣営への攻撃は当たらず、MPが自然回復し、スキルの暗転中は発動者だけが動く。
    /// </summary>
    /// <param name="fighters">全ファイターの状態。その場で次のティックへ更新する。</param>
    /// <param name="inputs">各ファイターの入力。<paramref name="fighters"/> と同じ並び。</param>
    /// <param name="specs">各ファイターの性能。<paramref name="fighters"/> と同じ並び。</param>
    /// <param name="events">各ファイターに起きた出来事の出力先。</param>
    /// <param name="world">ワールド共通の状態。その場で次のティックへ更新する。</param>
    public static void Step(
        Span<FighterState> fighters,
        ReadOnlySpan<InputFrame> inputs,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events,
        ref WorldState world) =>
        Step(fighters, inputs, specs, map, events, ref world, []);

    /// <summary>
    /// 飛び道具のある対戦用の1ティック。弾の発射・移動・当たりも解決し、スキルの暗転中は弾も止まる。
    /// </summary>
    /// <param name="projectiles">飛び道具の枠。その場で次のティックへ更新する。空いている枠がなければ、新しい弾は出ない。</param>
    /// <inheritdoc cref="Step(Span{FighterState}, ReadOnlySpan{InputFrame}, ReadOnlySpan{FighterSpec}, LineMap, Span{FighterEvents}, ref WorldState)"/>
    public static void Step(
        Span<FighterState> fighters,
        ReadOnlySpan<InputFrame> inputs,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events,
        ref WorldState world,
        Span<ProjectileState> projectiles)
    {
        Validate(fighters, inputs, specs, events);

        // スキルの発動条件を満たせるよう、進める前にも適用する。
        ApplyCheats(fighters, specs, world);
        if (world.IsSkillFreezing)
        {
            StepSkillFreeze(fighters, inputs, specs, map, events, ref world, projectiles);
            ApplyCheats(fighters, specs, world);
            return;
        }

        // 今ある弾を先に動かし、このティックに出た弾は発射位置で当たりを見る。
        Span<bool> stopped = stackalloc bool[projectiles.Length];
        for (var i = 0; i < projectiles.Length; i++)
        {
            if (projectiles[i].Active)
            {
                var homingSide = ProjectileSim.Steer(ref projectiles[i], fighters, specs, map);
                stopped[i] = ProjectileSim.Move(ref projectiles[i], map, homingSide);
            }
        }

        world.EndSkillFreeze();
        for (var i = 0; i < fighters.Length; i++)
        {
            StepFighter(ref fighters[i], i, inputs[i], specs[i], map, out events[i], projectiles);

            // 同じティックに複数人が発動したら、番号の若い方の暗転だけを採用する。
            // 押し出されて宙に浮いた瞬間に出したスキルは、そのティックで打ち切られて技が残らない。
            if ((events[i] & FighterEvents.SkillActivated) != 0
                && fighters[i].ActiveMove != MoveId.None
                && !world.IsSkillFreezing)
            {
                var move = specs[i].Moves[fighters[i].ActiveMove];
                if (move.SkillFreezeTicks > 0)
                {
                    world.SkillFreezeTicks = move.SkillFreezeTicks;
                    world.SkillFreezeOwnerIndex = i;
                    world.SkillFreezeMove = move.Id;
                }
            }
        }

        ApplyAllyBuffs(fighters, specs, events);
        ResolveGravityFields(fighters, specs, map);
        ResolvePushboxes(fighters, specs, map);
        ResolveMarks(fighters, specs, map, events, world.InfiniteHpMp);
        ResolveHits(fighters, specs, map, events, friendlyFire: false, world.InfiniteHpMp);
        ResolveProjectiles(fighters, specs, map, events, projectiles, stopped, world.InfiniteHpMp);
        ApplyCheats(fighters, specs, world);
    }

    /// <summary>デバッグ用の設定を反映する。</summary>
    private static void ApplyCheats(Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, in WorldState world)
    {
        for (var i = 0; i < fighters.Length; i++)
        {
            if (world.ZeroCooldowns)
            {
                fighters[i].ResetSkillCooldowns();
            }

            if (world.InfiniteHpMp && fighters[i] is { Team: FighterState.PlayerTeam, IsDefeated: false })
            {
                fighters[i].RefillResources(specs[i]);
            }
        }
    }

    /// <summary>このティックに発動した補助スキルの効果を、範囲内の味方全員（自身を含む）へ付ける。</summary>
    private static void ApplyAllyBuffs(
        Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, ReadOnlySpan<FighterEvents> events)
    {
        for (var i = 0; i < fighters.Length; i++)
        {
            var caster = fighters[i];
            if ((events[i] & FighterEvents.SkillActivated) == 0
                || caster.ActiveMove == MoveId.None
                || specs[i].Moves[caster.ActiveMove] is not { HasAllyBuff: true } move)
            {
                continue;
            }

            for (var t = 0; t < fighters.Length; t++)
            {
                ref var ally = ref fighters[t];
                var (ds, dy) = (ally.S - caster.S, ally.Y - caster.Y);
                if (ally.Team == caster.Team
                    && !ally.IsDefeated
                    && (ds * ds) + (dy * dy) <= move.AllyMpGainBuffRadius * move.AllyMpGainBuffRadius)
                {
                    ally.MpGainBuffTimer = Math.Max(ally.MpGainBuffTimer, move.AllyMpGainBuffTicks);
                    ally.AttackBuffTimer = Math.Max(ally.AttackBuffTimer, move.AllyAttackBuffTicks);
                    ally.Heal((int)MathF.Round(specs[t].MaxHp * move.AllyHealRatio), specs[t]);
                }
            }
        }
    }

    /// <summary>
    /// 技の重力場を作り、範囲内の敵を中心へ引き寄せる。技が区間を過ぎるか中断されると、その場で解ける。
    /// 引き寄せは位置だけを動かし、のけぞりやヒットストップの最中にも効く。動かない敵には効かない。
    /// </summary>
    private static void ResolveGravityFields(Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map)
    {
        for (var i = 0; i < fighters.Length; i++)
        {
            ref var caster = ref fighters[i];
            if (caster.ActiveMove == MoveId.None
                || specs[i].Moves[caster.ActiveMove].GravityField is not { } field
                || !field.IsActiveAt(caster.MoveTick))
            {
                caster.GravityFieldTicks = 0;
                continue;
            }

            if (caster.GravityFieldTicks++ == 0)
            {
                caster.GravityFieldS = map.ClampS(caster.S + (caster.Facing * field.OffsetS));
                caster.GravityFieldY = caster.Y;
            }

            for (var t = 0; t < fighters.Length; t++)
            {
                ref var target = ref fighters[t];
                var (ds, dy) = (caster.GravityFieldS - target.S, caster.GravityFieldY - target.Y);
                if (target.Team == caster.Team
                    || target.IsInvincible
                    || specs[t].IsImmovable || specs[t].Immovable
                    || (ds * ds) + (dy * dy) > field.Radius * field.Radius
                    || !map.AreDepthsAligned(caster.GravityFieldS, caster.DepthLane, target.S, target.DepthLane))
                {
                    continue;
                }

                var step = field.PullSpeed * specs[t].KnockbackScale * FighterSim.Dt;
                MoveTo(ref target, map.ClampS(target.S + Math.Clamp(ds, -step, step)), map);
            }
        }
    }

    /// <summary>
    /// 技のマークを解決する。1段目の間に前方の射程へ入っている敵全員へ当ててマークし、2段目でマークした全員へ、離れていても無敵でも必ず当てる。
    /// 近接と同じ番号で記録するので、同じ相手に剣の判定が重ねて当たることはない。
    /// </summary>
    private static void ResolveMarks(
        Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map, Span<FighterEvents> events, bool infinitePlayerHp)
    {
        for (var a = 0; a < fighters.Length; a++)
        {
            if (fighters[a].ActiveMove == MoveId.None
                || fighters[a].HitstopTimer > 0
                || specs[a].Moves[fighters[a].ActiveMove] is not { MarkRange: > 0f, SecondHitbox: { } second } move)
            {
                continue;
            }

            var attacker = fighters[a];
            var marking = move.Hitbox.IsActiveAt(attacker.MoveTick);
            if (!marking && !second.IsActiveAt(attacker.MoveTick))
            {
                continue;
            }

            var hitbox = marking ? move.Hitbox : second;
            var record = new HitRecord(a, attacker.AttackInstanceId, marking ? 0 : move.FirstHitCount);
            var scale = specs[a].Build.GetAttackScale(attacker, move, inAir: !attacker.Grounded);
            var attack = new Attack(hitbox, attacker.Facing, attacker.S, record, a, scale);
            for (var t = 0; t < fighters.Length; t++)
            {
                ref readonly var target = ref fighters[t];
                if (marking
                    ? target.Team == attacker.Team || target.IsInvincible || target.RecentHits.Contains(record)
                        || !IsInMarkRange(attacker, target, move.MarkRange) || !AreDepthsAligned(map, attacker, target)
                    : target.IsDefeated || !attacker.HasMarked(t))
                {
                    continue;
                }

                ref var owner = ref fighters[a];
                owner.MarkedTargets = marking ? owner.MarkedTargets | (1u << t) : owner.MarkedTargets & ~(1u << t);
                ApplyToAttacker(ref owner, hitbox, specs[a], ref events[a]);
                if (ApplyToTarget(fighters, specs, events, t, attack, infinitePlayerHp))
                {
                    fighters[a].Heal(specs[a].Build.HealOnKill, specs[a]);
                }
            }
        }
    }

    /// <summary>マークの射程に入っているか。足元が重なっている相手は、少し後ろまで拾う。</summary>
    private static bool IsInMarkRange(in FighterState attacker, in FighterState target, float range)
    {
        const float BackReach = 0.6f;
        var distance = (target.S - attacker.S) * attacker.Facing;
        return distance >= -BackReach && distance <= range && MathF.Abs(target.Y - attacker.Y) <= range * 0.5f;
    }

    /// <summary>
    /// 陣営を問わず全員が当たり合う、技の検証用の1ティック。MPの自然回復と暗転はない。
    /// </summary>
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
        Validate(fighters, inputs, specs, events);
        for (var i = 0; i < fighters.Length; i++)
        {
            fighters[i] = FighterSim.Step(fighters[i], inputs[i], specs[i], map, out events[i]);
        }

        ResolvePushboxes(fighters, specs, map);
        ResolveHits(fighters, specs, map, events, friendlyFire: true, infinitePlayerHp: false);
    }

    private static void Validate(
        ReadOnlySpan<FighterState> fighters,
        ReadOnlySpan<InputFrame> inputs,
        ReadOnlySpan<FighterSpec> specs,
        ReadOnlySpan<FighterEvents> events)
    {
        var count = fighters.Length;
        if (count > MaxFighters || inputs.Length != count || specs.Length != count || events.Length != count)
        {
            throw new ArgumentException($"各列の長さは同じで、{MaxFighters} 以下である必要があります。");
        }
    }

    /// <summary>暗転中の1ティック。発動者だけを進め、他の全員は入力の記録も含めて止める。当たりは暗転が明けるまで解決しないが、押し出しだけは発動者を止める形で解決する（すり抜け防止）。</summary>
    private static void StepSkillFreeze(
        Span<FighterState> fighters,
        ReadOnlySpan<InputFrame> inputs,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events,
        ref WorldState world,
        Span<ProjectileState> projectiles)
    {
        events.Clear();
        var owner = world.SkillFreezeOwnerIndex;
        StepFighter(ref fighters[owner], owner, inputs[owner], specs[owner], map, out events[owner], projectiles);
        ResolveFreezePushboxes(fighters, specs, map, owner);
        if (--world.SkillFreezeTicks == 0)
        {
            world.EndSkillFreeze();
        }
    }

    private static void StepFighter(
        ref FighterState fighter,
        int index,
        InputFrame input,
        FighterSpec spec,
        LineMap map,
        out FighterEvents events,
        Span<ProjectileState> projectiles)
    {
        var (attackId, moveTick) = (fighter.AttackInstanceId, fighter.MoveTick);
        fighter = FighterSim.Step(fighter, input, spec, map, out events);
        if (!fighter.IsDefeated)
        {
            var regen = spec.MpRegenPerSecond * (fighter.IsMeditating ? spec.MeditationMpRegenScale : 1f);
            fighter.Mp = MathF.Min(spec.MaxMp, fighter.Mp + (regen * FighterSim.Dt));
        }

        ProjectileSim.Spawn(fighter, index, spec, map, attackId, moveTick, projectiles);
    }

    /// <summary>高さの重なる体同士を水平に押し離す。ダウン中・無敵中の相手、頭上を飛び越える相手、すり抜ける技の最中はすり抜ける。</summary>
    /// <summary>暗転中の押し出し。止まっている相手は動かさず、発動者だけを押し戻してすり抜けを防ぐ。</summary>
    private static void ResolveFreezePushboxes(Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map, int owner)
    {
        for (var i = 0; i < fighters.Length; i++)
        {
            if (i == owner
                || !AreDepthsAligned(map, fighters[owner], fighters[i])
                || IsDownedOrInvincible(fighters[owner]) || IsDownedOrInvincible(fighters[i])
                || IsPassingThrough(fighters[owner], specs[owner]) || IsPassingThrough(fighters[i], specs[i])
                || fighters[owner].Y >= fighters[i].Y + specs[i].HurtboxHeight
                || fighters[i].Y >= fighters[owner].Y + specs[owner].HurtboxHeight)
            {
                continue;
            }

            var dir = fighters[i].S - fighters[owner].S <= -PushEpsilon ? -1f : 1f;
            var overlap = ((specs[owner].PushboxWidth + specs[i].PushboxWidth) * 0.5f)
                - (dir * (fighters[i].S - fighters[owner].S));
            if (overlap > PushEpsilon)
            {
                MoveTo(ref fighters[owner], map.ClampS(fighters[owner].S - (dir * overlap)), map);
            }
        }
    }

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
        if ((aSpec.Immovable && bSpec.Immovable) || IsDownedOrInvincible(a) || IsDownedOrInvincible(b)
            || IsPassingThrough(a, aSpec) || IsPassingThrough(b, bSpec)
            || !AreDepthsAligned(map, a, b)
            || a.Y >= b.Y + bSpec.HurtboxHeight || b.Y >= a.Y + aSpec.HurtboxHeight)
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

        // 半分ずつ離し、壁際で a が下がれなかった分は b が、b が下がれなかった分は a が引き受ける。動かないカカシの分は、相手が全て引き受ける。
        var aS = aSpec.Immovable ? a.S : map.ClampS(a.S - (dir * overlap * 0.5f));
        var bS = bSpec.Immovable ? b.S : map.ClampS(b.S + (dir * (overlap - MathF.Abs(aS - a.S))));
        if (!aSpec.Immovable)
        {
            MoveTo(ref a, map.ClampS(a.S - (dir * (overlap - MathF.Abs(bS - b.S)))), map);
        }

        if (!bSpec.Immovable)
        {
            MoveTo(ref b, bS, map);
        }

        return true;
    }

    /// <summary>押し出しで横へずらす。起伏のある地面に立っていれば、足元を地面に沿わせる。</summary>
    private static void MoveTo(ref FighterState state, float s, LineMap map)
    {
        if (state.Grounded)
        {
            state.Y = map.SlideAlongGround(state.S, s, state.Y, state.DepthLane);
        }

        state.S = s;
    }

    /// <summary>道中分岐の手前と奥に離れておらず、互いに触れられるか。</summary>
    private static bool AreDepthsAligned(LineMap map, in FighterState a, in FighterState b) =>
        map.AreDepthsAligned(a.S, a.DepthLane, b.S, b.DepthLane);

    /// <summary>体の押し出しが起きない状態か。倒れている相手は、攻撃が当たる場合でも踏み越えられる。</summary>
    private static bool IsDownedOrInvincible(in FighterState state) =>
        state.IsInvincible || state.Locomotion is FighterLocomotionState.Down or FighterLocomotionState.Wakeup;

    private static bool IsPassingThrough(in FighterState state, FighterSpec spec) =>
        state.ActiveMove != MoveId.None && spec.Moves[state.ActiveMove].PassThrough;

    /// <summary>
    /// 全組み合わせの当たりを調べてからまとめて適用する。相打ちの結果が配列の並び順で変わらないようにするため。
    /// </summary>
    private static void ResolveHits(
        Span<FighterState> fighters,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events,
        bool friendlyFire,
        bool infinitePlayerHp)
    {
        var count = fighters.Length;
        Span<Attack> attacks = stackalloc Attack[count];
        Span<bool> hits = stackalloc bool[count * count];
        var anyHit = false;

        for (var a = 0; a < count; a++)
        {
            ref readonly var attacker = ref fighters[a];
            if (attacker.HitstopTimer > 0 || !CombatBox.TryGetHitbox(attacker, specs[a], out var box, out var hitbox, out var hitIndex))
            {
                continue;
            }

            var record = new HitRecord(a, attacker.AttackInstanceId, hitIndex);
            var scale = specs[a].Build.GetAttackScale(attacker, specs[a].Moves[attacker.ActiveMove], inAir: !attacker.Grounded)
                * (attacker.HasPhantomBlade ? FighterState.PhantomBladeDamageScale : 1f);
            attacks[a] = new Attack(hitbox, attacker.Facing, attacker.S, record, a, scale);
            for (var t = 0; t < count; t++)
            {
                ref readonly var target = ref fighters[t];
                if (t == a
                    || target.IsInvincible
                    || (!friendlyFire && target.Team == attacker.Team)
                    || target.RecentHits.Contains(record)
                    || !AreDepthsAligned(map, attacker, target)
                    || !box.Overlaps(CombatBox.GetHurtbox(target, specs[t])))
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

        Span<int> kills = stackalloc int[count];
        kills.Clear();
        for (var i = 0; i < hits.Length; i++)
        {
            if (hits[i] && ApplyToTarget(fighters, specs, events, i % count, attacks[i / count], infinitePlayerHp))
            {
                kills[i / count]++;
            }
        }

        // 相打ちで倒れた攻撃側が撃破の回復で助かるかどうかも、並び順で変わらないようにする。
        for (var a = 0; a < count; a++)
        {
            fighters[a].Heal(kills[a] * specs[a].Build.HealOnKill, specs[a]);
        }
    }

    /// <summary>飛び道具の当たりを枠の順に解決し、当たった弾・触れた弾・寿命の尽きた弾を消す。</summary>
    /// <param name="stopped">このティックに壁か床へ触れた弾。</param>
    private static void ResolveProjectiles(
        Span<FighterState> fighters,
        ReadOnlySpan<FighterSpec> specs,
        LineMap map,
        Span<FighterEvents> events,
        Span<ProjectileState> projectiles,
        ReadOnlySpan<bool> stopped,
        bool infinitePlayerHp)
    {
        for (var i = 0; i < projectiles.Length; i++)
        {
            ref var projectile = ref projectiles[i];
            if (!projectile.Active)
            {
                continue;
            }

            if (projectile.MultiHitIntervalTicks > 0 && --projectile.HitResetTimer <= 0)
            {
                // 多段ヒットは、間隔ごとに当てた相手を忘れて当て直す。
                projectile.HitTargets = 0;
                projectile.HitResetTimer = projectile.MultiHitIntervalTicks;
            }

            var reflected = false;
            var touched = FindNearestTarget(fighters, specs, map, projectile);
            var ends = stopped[i] || --projectile.LifeTicks <= 0 || (touched >= 0 && !projectile.Piercing);
            if (ends && projectile is { MultiHitIntervalTicks: > 0, BlastHalfWidth: > 0f })
            {
                // 多段ヒットの最後の爆発は、直前に当てた相手にも当たる。
                projectile.HitTargets = 0;
            }

            if (projectile.Piercing || (ends && projectile.BlastHalfWidth > 0f))
            {
                // 貫通と爆発は、範囲内の全員に当たる。
                var box = ends ? projectile.GetBlastBox() : projectile.GetBox();
                for (var t = 0; t < fighters.Length; t++)
                {
                    if (CanHit(fighters[t], specs[t], map, t, projectile, box))
                    {
                        reflected |= ApplyProjectile(fighters, specs, events, ref projectile, t, ends, infinitePlayerHp);
                    }
                }
            }
            else if (touched >= 0)
            {
                reflected = ApplyProjectile(fighters, specs, events, ref projectile, touched, ends, infinitePlayerHp);
            }

            projectile.Active = !ends || reflected;
        }
    }

    /// <summary>弾に触れている相手のうち、最も手前（飛んできた側）の1人。いなければ -1。</summary>
    private static int FindNearestTarget(
        ReadOnlySpan<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, LineMap map, in ProjectileState projectile)
    {
        var nearest = -1;
        var box = projectile.GetBox();
        for (var t = 0; t < fighters.Length; t++)
        {
            if (CanHit(fighters[t], specs[t], map, t, projectile, box)
                && (nearest < 0 || (fighters[t].S - fighters[nearest].S) * projectile.Facing < 0f))
            {
                nearest = t;
            }
        }

        return nearest;
    }

    private static bool CanHit(
        in FighterState target, FighterSpec spec, LineMap map, int index, in ProjectileState projectile, in CombatBox box) =>
        index != projectile.OwnerIndex
        && target.Team != projectile.Team
        && !target.IsInvincible
        && !projectile.HasHit(index)
        && map.AreDepthsAligned(projectile.S, projectile.DepthLane, target.S, target.DepthLane)
        && box.Overlaps(CombatBox.GetHurtbox(target, spec));

    /// <param name="ends">このティックで消える弾か。爆発する弾なら、爆発の効果で当てる。</param>
    /// <returns>カウンターで反射したら true。</returns>
    private static bool ApplyProjectile(
        Span<FighterState> fighters,
        ReadOnlySpan<FighterSpec> specs,
        Span<FighterEvents> events,
        ref ProjectileState projectile,
        int target,
        bool ends,
        bool infinitePlayerHp)
    {
        // カウンターの構え中は、暗転スキルの弾以外を斜め上へ反射して受け流す。
        if (IsCounterStance(fighters[target])
            && specs[projectile.OwnerIndex].Moves[projectile.SourceMove].SkillFreezeTicks == 0
            && (projectile.S - fighters[target].S) * fighters[target].Facing >= -0.5f)
        {
            projectile.Team = fighters[target].Team;
            projectile.OwnerIndex = target;
            projectile.DepthLane = fighters[target].DepthLane;
            projectile.AttackInstanceId = fighters[target].AttackInstanceId;
            projectile.HitTargets = 0;
            projectile.HitResetTimer = 0;
            projectile.Facing = fighters[target].Facing;
            projectile.VelS = fighters[target].Facing * MathF.Max(MathF.Abs(projectile.VelS), 8f);
            projectile.VelY = 10f;
            projectile.Gravity = MathF.Max(projectile.Gravity, 12f);
            projectile.LifeTicks = Math.Max(projectile.LifeTicks, 70);
            projectile.FiredInAir = false;
            projectile.Homing = 0f;
            events[target] |= FighterEvents.HitLanded;
            return true;
        }

        projectile.HitTargets |= 1u << target;
        var owner = projectile.OwnerIndex;
        var move = specs[owner].Moves[projectile.SourceMove];
        var hitbox = ends && projectile.BlastHalfWidth > 0f ? move.Projectile?.BlastHitbox ?? move.ProjectileHitbox : move.ProjectileHitbox;

        // 離れた相手に当たるたびに射手が固まらないよう、ヒットストップは当てられた側にだけかける。
        // 別の技に移った後の弾で、今の技がキャンセル可能になることもない。
        ref var attacker = ref fighters[owner];
        attacker.MoveHitConnected |= attacker.ActiveMove == projectile.SourceMove && attacker.AttackInstanceId == projectile.AttackInstanceId;
        CreditHit(ref attacker, hitbox, specs[owner], ref events[owner]);

        // 同じ攻撃者の近接攻撃の記録を消して二重に当たらないよう、弾は別の攻撃者番号で記録する。
        var record = new HitRecord(MaxFighters + owner, projectile.AttackInstanceId, projectile.ShotIndex);
        var scale = specs[owner].Build.GetAttackScale(attacker, move, projectile.FiredInAir);
        var attack = new Attack(hitbox, projectile.Facing, projectile.S, record, owner, scale);
        if (ApplyToTarget(fighters, specs, events, target, attack, infinitePlayerHp))
        {
            attacker.Heal(specs[owner].Build.HealOnKill, specs[owner]);
        }

        return false;
    }

    /// <summary>カウンター判定中か（発生7fから30fで、まだ成立していない）。</summary>
    private static bool IsCounterStance(in FighterState state) =>
        state.ActiveMove == MoveId.SkillCounter && state.MoveTick is >= 7 and <= 36 && !state.CounterTriggered;

    private static void ApplyToAttacker(ref FighterState attacker, in HitboxDef hitbox, FighterSpec spec, ref FighterEvents events)
    {
        attacker.HitstopTimer = Math.Max(attacker.HitstopTimer, hitbox.HitstopTicks);
        attacker.MoveHitConnected = true;
        CreditHit(ref attacker, hitbox, spec, ref events);
    }

    /// <summary>当てた側のコンボ数とMPを増やし、コンボの節目では回復する。</summary>
    private static void CreditHit(ref FighterState attacker, in HitboxDef hitbox, FighterSpec spec, ref FighterEvents events)
    {
        attacker.ComboCount++;
        attacker.ComboTimer = ComboTimeoutTicks;
        attacker.Mp = MathF.Min(spec.MaxMp, attacker.Mp + (hitbox.MpGain * attacker.MpGainScale * spec.Build.MpGainMultiplier));
        if (attacker.ComboCount % BuildModifiers.HealComboStep == 0)
        {
            attacker.Heal(spec.Build.HealPerComboStep, spec);
        }

        events |= FighterEvents.HitLanded;
    }

    /// <summary>ステージギミックの一撃を当てる。通常の攻撃と同じく被弾させるが、カウンターはできない。</summary>
    /// <param name="ownerIndex">ギミックを起こしたファイター。</param>
    /// <param name="hitId">ギミックごとに違う番号。</param>
    internal static void ApplyStageHit(
        Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, Span<FighterEvents> events,
        int targetIndex, int ownerIndex, in HitboxDef hitbox, float s, int hitId, bool infinitePlayerHp)
    {
        // 近接・飛び道具の記録と混ざらないよう、専用の攻撃者番号で記録する。
        var record = new HitRecord((MaxFighters * 2) + ownerIndex, hitId, 0);
        ApplyToTarget(
            fighters, specs, events, targetIndex, new Attack(hitbox, fighters[ownerIndex].Facing, s, record, ownerIndex, 1f), infinitePlayerHp);
    }

    /// <param name="infinitePlayerHp">プレイヤー陣営のHPを減らさないか（<see cref="WorldState.InfiniteHpMp"/>）。</param>
    /// <returns>この攻撃で相手を撃破したら true。</returns>
    private static bool ApplyToTarget(
        Span<FighterState> fighters, ReadOnlySpan<FighterSpec> specs, Span<FighterEvents> allEvents,
        int targetIndex, in Attack attack, bool infinitePlayerHp)
    {
        ref var target = ref fighters[targetIndex];
        ref var events = ref allEvents[targetIndex];
        var spec = specs[targetIndex];

        // カウンターの構え中に正面から近接攻撃を受けたら、ダメージを受けずに相手をのけぞらせて切り上げる。
        // 暗転スキルはカウンターできない。
        if (IsCounterStance(target)
            && attack.AttackerIndex != targetIndex
            && attack.Record.AttackerIndex < MaxFighters
            && fighters[attack.AttackerIndex].ActiveMove != MoveId.None
            && specs[attack.AttackerIndex].Moves[fighters[attack.AttackerIndex].ActiveMove].SkillFreezeTicks == 0
            && (fighters[attack.AttackerIndex].S - target.S) * target.Facing >= -0.5f)
        {
            target.CounterTriggered = true;
            target.MoveTick = 37;
            target.AttackInstanceId++;
            target.InvincibleTimer = Math.Max(target.InvincibleTimer, 40);
            events |= FighterEvents.HitLanded;

            ref var countered = ref fighters[attack.AttackerIndex];
            if (!countered.IsDefeated)
            {
                FighterSim.InterruptByHit(ref countered);
                countered.HitstopTimer = Math.Max(countered.HitstopTimer, 6);
                countered.HitstunTimer = 30;
                countered.Facing = -target.Facing;
                countered.VelS = specs[attack.AttackerIndex] is { IsImmovable: true } or { Immovable: true } ? 0f
                    : target.Facing * 2.5f * specs[attack.AttackerIndex].KnockbackScale;
                countered.StateTicks = 0;
                countered.Locomotion = countered.Grounded
                    ? FighterLocomotionState.Hitstun
                    : FighterLocomotionState.Launch;
                if (!countered.Grounded)
                {
                    countered.VelY = MathF.Max(countered.VelY, 4f * specs[attack.AttackerIndex].KnockbackScale);
                }

                allEvents[attack.AttackerIndex] |= FighterEvents.HitReceived;
            }

            return false;
        }

        ref readonly var hitbox = ref attack.Hitbox;
        target.RecentHits.Add(attack.Record);
        var attackerBuild = specs[attack.AttackerIndex].Build;
        var damage = (int)MathF.Round(
            hitbox.Damage
            * attack.DamageScale
            * (target.IsSuperArmor ? attackerBuild.SaDamageMultiplier : 1f)
            * (fighters[attack.AttackerIndex].ComboCount >= BuildModifiers.ComboDamageThreshold ? attackerBuild.ComboDamageMultiplier : 1f)
            * spec.Build.DamageTakenMultiplier
            * (target.IsCoreExposed ? FighterState.CoreExposedDamageScale : 1f)
            * (target.SuperArmorDown ? 1f - spec.DownDamageReduction : 1f));
        if (target.SuperArmorDown && hitbox.Damage > 0)
        {
            damage = Math.Max(damage, 1);
        }

        var wasAlive = !target.IsDefeated;
        if (!infinitePlayerHp || target.Team != FighterState.PlayerTeam)
        {
            target.Hp = Math.Max(target.Hp - damage, 0);
        }

        if (spec.Immovable && target.IsDefeated)
        {
            // 練習用のカカシは倒れず、その場で全快する。
            target.Hp = spec.MaxHp;
        }

        var killed = wasAlive && target.IsDefeated;

        target.Mp = MathF.Min(spec.MaxMp, target.Mp + (spec.MpGainOnHitReceived * target.MpGainScale * spec.Build.MpGainMultiplier));
        target.MeditationTicks = 0;
        if (target.IsSuperArmor && !target.IsDefeated)
        {
            target.HitstopTimer = Math.Max(target.HitstopTimer, Math.Min(hitbox.EffectiveTargetHitstopTicks, SuperArmorHitstopTicks));
            events |= FighterEvents.SuperArmorAbsorbed;
            return false;
        }

        if (spec.Immovable)
        {
            // ヒットの揺れだけを見せ、向き・位置・ダウン値は変えない。
            FighterSim.InterruptByHit(ref target);
            target.HitstopTimer = Math.Max(target.HitstopTimer, hitbox.EffectiveTargetHitstopTicks);
            target.HitstunTimer = hitbox.HitstunTicks;
            target.VelS = 0f;
            target.StateTicks = 0;
            target.Locomotion = FighterLocomotionState.Hitstun;
            events |= FighterEvents.HitReceived;
            return false;
        }

        var airborne = !target.Grounded;
        var pushDir = hitbox.KnockbackAwayFromAttacker && target.S != attack.S
            ? MathF.Sign(target.S - attack.S)
            : attack.Facing;
        FighterSim.InterruptByHit(ref target);

        target.HitstopTimer = Math.Max(target.HitstopTimer, hitbox.EffectiveTargetHitstopTicks);
        target.HitstunTimer = hitbox.HitstunTicks;
        target.Kd += hitbox.KnockdownValue;
        target.KdResetTimer = spec.KdResetDelayFrames;
        target.Facing = -pushDir;
        target.VelS = pushDir * hitbox.KnockbackS * spec.KnockbackScale;
        target.StateTicks = 0;
        events |= FighterEvents.HitReceived;

        if (spec.IsImmovable && !target.IsDefeated)
        {
            target.VelS = 0f;
            target.Locomotion = FighterLocomotionState.Hitstun;
            return false;
        }

        var spiked = airborne && hitbox.LaunchY < 0f;
        var knockdown = !hitbox.NeverKnockdown && (target.Kd >= spec.KdMax || hitbox.ForceKnockdown || target.IsDefeated);
        if (target.IsDefeated)
        {
            events |= FighterEvents.Defeated;
        }

        if (knockdown)
        {
            target.WillKnockdown = true;
            target.SuperArmorDown = spec.UsesSuperArmorDown && !target.IsDefeated;
            events |= FighterEvents.KnockedDown;
        }

        if (!knockdown && !airborne && hitbox.LaunchY <= 0f)
        {
            target.Locomotion = FighterLocomotionState.Hitstun;
            return false;
        }

        target.Locomotion = FighterLocomotionState.Launch;
        target.Grounded = false;
        target.BounceOnLanding = spiked;

        // 追撃で浮かせ直すときの今の上昇速度は、すでに倍率が掛かっているので、そのまま比べる。
        target.VelY = spiked ? hitbox.LaunchY * spec.KnockbackScale
            : knockdown ? MathF.Max(hitbox.LaunchY, KnockdownLaunchVelocity) * spec.KnockbackScale
            : hitbox.LaunchY > 0f ? hitbox.LaunchY * spec.KnockbackScale
            : MathF.Max(target.VelY, JuggleVelocity * spec.KnockbackScale);
        events |= FighterEvents.Launched;
        return killed;
    }

    /// <summary>当たりを調べた時点の攻撃内容。相打ちで攻撃者の状態が変わっても参照できるよう控えておく。</summary>
    private readonly struct Attack(HitboxDef hitbox, int facing, float s, HitRecord record, int attackerIndex, float damageScale)
    {
        public readonly HitboxDef Hitbox = hitbox;
        public readonly int Facing = facing;
        public readonly float S = s;
        public readonly HitRecord Record = record;
        public readonly int AttackerIndex = attackerIndex;
        public readonly float DamageScale = damageScale;
    }
}
