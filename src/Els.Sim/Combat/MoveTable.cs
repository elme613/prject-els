namespace Els.Sim;

/// <summary><see cref="MoveId"/> から技定義を引く不変の表。</summary>
public sealed partial class MoveTable
{
    public static readonly MoveTable Default = CreateDefault();

    private readonly MoveDef?[] _moves = new MoveDef?[Enum.GetValues<MoveId>().Length];

    public MoveTable(IEnumerable<MoveDef> moves)
    {
        foreach (var move in moves)
        {
            var box = move.Hitbox;
            if (move.Id == MoveId.None || _moves[(int)move.Id] is not null)
            {
                throw new ArgumentException($"技IDが不正、または重複しています: {move.Id}");
            }

            if (box.StartTick < 1 || box.EndTick < box.StartTick || box.EndTick > move.TotalTicks)
            {
                throw new ArgumentException($"{move.Id} の判定ティックが不正です: {box.StartTick}..{box.EndTick} / {move.TotalTicks}");
            }

            if (move.IsAirMove && box.EndTick != move.TotalTicks)
            {
                throw new ArgumentException($"{move.Id} は空中技なので、判定を最後のティック {move.TotalTicks} まで出し続ける必要があります: {box.EndTick}");
            }

            if (move.SecondHitbox is { } second
                && (second.StartTick <= box.EndTick || second.EndTick < second.StartTick || second.EndTick > move.TotalTicks))
            {
                throw new ArgumentException($"{move.Id} の2段目の判定は、1段目が消えた後に出す必要があります: {second.StartTick}..{second.EndTick}");
            }

            if (move.Projectile is { } shot
                && (shot.SpawnTick < 1 || shot.LastSpawnTick > move.TotalTicks || shot.LifeTicks < 1
                    || shot.Count is < 1 or > CombatWorld.MaxProjectiles || shot.SpreadAngleDeg * (shot.Count - 1) > 90f))
            {
                throw new ArgumentException($"{move.Id} の飛び道具の定義が不正です: {shot}");
            }

            if (move.GravityField is { } field && (field.StartTick < 1 || field.EndTick < field.StartTick || field.EndTick > move.TotalTicks))
            {
                throw new ArgumentException($"{move.Id} の重力場の区間が不正です: {field.StartTick}..{field.EndTick} / {move.TotalTicks}");
            }

            if (move.MarkRange > 0f && move.SecondHitbox is null)
            {
                throw new ArgumentException($"{move.Id} のマークには、マークした相手へ当てる2段目の判定が必要です。");
            }

            if (move.ChargeHoldTick > 0
                && (move.Projectile is not { } aimed || move.ChargeHoldTick >= aimed.SpawnTick
                    || move.MaxAimDeg + (aimed.SpreadAngleDeg * (aimed.Count - 1) * 0.5f) > 45f))
            {
                throw new ArgumentException($"{move.Id} の溜めは、発射より前のティックで、角度を ±45° 以内にする必要があります。");
            }

            if (move.PreserveChargeInertia && (move.ChargeHoldTick <= 0 || move.MaxChargeTicks <= 0))
            {
                throw new ArgumentException($"{move.Id} は溜められないので、溜めの間に慣性を保てません。");
            }

            _moves[(int)move.Id] = move;
        }
    }

    public MoveDef this[MoveId id] =>
        _moves[(int)id] ?? throw new KeyNotFoundException($"技 {id} は定義されていません。");

    /// <summary>ビルド補正で変わる技だけを差し替えた表を作る。</summary>
    /// <param name="skills">枠ごとのスキル強化を、どの技へ反映するかを決める配置。</param>
    internal MoveTable WithBuild(in BuildModifiers build, SkillTable skills)
    {
        // 転職で変わる技の性質は、倍率やカードの補正より先に差し替える。
        var evolved = new Dictionary<MoveId, MoveDef>();
        if (build.SecondaryWeapon is { } secondary)
        {
            foreach (var skill in skills.Pool)
            {
                if (skill.FindEvolution(secondary) is { } evolution)
                {
                    foreach (var move in evolution.Apply(this))
                    {
                        evolved[move.Id] = move;
                    }
                }
            }
        }

        // 当たると自動で派生する技（蹴り上げなど）も、同じスキルとして強化する。
        var upgrades = new Dictionary<MoveId, float>();
        for (var slot = 0; slot < SkillTable.SlotCount; slot++)
        {
            if (build.GetSkillLevel(slot) is var level and > 0)
            {
                for (var id = skills[slot]?.MoveId ?? MoveId.None; id != MoveId.None; id = this[id].NextOnHit)
                {
                    upgrades[id] = 1f + (BuildModifiers.SkillUpgradeDamagePerLevel * level);
                }
            }
        }

        var moves = new List<MoveDef>(_moves.Length);
        foreach (var move in _moves)
        {
            if (move is not null)
            {
                var applied = build.Apply(evolved.GetValueOrDefault(move.Id, move));
                moves.Add(upgrades.TryGetValue(move.Id, out var scale)
                    ? applied with { DamageMultiplier = applied.DamageMultiplier * scale }
                    : applied);
            }
        }

        return new MoveTable(moves);
    }

    /// <summary>ボス共通の3技の威力と判定の大きさだけを変えた表を作る。</summary>
    /// <param name="immovable">踏み込みと跳躍もなくすか。</param>
    internal MoveTable WithBossScale(float damage, float size, bool immovable = false) =>
        new(_moves.OfType<MoveDef>().Select(move => move.Id is not (MoveId.BossCleaver or MoveId.BossCharge or MoveId.BossQuake)
            ? move
            : move with
            {
                StepSpeed = immovable ? 0f : move.StepSpeed,
                GroundLeapVelY = immovable ? 0f : move.GroundLeapVelY,
                Hitbox = move.Hitbox with
                {
                    Damage = (int)MathF.Round(move.Hitbox.Damage * damage),
                    OffsetS = move.Hitbox.OffsetS * size,
                    OffsetY = move.Hitbox.OffsetY * size,
                    Width = move.Hitbox.Width * size,
                    Height = move.Hitbox.Height * size,
                },
            }));

    private static MoveTable CreateDefault() => new(
    [
        // --- 地上Z連携 ---
        new MoveDef
        {
            Id = MoveId.Z1,
            Name = "Z1 斬り下ろし",
            TotalTicks = 24,
            ComboCancelStartTick = 13,
            DashCancelStartTick = 14,
            StepSpeed = 3f,
            StepStartTick = 2,
            StepEndTick = 7,
            NextZ = MoveId.Z2,
            NextX = MoveId.X1,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 10,
                OffsetS = 0.85f, OffsetY = 0.7f, Width = 1.5f, Height = 1.2f,
                Damage = 10, MpGain = 4f, KnockdownValue = 10f,
                HitstunTicks = 24, HitstopTicks = 4, KnockbackS = 2.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.Z2,
            Name = "Z2 斬り上げ",
            TotalTicks = 26,
            ComboCancelStartTick = 14,
            DashCancelStartTick = 15,
            TurnCancelStartTick = 12,
            StepSpeed = 3.5f,
            StepStartTick = 2,
            StepEndTick = 8,
            NextZ = MoveId.Z3,
            NextX = MoveId.ZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 7, EndTick = 11,
                OffsetS = 0.9f, OffsetY = 0.75f, Width = 1.6f, Height = 1.3f,
                Damage = 12, MpGain = 4f, KnockdownValue = 12f,
                HitstunTicks = 26, HitstopTicks = 4, KnockbackS = 2.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.Z3,
            Name = "Z3 薙ぎ払い",
            TotalTicks = 28,
            ComboCancelStartTick = 15,
            DashCancelStartTick = 16,
            TurnCancelStartTick = 13,
            StepSpeed = 4f,
            StepStartTick = 2,
            StepEndTick = 8,
            NextZ = MoveId.Z4,
            NextX = MoveId.ZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 12,
                OffsetS = 0.95f, OffsetY = 0.7f, Width = 1.8f, Height = 1.2f,
                Damage = 15, MpGain = 5f, KnockdownValue = 16f,
                HitstunTicks = 28, HitstopTicks = 5, KnockbackS = 3.2f,
            },
        },
        new MoveDef
        {
            Id = MoveId.Z4,
            Name = "Z4 吹き飛ばし",
            TotalTicks = 35,
            StepSpeed = 5f,
            StepStartTick = 4,
            StepEndTick = 11,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 15,
                OffsetS = 1.05f, OffsetY = 0.8f, Width = 2.1f, Height = 1.5f,
                Damage = 24, MpGain = 8f, KnockdownValue = 45f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 8.5f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.ZZX,
            Name = "ZZX 打ち上げ",
            TotalTicks = 30,
            JumpCancelStartTick = 16,
            DashCancelStartTick = 17,
            StepSpeed = 4f,
            StepStartTick = 3,
            StepEndTick = 9,
            Hitbox = new HitboxDef
            {
                StartTick = 9, EndTick = 13,
                OffsetS = 0.9f, OffsetY = 1f, Width = 1.7f, Height = 2f,
                Damage = 18, MpGain = 6f, KnockdownValue = 18f,
                HitstunTicks = 38, HitstopTicks = 6, KnockbackS = 2.2f, LaunchY = 13f,
            },
        },

        // --- 地上X連携（X系は全技、Z系より溜めと余韻を長く、判定を一回り大きくする） ---
        new MoveDef
        {
            Id = MoveId.X1,
            Name = "X1 強斬り",
            TotalTicks = 32,
            ComboCancelStartTick = 19,
            DashCancelStartTick = 20,
            StepSpeed = 4f,
            StepStartTick = 5,
            StepEndTick = 12,
            NextX = MoveId.X2,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 16,
                OffsetS = 1.15f, OffsetY = 0.9f, Width = 2.25f, Height = 1.75f,
                Damage = 22, MpGain = 6f, KnockdownValue = 18f,
                HitstunTicks = 32, HitstopTicks = 7, KnockbackS = 4.2f,
            },
        },
        new MoveDef
        {
            Id = MoveId.X2,
            Name = "X2 返し薙ぎ",
            TotalTicks = 35,
            ComboCancelStartTick = 19,
            DashCancelStartTick = 21,
            StepSpeed = 5f,
            StepStartTick = 5,
            StepEndTick = 12,
            NextZ = MoveId.XXZ,
            NextX = MoveId.X3,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 16,
                OffsetS = 1.2f, OffsetY = 0.9f, Width = 2.35f, Height = 1.75f,
                Damage = 26, MpGain = 7f, KnockdownValue = 20f,
                HitstunTicks = 34, HitstopTicks = 8, KnockbackS = 4.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.X3,
            Name = "X3 重撃",
            TotalTicks = 44,
            StepSpeed = 6f,
            StepStartTick = 8,
            StepEndTick = 16,
            Hitbox = new HitboxDef
            {
                StartTick = 15, EndTick = 21,
                OffsetS = 1.3f, OffsetY = 1f, Width = 2.6f, Height = 2.05f,
                Damage = 38, MpGain = 10f, KnockdownValue = 50f,
                HitstunTicks = 38, HitstopTicks = 10, KnockbackS = 11.5f, LaunchY = 8.8f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.XXZ,
            Name = "XXZ 天衝打ち上げ",
            TotalTicks = 36,
            JumpCancelStartTick = 19,
            DashCancelStartTick = 20,
            StepSpeed = 5f,
            StepStartTick = 5,
            StepEndTick = 12,
            Hitbox = new HitboxDef
            {
                StartTick = 11, EndTick = 16,
                OffsetS = 1.1f, OffsetY = 1.2f, Width = 2.15f, Height = 2.45f,
                Damage = 28, MpGain = 8f, KnockdownValue = 22f,
                HitstunTicks = 42, HitstopTicks = 8, KnockbackS = 2.2f, LaunchY = 14.2f,
            },
        },

        // --- ダッシュ攻撃 ---
        new MoveDef
        {
            Id = MoveId.DashZ,
            Name = "→→Z 突進斬り",
            TotalTicks = 28,
            ComboCancelStartTick = 16,
            DashCancelStartTick = 17,
            StepSpeed = 9f,
            StepStartTick = 1,
            StepEndTick = 11,
            NextZ = MoveId.DashZ2,
            NextX = MoveId.ZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 12,
                OffsetS = 0.9f, OffsetY = 0.7f, Width = 1.7f, Height = 1.2f,
                Damage = 12, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 26, HitstopTicks = 5, KnockbackS = 2.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashZ2,
            Name = "→→ZZ 突進斬り2",
            TotalTicks = 28,
            ComboCancelStartTick = 16,
            DashCancelStartTick = 17,
            StepSpeed = 9f,
            StepStartTick = 1,
            StepEndTick = 11,
            NextZ = MoveId.DashZ3,
            NextX = MoveId.ZZX,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 12,
                OffsetS = 0.9f, OffsetY = 0.7f, Width = 1.7f, Height = 1.2f,
                Damage = 14, MpGain = 5f, KnockdownValue = 14f,
                HitstunTicks = 28, HitstopTicks = 5, KnockbackS = 2.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashZ3,
            Name = "→→ZZZ 突進斬り3",
            TotalTicks = 36,
            DashCancelStartTick = 28,
            StepSpeed = 12f,
            StepStartTick = 1,
            StepEndTick = 21,
            PassThrough = true,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 24,
                OffsetS = 0.4f, OffsetY = 0.7f, Width = 2.6f, Height = 1.3f,
                Damage = 22, MpGain = 7f, KnockdownValue = 0f, NeverKnockdown = true,
                HitstunTicks = 30, HitstopTicks = 8, KnockbackS = 0f, LaunchY = 0f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashX,
            Name = "→→X 突進かち上げ",
            TotalTicks = 34,
            JumpCancelStartTick = 19,
            StepSpeed = 9f,
            StepStartTick = 2,
            StepEndTick = 8,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 15,
                OffsetS = 1.1f, OffsetY = 1.05f, Width = 2.15f, Height = 2.05f,
                Damage = 24, MpGain = 7f, KnockdownValue = 26f,
                HitstunTicks = 36, HitstopTicks = 8, KnockbackS = 4f, LaunchY = 12.2f,
            },
        },

        // --- 空中攻撃（最後のポーズと判定を着地まで保つので、EndTick は TotalTicks に揃える） ---
        new MoveDef
        {
            Id = MoveId.JumpZ,
            Name = "空中Z 回転斬り",
            TotalTicks = 23,
            IsAirMove = true,
            CancelOnLanding = true,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 23,
                OffsetS = 0.75f, OffsetY = 0.65f, Width = 1.7f, Height = 1.7f,
                Damage = 11, MpGain = 4f, KnockdownValue = 10f,
                HitstunTicks = 24, HitstopTicks = 4, KnockbackS = 2f, LaunchY = 6.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.JumpX,
            Name = "空中X 叩き落とし",
            TotalTicks = 32,
            IsAirMove = true,
            CancelOnLanding = true,
            Hitbox = new HitboxDef
            {
                StartTick = 10, EndTick = 32,
                OffsetS = 1f, OffsetY = 0.5f, Width = 2.15f, Height = 2.3f,
                Damage = 22, MpGain = 6f, KnockdownValue = 24f,
                HitstunTicks = 32, HitstopTicks = 8, KnockbackS = 3f, LaunchY = -14f,
            },
        },

        // --- ダッシュ空中Z連携（毎段、慣性を上書きして少し浮く） ---
        new MoveDef
        {
            Id = MoveId.DashJumpZ1,
            Name = "ダッシュ空中Z1 急襲斬り",
            TotalTicks = 22,
            IsAirMove = true,
            CancelOnLanding = true,
            ComboCancelStartTick = 11,
            AirOverrideVelS = 5.4f,
            AirOverrideVelY = 6.6f,
            NextZ = MoveId.DashJumpZ2,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 22,
                OffsetS = 0.85f, OffsetY = 0.45f, Width = 1.8f, Height = 1.8f,
                Damage = 11, MpGain = 4f, KnockdownValue = 10f,
                HitstunTicks = 25, HitstopTicks = 4, KnockbackS = 2.4f, LaunchY = 6.8f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashJumpZ2,
            Name = "ダッシュ空中Z2 斬り返し",
            TotalTicks = 22,
            IsAirMove = true,
            CancelOnLanding = true,
            ComboCancelStartTick = 11,
            AirOverrideVelS = 5.4f,
            AirOverrideVelY = 6.6f,
            NextZ = MoveId.DashJumpZ3,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 22,
                OffsetS = 0.85f, OffsetY = 0.6f, Width = 1.8f, Height = 1.9f,
                Damage = 13, MpGain = 5f, KnockdownValue = 12f,
                HitstunTicks = 26, HitstopTicks = 4, KnockbackS = 2.6f, LaunchY = 7f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashJumpZ3,
            Name = "ダッシュ空中Z3 吹き飛ばし",
            TotalTicks = 30,
            IsAirMove = true,
            CancelOnLanding = true,
            LandingShockwave = true,
            AirOverrideVelS = 7f,
            AirOverrideVelY = 7f,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 30,
                OffsetS = 1f, OffsetY = 0.65f, Width = 2.1f, Height = 2.1f,
                Damage = 22, MpGain = 8f, KnockdownValue = 40f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 9.2f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },

        // --- ダッシュ空中X連携 ---
        new MoveDef
        {
            Id = MoveId.DashJumpX1,
            Name = "ダッシュ空中X1 かち上げ",
            TotalTicks = 27,
            IsAirMove = true,
            CancelOnLanding = true,
            ComboCancelStartTick = 15,
            AirOverrideVelS = 5.5f,
            AirOverrideVelY = 6f,
            NextZ = MoveId.DashJumpXZ,
            NextX = MoveId.DashJumpX2,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 27,
                OffsetS = 1.05f, OffsetY = 0.5f, Width = 2.25f, Height = 2.2f,
                Damage = 20, MpGain = 6f, KnockdownValue = 16f,
                HitstunTicks = 30, HitstopTicks = 7, KnockbackS = 3f, LaunchY = 5.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashJumpX2,
            Name = "ダッシュ空中X2 急降下突き",
            TotalTicks = 44,
            IsAirMove = true,
            CancelOnLanding = true,

            // 一瞬浮いて構えてから、前へ勢いを付けて斜めに突き下ろす。
            LandingShockwave = true,
            AirOverrideVelS = 4.5f,
            AirOverrideVelY = 3f,
            DiveStartTick = 8,
            DiveVelS = 4.5f,
            DiveVelY = -18.5f,
            Hitbox = new HitboxDef
            {
                StartTick = 8, EndTick = 44,
                OffsetS = 0.85f, OffsetY = 0.35f, Width = 2.05f, Height = 2.2f,
                Damage = 34, MpGain = 9f, KnockdownValue = 45f,
                HitstunTicks = 38, HitstopTicks = 9, KnockbackS = 11.0f, LaunchY = 7.5f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.DashJumpXZ,
            Name = "ダッシュ空中XZ ローリングアタック",
            TotalTicks = 40,
            IsAirMove = true,
            CancelOnLanding = true,

            // 一瞬だけ浮いて回り始め、前へ進みながら斜めに急降下する。判定は体の周りをぐるりと覆う。
            LandingShockwave = true,
            AirOverrideVelS = 7f,
            AirOverrideVelY = 2f,
            DiveStartTick = 5,
            DiveVelS = 9.5f,
            DiveVelY = -18f,

            // 着地を待つ間は最後のティックで止まるので、出した瞬間から着地まで途切れない。
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 40,
            Hitbox = new HitboxDef
            {
                StartTick = 6, EndTick = 40,
                OffsetS = 0.35f, OffsetY = 0.7f, Width = 2.5f, Height = 2.4f,
                Damage = 26, MpGain = 7f, KnockdownValue = 24f,
                HitstunTicks = 34, HitstopTicks = 6, KnockbackS = 4.5f, LaunchY = 6f,
            },
        },

        // ダッシュ空中連携の締めで着地した瞬間に出る衝撃波。回転斬りくらいの範囲を両側へ広げる。
        new MoveDef
        {
            Id = MoveId.DashJumpLandingShockwave,
            Name = "ダッシュ空中着地衝撃波",
            TotalTicks = 26,
            Hitbox = new HitboxDef
            {
                StartTick = 2, EndTick = 14,
                OffsetS = 0f, OffsetY = 0.7f, Width = 3f, Height = 2.4f,
                Damage = 18, MpGain = 5f, KnockdownValue = 24f,
                HitstunTicks = 32, HitstopTicks = 6, KnockbackS = 5f, LaunchY = 7f,
                KnockbackAwayFromAttacker = true,
            },
        },

        new MoveDef
        {
            Id = MoveId.WakeupAttack,
            Name = "攻撃起き上がり",
            TotalTicks = 50,

            // その場で無敵のまま起き上がり（〜18f）、ダッシュ強攻撃のような切り上げで全方位を攻撃する。
            InvincibleTicks = 32,
            Hitbox = new HitboxDef
            {
                StartTick = 19, EndTick = 31,
                OffsetS = 0f, OffsetY = 1.1f, Width = 4.6f, Height = 3.4f,
                Damage = 30, MpGain = 6f, KnockdownValue = 26f,
                HitstunTicks = 38, HitstopTicks = 8, TargetHitstopTicks = 14, KnockbackS = 5f, LaunchY = 12f,
                KnockbackAwayFromAttacker = true,
            },
        },

        // --- スキル（暗転中は当たりが出ないので、暗転のある技は判定の終わりを暗転明けより後に置く） ---
        // 暗転のある技は、相手だけを長く止めてダウンもさせず、先に動き出して追撃できるようにする。
        new MoveDef
        {
            Id = MoveId.SkillRush,
            Name = "ソニックラッシュ",
            TotalTicks = 30,
            IsSkill = true,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 30,

            // 一瞬溜めてから突進し、相手をすり抜けて斬り抜ける。
            PassThrough = true,
            StepSpeed = 15.5f,
            StepStartTick = 6,
            StepEndTick = 19,
            Hitbox = new HitboxDef
            {
                // 密着から出すと判定が出る前に相手を追い越すので、背中側まで広げて取りこぼさない。
                StartTick = 8, EndTick = 19,
                OffsetS = 0.75f, OffsetY = 0.8f, Width = 2.8f, Height = 1.5f,
                Damage = 35, KnockdownValue = 14f,
                HitstunTicks = 36, HitstopTicks = 5, TargetHitstopTicks = 8, KnockbackS = 3.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillRising,
            Name = "ライジングスラッシュ",
            TotalTicks = 46,
            IsSkill = true,
            InvincibleTicks = 46,
            SkillFreezeTicks = 24,

            // 暗転中に深く構えて溜め、明けてから踏み込んで振り上げる。
            StepSpeed = 4f,
            StepStartTick = 22,
            StepEndTick = 30,
            Hitbox = new HitboxDef
            {
                StartTick = 29, EndTick = 37,
                OffsetS = 1.3f, OffsetY = 1.6f, Width = 3.4f, Height = 3.2f,
                Damage = 75, KnockdownValue = 25f,
                HitstunTicks = 46, HitstopTicks = 7, TargetHitstopTicks = 30, KnockbackS = 3f, LaunchY = 14.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillMeteor,
            Name = "メテオブレイク",
            TotalTicks = 54,
            IsSkill = true,
            InvincibleTicks = 54,
            SkillFreezeTicks = 28,

            // 暗転中に跳び上がり、頂点付近で溜めてから、暗転明けに急降下する。判定は着地の衝撃波だけに付く。
            // 空中で出したときの浮きは、溜めている間に元の高さより下がらない強さにする。
            GroundLeapVelY = 17f,
            AirOverrideVelS = 1.5f,
            AirOverrideVelY = 9.5f,
            DiveStartTick = 28,
            DiveVelS = 9f,
            DiveVelY = -28f,
            LandingImpactTick = 36,
            Hitbox = new HitboxDef
            {
                StartTick = 36, EndTick = 44,
                OffsetS = 0.4f, OffsetY = 1.2f, Width = 5.6f, Height = 2.6f,
                Damage = 95, KnockdownValue = 30f,
                HitstunTicks = 40, HitstopTicks = 8, TargetHitstopTicks = 32, KnockbackS = 4f, LaunchY = 12f,
                KnockbackAwayFromAttacker = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillGrandCross,
            Name = "グランドクロス",
            TotalTicks = 118,
            IsSkill = true,
            InvincibleTicks = 118,
            SkillFreezeTicks = 32,
            StepSpeed = 3f,
            StepStartTick = 30,
            StepEndTick = 38,

            // 1段目で手前へ軽く浮かせ、約1秒(59F)溜めてから2段目の叩き割りで高く浮かせる。
            // 溜めている間に落ちて逃げないよう、1段目の相手はヒットストップで溜めの終わり際まで縫い止め、浮き上がる途中へ2段目を当てる。
            Hitbox = new HitboxDef
            {
                StartTick = 36, EndTick = 40,
                OffsetS = 1.4f, OffsetY = 1.1f, Width = 4f, Height = 2.2f,
                Damage = 55, KnockdownValue = 15f,
                HitstunTicks = 40, HitstopTicks = 8, TargetHitstopTicks = 62, KnockbackS = -1.5f, LaunchY = 5.5f,
                KnockbackAwayFromAttacker = true, // 負の速度なので、背中側の相手も手前へ引き寄せる。
            },
            SecondHitbox = new HitboxDef
            {
                StartTick = 100, EndTick = 106,
                // 踏み込みで追い越した相手も逃さないよう、背中側へは1段目より広く取る。
                OffsetS = 1.3f, OffsetY = 1.6f, Width = 4.6f, Height = 3.4f,
                Damage = 105, KnockdownValue = 30f,
                HitstunTicks = 40, HitstopTicks = 9, TargetHitstopTicks = 36, KnockbackS = 5f, LaunchY = 12.5f,
            },
        },

        // --- 大剣の追加スキル（エルソードのエルス参考） ---
        new MoveDef
        {
            Id = MoveId.SkillMegaSlash,
            Name = "メガスラッシュ",
            TotalTicks = 52,
            IsSkill = true,
            InvincibleTicks = 52,
            SkillFreezeTicks = 20,

            // 暗転中に大きく振りかぶり、明けてから横一文字に振り抜く。
            StepSpeed = 3f,
            StepStartTick = 20,
            StepEndTick = 30,
            Hitbox = new HitboxDef
            {
                StartTick = 27, EndTick = 36,
                OffsetS = 1.6f, OffsetY = 1.1f, Width = 4.6f, Height = 2.6f,
                Damage = 85, KnockdownValue = 28f,
                HitstunTicks = 42, HitstopTicks = 8, TargetHitstopTicks = 28, KnockbackS = 8f, LaunchY = 6f,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillTripleGeyser,
            Name = "パワーゲイザー",
            TotalTicks = 56,
            IsSkill = true,
            InvincibleTicks = 56,
            SkillFreezeTicks = 20,

            // 地面に剣を突き立て、前方へ衝撃波の柱を手前から3本立てる。柱に触れている間は当たり続ける。
            Hitbox = new HitboxDef
            {
                StartTick = 26, EndTick = 34,
                Damage = 18, KnockdownValue = 7f,
                HitstunTicks = 34, HitstopTicks = 3, TargetHitstopTicks = 5, KnockbackS = 0.6f, LaunchY = 4.5f,
            },
            Projectile = new ProjectileSpawnDef
            {
                Kind = ProjectileKind.GeyserWave, SpawnTick = 26, Count = 3, IntervalTicks = 7, LifeTicks = 28,
                OffsetS = 1.5f, OffsetY = 1.6f, SpacingS = 1.8f, HalfWidth = 0.75f, HalfHeight = 1.6f,
                Piercing = true, MultiHitIntervalTicks = 7,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillCounter,
            Name = "カウンター",
            TotalTicks = 90,
            IsSkill = true,

            // 発生7fから30fがカウンター判定。成立すると37f目へ移り、0.5秒後（67f目）に切り上げが出る。
            // 何も受けなければ56fで終わり、判定は出ない。暗転のない通常スキル。
            Hitbox = new HitboxDef
            {
                StartTick = 67, EndTick = 79,
                OffsetS = 1.1f, OffsetY = 1f, Width = 2.6f, Height = 2.8f,
                Damage = 55, KnockdownValue = 20f,
                HitstunTicks = 36, HitstopTicks = 6, TargetHitstopTicks = 16, KnockbackS = 3f, LaunchY = 11f,
            },
        },
        new MoveDef
        {
            Id = MoveId.SkillArmageddonBlade,
            Name = "パワースラッシュ",
            TotalTicks = 96,
            IsSkill = true,
            InvincibleTicks = 96,
            SkillFreezeTicks = 32,

            // 大きく振りかぶって、前方をまとめて斬り払う。
            StepSpeed = 2.5f,
            StepStartTick = 32,
            StepEndTick = 44,
            Hitbox = new HitboxDef
            {
                StartTick = 46, EndTick = 58,
                OffsetS = 1.8f, OffsetY = 1.5f, Width = 6f, Height = 4f,
                Damage = 170, KnockdownValue = 45f,
                HitstunTicks = 44, HitstopTicks = 10, TargetHitstopTicks = 38, KnockbackS = 7f, LaunchY = 14f,
            },
        },

        // --- 敵専用（見てから避けられるよう、溜めを長く取る） ---
        new MoveDef
        {
            Id = MoveId.EnemySlash,
            Name = "敵 前斬り",
            TotalTicks = 32,
            StepSpeed = 3f,
            StepStartTick = 8,
            StepEndTick = 13,
            Hitbox = new HitboxDef
            {
                StartTick = 12, EndTick = 16,
                OffsetS = 0.95f, OffsetY = 0.75f, Width = 1.8f, Height = 1.3f,
                Damage = 14, MpGain = 4f, KnockdownValue = 15f,
                HitstunTicks = 22, HitstopTicks = 4, KnockbackS = 3f,
            },
        },
        new MoveDef
        {
            Id = MoveId.EnemyHeavySa,
            Name = "敵 SA強撃",
            TotalTicks = 46,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 24,
            StepSpeed = 5f,
            StepStartTick = 17,
            StepEndTick = 23,
            Hitbox = new HitboxDef
            {
                StartTick = 21, EndTick = 26,
                OffsetS = 1.15f, OffsetY = 0.95f, Width = 2.3f, Height = 1.9f,
                Damage = 28, MpGain = 6f, KnockdownValue = 45f,
                HitstunTicks = 34, HitstopTicks = 7, KnockbackS = 8f, LaunchY = 6.5f,
                ForceKnockdown = true,
            },
        },

        // --- ボス専用 ---
        new MoveDef
        {
            Id = MoveId.BossCleaver,
            Name = "ボス 大剣薙ぎ払い",
            TotalTicks = 62,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 40,
            StepSpeed = 3f,
            StepStartTick = 31,
            StepEndTick = 39,
            Hitbox = new HitboxDef
            {
                StartTick = 34, EndTick = 40,
                OffsetS = 1.5f, OffsetY = 1f, Width = 2.8f, Height = 2f,
                Damage = 24, MpGain = 4f, KnockdownValue = 30f,
                HitstunTicks = 30, HitstopTicks = 6, KnockbackS = 6.5f,
            },
        },
        new MoveDef
        {
            Id = MoveId.BossCharge,
            Name = "ボス 突進",
            TotalTicks = 72,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 54,
            StepSpeed = 11.5f,
            StepStartTick = 40,
            StepEndTick = 54,
            Hitbox = new HitboxDef
            {
                StartTick = 40, EndTick = 54,
                OffsetS = 0.9f, OffsetY = 0.95f, Width = 2.2f, Height = 1.9f,
                Damage = 32, MpGain = 6f, KnockdownValue = 50f,
                HitstunTicks = 36, HitstopTicks = 7, KnockbackS = 9.5f, LaunchY = 6.5f,
                ForceKnockdown = true,
            },
        },
        new MoveDef
        {
            Id = MoveId.BossQuake,
            Name = "ボス 大地砕き",
            TotalTicks = 78,
            IsSkill = true,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 56,

            // 深くかがんで溜め、跳び上がって頂点で構えてから落ちる。判定は着地の衝撃波だけに付く。
            // 頂点は最も低い足場(2.3m)より下に抑え、跳んだ先の足場に乗ってしまわないようにする。
            GroundLeapStartTick = 29,
            GroundLeapVelY = 13.2f,
            DiveStartTick = 43,
            DiveVelY = -32f,
            LandingImpactTick = 46,
            Hitbox = new HitboxDef
            {
                StartTick = 46, EndTick = 54,
                OffsetS = 0f, OffsetY = 1f, Width = 5.4f, Height = 2f,
                Damage = 42, MpGain = 8f, KnockdownValue = 60f,
                HitstunTicks = 40, HitstopTicks = 9, KnockbackS = 10.5f, LaunchY = 8f,
                ForceKnockdown = true,
                KnockbackAwayFromAttacker = true,
            },
        },

        new MoveDef
        {
            Id = MoveId.LargeBossSlam,
            Name = "大型ボス 巨岩砕き",
            TotalTicks = 100,
            IsSkill = true,
            SuperArmorStartTick = 1,
            SuperArmorEndTick = 70,

            // 48f の溜めの間、前方の床に警告を出す。手前の衝撃波に続いて、奥へもう1段走る。
            Hitbox = new HitboxDef
            {
                StartTick = 49, EndTick = 55,
                OffsetS = 2.2f, OffsetY = 1f, Width = 4.4f, Height = 2f,
                Damage = 60, MpGain = 8f, KnockdownValue = 60f,
                HitstunTicks = 42, HitstopTicks = 10, KnockbackS = 9f, LaunchY = 8f,
                ForceKnockdown = true,
            },
            SecondHitbox = new HitboxDef
            {
                StartTick = 62, EndTick = 68,
                OffsetS = 6.2f, OffsetY = 1f, Width = 4f, Height = 2f,
                Damage = 60, MpGain = 8f, KnockdownValue = 60f,
                HitstunTicks = 42, HitstopTicks = 10, KnockbackS = 9f, LaunchY = 8f,
                ForceKnockdown = true,
            },
        },

        .. CreateBowMoves(),
        .. CreateStaffMoves(),
    ]);
}
