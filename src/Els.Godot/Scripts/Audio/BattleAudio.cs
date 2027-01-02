using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Audio;

/// <summary>BGMの曲。</summary>
public enum BgmTrack
{
    /// <summary>CH.1 の朝の道中。練習場とタイトルでも使う。</summary>
    StageMorning,

    /// <summary>CH.2 の黄昏の道中。</summary>
    StageDusk,

    /// <summary>CH.3 以降の月光の道中。</summary>
    StageNight,

    /// <summary>休憩エリア。</summary>
    Rest,

    /// <summary>精鋭ボス。</summary>
    EliteBoss,

    /// <summary>大型ボス。対戦でも使う。</summary>
    LargeBoss,

    /// <summary>エリアボス。</summary>
    AreaBoss,
}

/// <summary>
/// BGMを流し、Simの出来事を効果音にする。Simへは一切書き戻さないので、鳴っても鳴らなくても対戦の結果は変わらない。
/// </summary>
[GlobalClass]
public partial class BattleAudio : Node
{
    private const int VoiceCount = 12;
    private const float PitchJitter = 0.06f;

    /// <summary>同じティックに同じ音が重なったとき（2体同時ヒットなど）、2つ目以降を下げる量。</summary>
    private const float StackedVolumeDb = -6f;

    /// <summary>判定が出る何ティック前に素振り音を鳴らすか。音の盛り上がりを刃が届く瞬間に合わせる。</summary>
    private const int SwingLeadTicks = 3;

    /// <summary>ヒットストップがこれ以上の技を、中・重の音にする。</summary>
    private const int MediumHitstopTicks = 5;
    private const int HeavyHitstopTicks = 7;

    /// <summary>これ以下の音量は無音とみなす。</summary>
    private const float SilentVolume = 0.001f;

    /// <summary>曲を切り替えるとき、前の曲が消えるまでと、次の曲が立ち上がるまでの秒数。</summary>
    private const float BgmFadeOutSeconds = 0.9f;
    private const float BgmFadeInSeconds = 0.35f;

    /// <summary><see cref="BgmTrack"/> 順の、曲のファイルと、曲どうしの録音レベルを揃える補正。</summary>
    private static readonly (string Path, float TrimDb)[] BgmTracks =
    [
        ("res://Audio/stage_bgm.mp3", 0f),
        ("res://Audio/stage_dusk_bgm.mp3", 0f),
        ("res://Audio/stage_night_bgm.mp3", 0f),
        ("res://Audio/rest_bgm.mp3", 0f),
        ("res://Audio/elite_boss_bgm.mp3", 0f),
        ("res://Audio/boss_bgm.mp3", 0f),
        ("res://Audio/area_boss_bgm.mp3", 0f),
    ];

    private static readonly StringName BusName = "SE";
    private static readonly StringName BgmBusName = "BGM";

    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[VoiceCount];
    private readonly RandomNumberGenerator _random = new();
    private SoundBank _bank = null!;
    private int _nextVoice;
    private uint _playedThisTick;
    private int _bus = -1;
    private int _bgmBus = -1;
    private readonly AudioStreamPlayer?[] _bgmPlayers = new AudioStreamPlayer?[BgmTracks.Length];
    private BgmTrack? _bgmTrack;
    private Tween? _bgmFade;
    private bool _muted;
    private float _bgmVolume = 1f;
    private float _seVolume = 1f;

    /// <summary>効果音全体の基準音量。<see cref="SeVolume"/> が1のときの大きさ。</summary>
    [Export] public float MasterVolumeDb { get; set; } = -6f;

    /// <summary>BGMの基準音量。<see cref="BgmVolume"/> が1のときの大きさ。</summary>
    [Export] public float BgmVolumeDb { get; set; } = -12f;

    /// <summary>タイトルで、BGMを抑える量。</summary>
    private const float CalmVolumeDb = -6f;
    private bool _calm;

    /// <summary>BGMを落ち着いた音量に抑えるか。</summary>
    public bool Calm
    {
        get => _calm;
        set
        {
            _calm = value;
            ApplyBgmVolume();
        }
    }

    /// <summary>効果音とBGMをまとめて消す。</summary>
    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            ApplyBgmVolume();
            ApplySeVolume();
        }
    }

    /// <summary>BGMの音量（0〜1）。基準音量に掛け合わせ、変えるとすぐ反映する。</summary>
    public float BgmVolume
    {
        get => _bgmVolume;
        set
        {
            _bgmVolume = Mathf.Clamp(value, 0f, 1f);
            ApplyBgmVolume();
        }
    }

    /// <summary>効果音の音量（0〜1）。基準音量に掛け合わせ、変えるとすぐ反映する。</summary>
    public float SeVolume
    {
        get => _seVolume;
        set
        {
            _seVolume = Mathf.Clamp(value, 0f, 1f);
            ApplySeVolume();
        }
    }

    public override void _Ready()
    {
        _bus = PrepareBus();
        ApplySeVolume();
        _bank = new SoundBank();
        for (var i = 0; i < VoiceCount; i++)
        {
            _voices[i] = new AudioStreamPlayer { Name = $"Voice{i}", Bus = BusName };
            AddChild(_voices[i]);
        }

        PrepareBgm();
    }

    /// <summary>指定した曲へクロスフェードし、頭からループ再生する。音源がなければ代わりの曲を流し、すでにその曲なら何もしない。</summary>
    public void PlayBgm(BgmTrack track)
    {
        track = ResolveBgm(track);
        if (_bgmTrack == track)
        {
            return;
        }

        var isFirst = _bgmTrack is null;
        _bgmTrack = track;
        _bgmFade?.Kill();

        // オプションで一時停止しても、切替の途中で止めない。音量設定とミュートはバスに掛かるので、フェードとは干渉しない。
        _bgmFade = CreateTween().SetParallel().SetPauseMode(Tween.TweenPauseMode.Process);
        _bgmFade.TweenInterval(BgmFadeOutSeconds);
        for (var i = 0; i < _bgmPlayers.Length; i++)
        {
            if (_bgmPlayers[i] is not { } player)
            {
                continue;
            }

            if (i == (int)track)
            {
                var volume = Mathf.DbToLinear(BgmTracks[i].TrimDb);
                player.VolumeLinear = isFirst ? volume : 0f;
                player.Play();
                _bgmFade.TweenProperty(player, "volume_linear", volume, BgmFadeInSeconds);
            }
            else if (player.Playing)
            {
                _bgmFade.TweenProperty(player, "volume_linear", 0f, BgmFadeOutSeconds);
                _bgmFade.TweenCallback(Callable.From(player.Stop)).SetDelay(BgmFadeOutSeconds);
            }
        }
    }

    /// <summary>鳴っている音を止めてから終わる。再生中のまま終了すると、リソースの解放漏れが報告される。</summary>
    public override void _ExitTree()
    {
        _bgmFade?.Kill();
        foreach (var player in _bgmPlayers)
        {
            player?.Stop();
        }

        foreach (var voice in _voices)
        {
            voice.Stop();
        }

        // 再生の解放は音声スレッドで行われるので、少しだけ待つ。
        OS.DelayMsec(100);
    }

    /// <summary>1ティック分の通知を始める。全ファイターの <see cref="OnFighterTick"/> より前に呼ぶ。</summary>
    public void BeginTick() => _playedThisTick = 0;

    /// <summary>ファイター1体に、このティックで起きた出来事を鳴らす。</summary>
    public void OnFighterTick(in FighterState previous, in FighterState current, FighterEvents events, FighterSpec spec)
    {
        PlayMovement(events);
        PlaySwing(previous, current, events, spec);
        if ((events & FighterEvents.SuperArmorAbsorbed) != 0)
        {
            Play(SoundId.SuperArmorHit);
        }

        if ((events & FighterEvents.HitReceived) != 0)
        {
            // 蓄積でダウンしたときは、軽い技でも決め手として重い音にする。
            var heavy = current.HitstopTimer >= HeavyHitstopTicks || (events & FighterEvents.KnockedDown) != 0;
            Play(heavy ? SoundId.HitHeavy
                : current.HitstopTimer >= MediumHitstopTicks ? SoundId.HitMedium
                : SoundId.HitLight);
        }
    }

    /// <summary>着地と起き上がりだけを鳴らす。ジャンプ・ダッシュ・急降下（その着地を含む）は無音。</summary>
    private void PlayMovement(FighterEvents events)
    {
        if ((events & FighterEvents.Landed) != 0 && (events & FighterEvents.FastFallLanded) == 0)
        {
            Play(SoundId.Land);
        }

        if ((events & FighterEvents.WakeupStarted) != 0)
        {
            Play(SoundId.Wakeup);
        }
    }

    private void PlaySwing(in FighterState previous, in FighterState current, FighterEvents events, FighterSpec spec)
    {
        if (current.ActiveMove == MoveId.None)
        {
            return;
        }

        var move = spec.Moves[current.ActiveMove];
        if (move.SkillFreezeTicks > 0)
        {
            if ((events & FighterEvents.SkillActivated) != 0)
            {
                Play(SoundId.SkillFreeze);
            }

            if (MoveCue.HasRecharge(move) && MoveCue.Reached(previous, current, move.Hitbox.EndTick + 1))
            {
                Play(SoundId.SkillCharge);
            }

            if (MoveCue.Reached(previous, current, MoveCue.GetBurstTick(move)))
            {
                Play(SoundId.SkillBurst);
            }

            // 1段だけの技は、振りの音を炸裂音に任せる。
            if (move.SecondHitbox is null)
            {
                return;
            }
        }

        // ボスの技は、溜めに入った瞬間に警告音を鳴らす。
        if (move.Id is MoveId.BossCleaver or MoveId.BossCharge or MoveId.BossQuake or MoveId.LargeBossSlam && (events & FighterEvents.AttackStarted) != 0)
        {
            Play(SoundId.BossTelegraph);
        }

        // 大技は、力を溜める音も重ねる。叩きつけは振りの音の代わりに炸裂音を鳴らす。
        if (move.Id is MoveId.BossCharge or MoveId.BossQuake or MoveId.LargeBossSlam && (events & FighterEvents.AttackStarted) != 0)
        {
            Play(SoundId.SkillCharge);
        }

        if (move.Id == MoveId.BossQuake)
        {
            if (MoveCue.Reached(previous, current, move.Hitbox.StartTick))
            {
                Play(SoundId.SkillBurst);
            }

            return;
        }

        // 1段目は叩きつけの重い音も重ね、2段目は地面が裂ける音で追いかけさせる。
        if (move is { Id: MoveId.LargeBossSlam, SecondHitbox: { } aftershock })
        {
            if (MoveCue.Reached(previous, current, move.Hitbox.StartTick))
            {
                Play(SoundId.SkillBurst);
                Play(SoundId.HitHeavy);
            }
            else if (MoveCue.Reached(previous, current, aftershock.StartTick))
            {
                Play(SoundId.Explosion);
                Play(SoundId.HitHeavy);
            }

            return;
        }

        // MP不足で弾が出ない技は、発射のタイミングで空振りの音だけ鳴らす。
        if (current.MoveProjectileSuppressed && move.Projectile is { } projectile
            && MoveCue.Reached(previous, current, projectile.SpawnTick))
        {
            Play(SoundId.SwingLight);
        }

        // 弾を放つ技は、振りの音の代わりに PlayShot が鳴る。
        if (move.HasMeleeHitbox && MoveCue.Reached(previous, current, Mathf.Max(move.Hitbox.StartTick - SwingLeadTicks, 1)))
        {
            Play(move.DiveStartTick > 0 ? SoundId.SwingDive
                : move.Hitbox.HitstopTicks >= MediumHitstopTicks ? SoundId.SwingHeavy
                : SoundId.SwingLight);
        }
    }

    /// <summary>飛び道具を放った音を鳴らす。</summary>
    public void PlayShot(ProjectileKind kind) => Play(kind switch
    {
        <= ProjectileKind.PhoenixArrow or ProjectileKind.LanceArrow or ProjectileKind.ThunderArrow
            or ProjectileKind.MeteorArrow or ProjectileKind.HellPhoenix => SoundId.BowShot,
        ProjectileKind.SwordShot or ProjectileKind.HomingSlash or ProjectileKind.FallingSword => SoundId.SwingLight,
        ProjectileKind.CrescentWave or ProjectileKind.GiantSword => SoundId.SwingHeavy,
        ProjectileKind.GeyserWave or ProjectileKind.SwordPillar or ProjectileKind.ShockwaveBurst or ProjectileKind.FlamePillar => SoundId.Explosion,
        _ => SoundId.MagicCast,
    });

    public void PlayExplosion() => Play(SoundId.Explosion);

    /// <summary>フロア一掃の WIPEOUT 表示の音。</summary>
    public void PlayWipeout() => Play(SoundId.SkillBurst);

    /// <summary>ステージギミックの予告が出た音。</summary>
    public void PlayHazardWarning() => Play(SoundId.BossTelegraph);

    /// <summary>ステージギミックが炸裂した音。</summary>
    public void PlayHazardImpact()
    {
        Play(SoundId.Explosion);
        Play(SoundId.HitHeavy);
    }

    /// <summary>ボスが降り立つ地響きを鳴らす。</summary>
    public void PlayBossLanding() => Play(SoundId.HitHeavy);

    private void Play(SoundId id)
    {
        var bit = 1u << (int)id;
        var stacked = (_playedThisTick & bit) != 0;
        _playedThisTick |= bit;

        var voice = TakeVoice();
        voice.Stream = _bank[id];
        voice.VolumeDb = _bank.GetVolumeDb(id) + (stacked ? StackedVolumeDb : 0f);

        // 溜めの音は長さを次の一撃に合わせてあるので、速さを揺らさない。
        voice.PitchScale = id == SoundId.SkillCharge ? 1f : _random.RandfRange(1f - PitchJitter, 1f + PitchJitter);
        voice.Play();
    }

    /// <summary>空いている再生枠を順に使う。すべて鳴っていれば、最も前に鳴らし始めた枠を譲ってもらう。</summary>
    private AudioStreamPlayer TakeVoice()
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            var index = (_nextVoice + i) % VoiceCount;
            if (!_voices[index].Playing)
            {
                _nextVoice = (index + 1) % VoiceCount;
                return _voices[index];
            }
        }

        var oldest = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % VoiceCount;
        return oldest;
    }

    private void ApplyBgmVolume() => ApplyBusVolume(_bgmBus, BgmVolumeDb + (_calm ? CalmVolumeDb : 0f), _bgmVolume);

    private void ApplySeVolume() => ApplyBusVolume(_bus, MasterVolumeDb, _seVolume);

    private void ApplyBusVolume(int bus, float baseDb, float volume)
    {
        // バスの用意ができる前に設定された値は、_Ready で反映する。
        if (bus < 0)
        {
            return;
        }

        var silent = volume <= SilentVolume;
        AudioServer.SetBusMute(bus, _muted || silent);
        if (!silent)
        {
            AudioServer.SetBusVolumeDb(bus, baseDb + Mathf.LinearToDb(volume));
        }
    }

    /// <summary>音源がまだ置かれていない曲を、近い場面の曲に置き換える。</summary>
    private BgmTrack ResolveBgm(BgmTrack track) => _bgmPlayers[(int)track] is not null
        ? track
        : track switch
        {
            BgmTrack.StageDusk or BgmTrack.StageNight or BgmTrack.Rest => BgmTrack.StageMorning,
            BgmTrack.EliteBoss or BgmTrack.AreaBoss => BgmTrack.LargeBoss,
            _ => track,
        };

    private void PrepareBgm()
    {
        _bgmBus = AudioServer.GetBusIndex(BgmBusName);
        if (_bgmBus < 0)
        {
            _bgmBus = AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(_bgmBus, BgmBusName);
        }

        ApplyBgmVolume();

        for (var i = 0; i < BgmTracks.Length; i++)
        {
            var path = BgmTracks[i].Path;
            if (!ResourceLoader.Exists(path))
            {
                continue;
            }

            var stream = ResourceLoader.Load<AudioStreamMP3>(path);
            stream.Loop = true;

            // オプションで一時停止している間も流し続け、音量を聞きながら調整できるようにする。
            var player = new AudioStreamPlayer { Name = $"Bgm{(BgmTrack)i}", Stream = stream, Bus = BgmBusName, ProcessMode = ProcessModeEnum.Always };
            AddChild(player);
            _bgmPlayers[i] = player;
        }
    }

    /// <summary>効果音専用のバスを用意する。同時に多く鳴っても割れないよう、最後にリミッターを通す。</summary>
    private static int PrepareBus()
    {
        var bus = AudioServer.GetBusIndex(BusName);
        if (bus < 0)
        {
            bus = AudioServer.BusCount;
            AudioServer.AddBus();
            AudioServer.SetBusName(bus, BusName);
            AudioServer.AddBusEffect(bus, new AudioEffectHardLimiter { CeilingDb = -1f });
        }

        return bus;
    }
}
