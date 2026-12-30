using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 暗転スキルとボスの大技の炸裂演出。輪・光の柱・三日月・閃光などを技ごとに組み合わせ、時間差で弾けさせる。
/// 部品はすべて使い回すので、ノードは増えない。
/// </summary>
public partial class Shockwaves3D : Node3D
{
    /// <summary>同時に出せる部品の数。最も多い技の約2発分。</summary>
    private const int Capacity = 64;

    /// <summary>カメラへ正対する光を、キャラクターに隠れないよう手前へ出す距離。</summary>
    private const float FrontZ = 0.5f;

    /// <summary>床に敷く光を、床と重ならないよう浮かせる高さ。</summary>
    private const float FloorY = 0.06f;

    /// <summary>白熱した芯の色。これだけは加算合成にして、下の色を白く飛ばす。</summary>
    private static readonly Color Core = new(1.3f, 1.3f, 1.3f);

    /// <summary>XZ平面の輪を、カメラへ正対させる向き。</summary>
    private static readonly Basis Upright = new(Vector3.Right, Mathf.Pi * 0.5f);

    private readonly Slot[] _slots = new Slot[Capacity];
    private int _next;
    private Mesh _ring = null!;
    private Mesh _thinRing = null!;
    private Mesh _disc = null!;
    private Mesh _streak = null!;
    private Mesh _beam = null!;
    private Mesh _crescent = null!;
    private Mesh _spikes = null!;
    private Mesh _cracks = null!;

    /// <summary>これから出す部品の基準。X がラインの +s、Z がカメラ側。</summary>
    private Transform3D _frame;

    public override void _Ready()
    {
        _ring = GlowMeshes.CreateRing(0.55f);
        _thinRing = GlowMeshes.CreateRing(0.82f);
        _disc = GlowMeshes.CreateDisc();
        _streak = GlowMeshes.CreateStreak();
        _beam = GlowMeshes.CreateBeam();
        _crescent = GlowMeshes.CreateCrescent();
        _spikes = GlowMeshes.CreateSpikes();
        _cracks = GlowMeshes.CreateCracks();
        for (var i = 0; i < Capacity; i++)
        {
            // 半透明度を個別に動かすため、マテリアルは部品ごとに持つ。
            // 技の色は、明るい空の前でも白飛びせずに見えるよう、加算ではなく重ね塗りにする。
            var paint = ViewParts.CreateGlowMaterial();
            paint.BlendMode = BaseMaterial3D.BlendModeEnum.Mix;
            var node = ViewParts.AddMesh(this, $"Glow{i}", _ring, paint, Vector3.Zero);
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.Visible = false;
            _slots[i] = new Slot(node, paint, ViewParts.CreateGlowMaterial());
        }
    }

    public override void _Process(double delta)
    {
        for (var i = 0; i < Capacity; i++)
        {
            ref var slot = ref _slots[i];
            if (slot.Active)
            {
                slot.Age += (float)delta;
                Apply(ref slot);
            }
        }
    }

    /// <summary>技の一撃が出た瞬間の演出を出す。</summary>
    /// <param name="hitIndex">何段目の一撃か（0始まり）。</param>
    public void Spawn(Stage3D stage, in FighterState attacker, MoveDef move, int hitIndex)
    {
        var hitbox = hitIndex > 0 ? move.SecondHitbox!.Value : move.Hitbox;
        SetFrame(stage, attacker.S + (attacker.Facing * hitbox.OffsetS), attacker.Y);
        var color = SwingPose.Get(move.Id, hitIndex).Color;
        var radius = hitbox.Width * 0.75f;
        switch (move.Id)
        {
            case MoveId.SkillRising:
                SpawnRising(color, radius, attacker.Facing);
                break;
            case MoveId.SkillMeteor:
                SpawnMeteor(color, radius);
                break;
            case MoveId.SkillGrandCross when hitIndex == 0:
                SpawnCrossOpening(color, attacker.Facing);
                break;
            case MoveId.SkillGrandCross:
                SpawnCrossFinish(color, radius);
                break;
            case MoveId.BowSkillAssaultKick:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, color, 1.3f);
                break;
            case MoveId.BowSkillAssaultKickFinish:
                SpawnRising(color, radius, attacker.Facing);
                break;
            case MoveId.StaffZ4:
                SpawnBurst(Vector3.Up * hitbox.OffsetY, new Color("ff9ae0"), hitbox.Width * 0.6f);
                break;
            case MoveId.StaffXXZ:
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height, attacker.Facing);
                break;
            case MoveId.StaffSkillManaPillar:
                SpawnFlames(color, hitbox.Width * 0.5f, hitbox.Height * 1.25f, attacker.Facing);
                SpawnBeam(color, 0f, 2.1f, 6.4f, 0f, 0.7f);
                SpawnBeam(new Color("ffc23a"), 0f, 1.3f, 6f, 0.04f, 0.6f);
                SpawnBeam(Core, 0f, 0.55f, 6.8f, 0f, 0.5f);
                SpawnFloorRing(color, radius * 1.3f, 0.1f);
                break;
            case MoveId.BossQuake:
                SpawnQuake(color, hitbox.Width * 0.5f);
                break;
            default:
                if (move.Projectile is { } shot)
                {
                    // 弾を放った手元の閃光。
                    SetFrame(stage, attacker.S + (attacker.Facing * 0.8f), attacker.Y);
                    SpawnBurst(Vector3.Up * Mathf.Min(shot.OffsetY, 1.6f), color, 1.5f);
                    SpawnFloorRing(color, 2f, 0f);
                    break;
                }

                SpawnFloorRing(color, radius, 0f);
                break;
        }
    }

    /// <summary>飛び道具が爆発した演出を出す。</summary>
    /// <param name="y">爆心の高さ。</param>
    /// <param name="floorY">爆心の真下の床の高さ。</param>
    public void SpawnExplosion(Stage3D stage, float s, float y, float floorY, Color color, float radius)
    {
        SetFrame(stage, s, y);
        var hot = color.Lerp(new Color("ffd040"), 0.5f);
        SpawnBurst(Vector3.Zero, color, radius);
        SpawnFlash(new Vector3(0f, 0f, FrontZ * 0.5f), hot, radius * 0.95f, 0.36f);
        if (y - floorY > radius)
        {
            return;
        }

        SetFrame(stage, s, floorY);
        SpawnFloorRing(hot, radius * 1.25f, 0.04f);
        for (var i = -1; i <= 1; i++)
        {
            SpawnBeam(hot, i * radius * 0.5f, radius * 0.24f, radius * (i == 0 ? 1.7f : 1.15f), Mathf.Abs(i) * 0.05f, 0.4f);
        }
    }

    /// <summary>突進で蹴り上げる土煙と火花を、足元に残す。</summary>
    public void SpawnChargeTrail(Stage3D stage, in FighterState attacker)
    {
        SetFrame(stage, attacker.S, attacker.Y);
        var color = SwingPose.Get(attacker.ActiveMove).Color;
        SpawnFloorRing(color, 1.1f, 0f);
        for (var i = 0; i < 3; i++)
        {
            var height = 0.25f + (i * 0.55f);
            Emit(new Glow(_streak, color, 0.35f)
            {
                From = new Vector3(attacker.Facing * -0.4f, height, FrontZ),
                To = new Vector3(attacker.Facing * (-1.7f + (i * 0.3f)), height + 0.15f, FrontZ),
                ScaleFrom = new Vector3(0.9f, 0.09f, 1f),
                ScaleTo = new Vector3(0.35f, 0.03f, 1f),
            });
        }
    }

    /// <summary>敵が現れた場所に、光の柱と輪を立てる。</summary>
    public void SpawnArrival(Stage3D stage, float s, float y, Color color, float radius)
    {
        SetFrame(stage, s, y);
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.5f, 0.1f);
        SpawnBeam(color, 0f, radius * 0.6f, radius * 3f, 0f, 0.5f);
        SpawnShards(Vector3.Up * 0.3f, color, 8, radius * 1.1f, upperHalfOnly: true);
    }

    /// <summary>瞬間移動の、消えた場所・現れた場所に光を弾けさせる。</summary>
    public void SpawnTeleport(Stage3D stage, float s, float y, Color color)
    {
        SetFrame(stage, s, y);
        SpawnFloorRing(color, 1.5f, 0f);
        SpawnBeam(color, 0f, 0.75f, 3.2f, 0f, 0.45f);
        SpawnBeam(Core, 0f, 0.28f, 3.6f, 0f, 0.35f);
        SpawnBurst(Vector3.Up * 0.8f, color, 1.25f);
    }

    /// <summary>味方を強化する範囲いっぱいまで、魔法の輪を床に広げる。</summary>
    /// <param name="radius">効果の届く距離(m)。</param>
    public void SpawnBuffRing(Stage3D stage, float s, float y, Color color, float radius)
    {
        const float duration = 0.95f;
        SetFrame(stage, s, y);
        for (var i = 0; i < 3; i++)
        {
            Emit(new Glow(i == 0 ? _ring : _thinRing, i == 1 ? color.Lerp(Colors.White, 0.55f) : color, duration)
            {
                From = Vector3.Up * (FloorY + (i * 0.02f)),
                To = Vector3.Up * (FloorY + (i * 0.02f)),
                ScaleFrom = Vector3.One * (radius * 0.05f),
                ScaleTo = Vector3.One * radius,
                Delay = i * 0.12f,
            });
        }

        // 真横に近いカメラでも広がりが分かるよう、輪の左右の縁に光の柱を走らせる。
        foreach (var side in (System.ReadOnlySpan<float>)[-1f, 1f])
        {
            Emit(new Glow(_beam, color.Lerp(Colors.White, 0.35f), duration)
            {
                From = Vector3.Zero,
                To = Vector3.Right * (side * radius),
                ScaleFrom = new Vector3(0.6f, 2.6f, 1f),
                ScaleTo = new Vector3(0.3f, 1.3f, 1f),
            });
        }

        SpawnFacingRing(Vector3.Up * 0.8f, color, 2.4f, 0f);
    }

    private void SetFrame(Stage3D stage, float s, float y)
    {
        var frame = stage.SampleFrame(s);
        _frame = new Transform3D(new Basis(frame.Tangent, Vector3.Up, frame.Lateral), frame.Position + (Vector3.Up * y));
    }

    public void Clear()
    {
        for (var i = 0; i < Capacity; i++)
        {
            _slots[i].Active = false;
            _slots[i].Node.Visible = false;
        }
    }

    /// <summary>ライジングスラッシュ: 光の柱に沿って、三日月の斬撃波が次々と駆け上がる。</summary>
    private void SpawnRising(Color color, float radius, int facing)
    {
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.35f, 0.12f);
        SpawnBeam(color, 0f, 1.5f, 5.5f, 0f, 0.6f);
        SpawnBeam(Core, 0f, 0.5f, 6.5f, 0f, 0.42f);
        for (var i = 0; i < 3; i++)
        {
            var size = 1.15f + (i * 0.25f);
            Emit(new Glow(_crescent, i == 0 ? Core : color, 0.5f)
            {
                From = new Vector3(facing * -0.3f, 0.2f, FrontZ),
                To = new Vector3(facing * 0.35f, 2.2f + (i * 0.75f), FrontZ),
                ScaleFrom = Vector3.One * (size * 0.7f),
                ScaleTo = new Vector3(size * 1.35f, size * 1.1f, 1f),
                Rotation = new Basis(Vector3.Back, facing * -0.3f),
                Delay = i * 0.075f,
            });
        }

        for (var i = 0; i < 9; i++)
        {
            var x = Scatter(i) * 1.9f;
            Emit(new Glow(_streak, i % 3 == 0 ? Core : color, 0.45f)
            {
                From = new Vector3(x, 0.3f, FrontZ * Scatter(i + 5)),
                To = new Vector3(x * 1.1f, 2.4f + (Mathf.Abs(Scatter(i + 11)) * 2f), FrontZ * Scatter(i + 5)),
                ScaleFrom = new Vector3(0.09f, 0.3f, 1f),
                ScaleTo = new Vector3(0.04f, 1f, 1f),
                Delay = i * 0.025f,
            });
        }
    }

    /// <summary>メテオブレイク: 着地点から棘と地割れが放射状に走り、左右へ順に火柱が噴き上がる。</summary>
    private void SpawnMeteor(Color color, float radius)
    {
        var hot = color.Lerp(new Color("ffd040"), 0.5f);
        SpawnFlash(Vector3.Up * 0.5f, Core, 2.4f, 0.22f);
        SpawnFloorRing(hot, radius * 0.7f, 0f);
        SpawnFloorRing(color, radius, 0.08f);
        SpawnFloorRing(color, radius * 1.35f, 0.18f);
        SpawnFacingRing(Vector3.Up * 0.5f, color, radius * 0.6f, 0f);
        SpawnBeam(color, 0f, 1.4f, 5f, 0f, 0.55f);
        SpawnBeam(Core, 0f, 0.5f, 6f, 0f, 0.4f);
        Emit(new Glow(_spikes, hot, 0.5f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.5f, 0.8f),
            ScaleTo = new Vector3(radius * 0.72f, 1.9f, radius * 0.72f),
        });
        Emit(new Glow(_cracks, hot, 1.2f)
        {
            From = Vector3.Up * 0.04f,
            To = Vector3.Up * 0.04f,
            ScaleFrom = Vector3.One * (radius * 0.4f),
            ScaleTo = Vector3.One * (radius * 0.95f),
        });
        for (var i = 1; i <= 3; i++)
        {
            var height = 3.4f - (i * 0.65f);
            SpawnBeam(hot, i * 0.95f, 0.5f, height, i * 0.07f, 0.45f);
            SpawnBeam(hot, i * -0.95f, 0.5f, height, i * 0.07f, 0.45f);
        }

        SpawnShards(Vector3.Up * 0.3f, hot, 12, radius * 0.85f, upperHalfOnly: true);
    }

    /// <summary>大地砕き: 判定の端まで地割れと棘が走り、左右へ順に土柱が噴き上がる。</summary>
    /// <param name="reach">中心から判定の端までの距離。</param>
    private void SpawnQuake(Color color, float reach)
    {
        var dust = new Color("d9b27a");
        SpawnFlash(Vector3.Up * 0.4f, color, 1.9f, 0.22f);
        SpawnFloorRing(color, reach, 0f);
        SpawnFloorRing(dust, reach * 1.25f, 0.09f);
        Emit(new Glow(_cracks, color, 1.1f)
        {
            From = Vector3.Up * 0.04f,
            To = Vector3.Up * 0.04f,
            ScaleFrom = Vector3.One * (reach * 0.4f),
            ScaleTo = Vector3.One * (reach * 1.1f),
        });
        Emit(new Glow(_spikes, dust, 0.45f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.4f, 0.8f),
            ScaleTo = new Vector3(reach, 1.5f, reach),
        });
        for (var i = 1; i <= 3; i++)
        {
            var x = reach * i / 3f;
            SpawnBeam(color, x, 0.42f, 2.3f - (i * 0.35f), i * 0.05f, 0.4f);
            SpawnBeam(color, -x, 0.42f, 2.3f - (i * 0.35f), i * 0.05f, 0.4f);
        }

        SpawnShards(Vector3.Up * 0.3f, dust, 10, reach * 0.9f, upperHalfOnly: true);
    }

    /// <summary>その場で弾ける、小さな閃光と輪と破片。</summary>
    private void SpawnBurst(Vector3 center, Color color, float radius)
    {
        center += Vector3.Back * FrontZ;
        SpawnFlash(center, Core, radius * 0.6f, 0.16f);
        SpawnFacingRing(center, color, radius, 0f);
        SpawnShards(center, color, 8, radius * 1.1f, upperHalfOnly: false);
    }

    /// <summary>手前から奥へ順に噴き上がる炎の柱。</summary>
    /// <param name="reach">中心から判定の端までの距離。</param>
    private void SpawnFlames(Color color, float reach, float height, int facing)
    {
        var hot = color.Lerp(new Color("ffd040"), 0.45f);
        SpawnFloorRing(color, reach, 0f);
        for (var i = 0; i < 5; i++)
        {
            var x = facing * Mathf.Lerp(-0.85f, 0.85f, i / 4f) * reach;
            SpawnBeam(i % 2 == 0 ? color : hot, x, 0.55f, height * (i % 2 == 0 ? 1f : 0.8f), i * 0.03f, 0.42f);
        }

        SpawnShards(Vector3.Up * 0.3f, hot, 9, height * 0.8f, upperHalfOnly: true);
    }

    /// <summary>グランドクロス1段目: 溜めの前触れになる、横一文字の閃光。</summary>
    private void SpawnCrossOpening(Color color, int facing)
    {
        var center = new Vector3(0f, 1f, FrontZ);
        var tilt = facing * -0.1f;
        SpawnSlash(center, color, tilt, 3.4f, 0.45f, 0f, 0.42f);
        SpawnSlash(center, Core, tilt, 2.8f, 0.18f, 0f, 0.34f);
        SpawnFacingRing(center, color, 1.3f, 0f);
        SpawnShards(center, color, 6, 1.6f, upperHalfOnly: false);
    }

    /// <summary>グランドクロス2段目: 巨大な十字の閃光が弾け、遅れて斜めの十字と残光が重なる。</summary>
    private void SpawnCrossFinish(Color color, float radius)
    {
        var center = new Vector3(0f, 1.5f, FrontZ);
        SpawnFlash(center, Core, 1.3f, 0.14f);
        foreach (var angle in (System.ReadOnlySpan<float>)[0f, Mathf.Pi * 0.5f])
        {
            SpawnSlash(center, color, angle, 5f, 1f, 0f, 0.62f);
            SpawnSlash(center, Core, angle, 4.4f, 0.42f, 0f, 0.55f);

            // ヒットストップが続いている間に、細い十字がもう一度走る。
            SpawnSlash(center, color, angle, 5.8f, 0.3f, 0.26f, 0.45f);
        }

        SpawnSlash(center, color, Mathf.Pi * 0.25f, 3f, 0.36f, 0.1f, 0.42f);
        SpawnSlash(center, color, Mathf.Pi * -0.25f, 3f, 0.36f, 0.1f, 0.42f);
        SpawnFacingRing(center, color, radius * 0.75f, 0f);
        SpawnFacingRing(center, color, radius * 1.05f, 0.14f);
        SpawnFloorRing(color, radius, 0f);
        SpawnFloorRing(color, radius * 1.4f, 0.14f);
        SpawnBeam(color, 0f, 1.2f, 6.5f, 0.04f, 0.6f);
        Emit(new Glow(_spikes, color, 0.45f)
        {
            From = Vector3.Up * 0.03f,
            To = Vector3.Up * 0.03f,
            ScaleFrom = new Vector3(0.8f, 0.4f, 0.8f),
            ScaleTo = new Vector3(radius * 0.7f, 1.4f, radius * 0.7f),
        });
        SpawnShards(center, color, 14, radius, upperHalfOnly: false);
    }

    private void SpawnFloorRing(Color color, float radius, float delay) => Emit(new Glow(_ring, color, 0.45f)
    {
        From = Vector3.Up * FloorY,
        To = Vector3.Up * FloorY,
        ScaleFrom = Vector3.One * (radius * 0.15f),
        ScaleTo = Vector3.One * radius,
        Delay = delay,
    });

    private void SpawnFacingRing(Vector3 center, Color color, float radius, float delay) => Emit(new Glow(_thinRing, color, 0.4f)
    {
        From = center,
        To = center,
        ScaleFrom = Vector3.One * (radius * 0.15f),
        ScaleTo = Vector3.One * radius,
        Rotation = Upright,
        Delay = delay,
    });

    private void SpawnFlash(Vector3 center, Color color, float radius, float duration) => Emit(new Glow(_disc, color, duration)
    {
        From = center,
        To = center,
        ScaleFrom = Vector3.One * (radius * 0.4f),
        ScaleTo = Vector3.One * radius,
    });

    /// <summary>細くなりながら消える光の柱。重ね塗りでくすまないよう、技の色より白く寄せる。</summary>
    private void SpawnBeam(Color color, float x, float width, float height, float delay, float duration) => Emit(new Glow(_beam, color == Core ? Core : color.Lerp(Colors.White, 0.4f), duration)
    {
        From = new Vector3(x, 0f, 0f),
        To = new Vector3(x, 0f, 0f),
        ScaleFrom = new Vector3(width, height * 0.35f, 1f),
        ScaleTo = new Vector3(width * 0.3f, height, 1f),
        Delay = delay,
    });

    /// <summary>一気に伸び、細くなって消える直線の斬撃。</summary>
    private void SpawnSlash(Vector3 center, Color color, float angle, float length, float width, float delay, float duration) =>
        Emit(new Glow(_streak, color, duration)
        {
            From = center,
            To = center,
            ScaleFrom = new Vector3(length * 0.3f, width, 1f),
            ScaleTo = new Vector3(length, width * 0.4f, 1f),
            Rotation = new Basis(Vector3.Back, angle),
            Delay = delay,
        });

    /// <summary>中心から飛び散る光の破片。</summary>
    private void SpawnShards(Vector3 center, Color color, int count, float distance, bool upperHalfOnly)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (i + 0.5f + (Scatter(i) * 0.3f)) * (upperHalfOnly ? Mathf.Pi : Mathf.Tau) / count;
            var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var reach = distance * (1f + (Scatter(i + 7) * 0.3f));
            Emit(new Glow(_streak, i % 3 == 0 ? Core : color, 0.45f)
            {
                From = center + (direction * 0.3f),
                To = center + (direction * reach),
                ScaleFrom = new Vector3(0.6f, 0.1f, 1f),
                ScaleTo = new Vector3(0.22f, 0.03f, 1f),
                Rotation = new Basis(Vector3.Back, angle),
            });
        }
    }

    /// <summary>番号ごとに決まった、-1〜1 のばらつき。</summary>
    private static float Scatter(int index) => (Mathf.PosMod(index * 0.618034f, 1f) * 2f) - 1f;

    private void Emit(in Glow glow)
    {
        ref var slot = ref _slots[_next];
        _next = (_next + 1) % Capacity;
        slot.Glow = glow;
        slot.Frame = _frame;
        slot.Age = 0f;
        slot.Active = true;
        slot.Node.Mesh = glow.Mesh;
        slot.Node.MaterialOverride = glow.Color == Core ? slot.Light : slot.Paint;
        Apply(ref slot);
    }

    private static void Apply(ref Slot slot)
    {
        ref readonly var glow = ref slot.Glow;
        var t = (slot.Age - glow.Delay) / glow.Duration;
        slot.Active = t < 1f;
        slot.Node.Visible = t is >= 0f and < 1f;
        if (!slot.Node.Visible)
        {
            return;
        }

        // 一気に広がり、減速しながら消える。
        var spread = 1f - Mathf.Pow(1f - t, 3f);
        (glow.Color == Core ? slot.Light : slot.Paint).AlbedoColor = glow.Color with { A = 1f - (t * t) };
        slot.Node.Transform = slot.Frame * new Transform3D(
            glow.Rotation.ScaledLocal(glow.ScaleFrom.Lerp(glow.ScaleTo, spread)), glow.From.Lerp(glow.To, spread));
    }

    /// <summary>1つの光の形と動き。位置と大きさは From から To へ、減速しながら変わる。</summary>
    private readonly record struct Glow(Mesh Mesh, Color Color, float Duration)
    {
        public Vector3 From { get; init; }
        public Vector3 To { get; init; }
        public Vector3 ScaleFrom { get; init; }
        public Vector3 ScaleTo { get; init; }
        public Basis Rotation { get; init; } = Basis.Identity;

        /// <summary>出るまでの秒数。</summary>
        public float Delay { get; init; }
    }

    private struct Slot(MeshInstance3D node, StandardMaterial3D paint, StandardMaterial3D light)
    {
        public readonly MeshInstance3D Node = node;
        public readonly StandardMaterial3D Paint = paint;
        public readonly StandardMaterial3D Light = light;
        public Glow Glow;
        public Transform3D Frame;
        public float Age;
        public bool Active;
    }
}
