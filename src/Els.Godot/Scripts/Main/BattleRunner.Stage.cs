using System;
using Els.Game.Flow;
using Els.Game.View;
using Els.Sim;
using Godot;

namespace Els.Game.Main;

/// <summary>ランのステージ演出。フロア間のグリッチワープ・ボスの見た目の切り替え・ステージギミック・デバッグ用のステージジャンプを受け持つ。</summary>
public partial class BattleRunner
{
    /// <summary>WIPEOUT 演出のうち、体が乱れ始めるティック。</summary>
    private const int WarpOutTick = (int)(RunRules.WipeoutTicks * 0.55f);

    /// <summary>ワープアウト中に、デジタルの粒を散らす間隔のティック数。</summary>
    private const int WarpBurstInterval = 5;

    /// <summary>次のフロアで物質化するまでの秒数。</summary>
    private const float WarpInSeconds = 0.35f;

    private const int WaveShake = 30;
    private const int CrystalShake = 16;

    /// <summary>衝撃波が噴き上がるとき、火花と土柱を出す間隔(m)。</summary>
    private const float WaveBurstSpacing = 3.2f;

    private static readonly Color WarpCyan = new(0.25f, 0.95f, 1f);
    private static readonly Color WarpMagenta = new(1f, 0.25f, 0.85f);
    private static readonly Color WaveColor = new("ff6a1e");
    private static readonly Color CrystalImpactColor = new("59d8ff");

    private StageHazards3D _hazards = null!;

    /// <summary>物質化の残り（1〜0）。0 ならワープ中でない。</summary>
    private float _warpIn;
    private float _glitchTime;

    // --- グリッチワープ ---
    /// <summary>次のフロアの入口で、プレイヤーをデジタルの粒から物質化させ始める。<see cref="ShowFloor"/> の後に呼ぶ。</summary>
    private void WarpIn()
    {
        _warpIn = 1f;
        SpawnWarpBurst(WarpCyan);
        SpawnWarpBurst(WarpMagenta);
    }

    private void ResetGlitch()
    {
        _warpIn = 0f;
        Fighter.SetGlitch(0f, 0f);
    }

    /// <summary>ワープアウトの間、シアンとマゼンタの粒を交互に散らす。</summary>
    private void PlayWarpOut(RunSnapshot run)
    {
        var ticks = run.Run.PhaseTicks - WarpOutTick;
        if (ticks >= 0 && ticks % WarpBurstInterval == 0)
        {
            SpawnWarpBurst(ticks / WarpBurstInterval % 2 == 0 ? WarpCyan : WarpMagenta);
        }
    }

    /// <summary>足元から頭まで高さを分けて粒を散らす。1か所に重ねると、光が溶け合って色が飛ぶ。</summary>
    private void SpawnWarpBurst(Color color)
    {
        ref readonly var player = ref _current[_localPlayer];
        for (var i = 0; i < 4; i++)
        {
            _particles.SpawnBurst(Stage, player.S, player.Y + 0.25f + (i * 0.4f), color, count: 9, speed: 3.6f, size: 0.075f, life: 0.5f, rise: 0.4f);
        }
    }

    /// <summary>ランの段階から、プレイヤーの体の乱れを決める。</summary>
    private void UpdateGlitch(float alpha, float delta)
    {
        _glitchTime = Mathf.PosMod(_glitchTime + delta, 64f);
        var amount = 0f;
        if (_run is { } run)
        {
            if (run.Run.SubPhase == RunSubPhase.WipeoutTransition)
            {
                amount = Mathf.Clamp((run.Run.PhaseTicks - 1 + alpha - WarpOutTick) / (RunRules.WipeoutTicks - WarpOutTick), 0f, 1f);
            }
            else if (run.Run.IsPaused)
            {
                // カードや行き先の選択中と特殊ノードの中では、次の戦闘が始まるまで姿を消したまま待つ。
                amount = 1f;
            }
            else if (_warpIn > 0f)
            {
                // 暗転が明けるか、グリッチの幕が開き始めるまでは、物質化を進めない。
                if (!_floorFader.IsBusy && !_glitchTransition.IsClosing)
                {
                    _warpIn = Mathf.Max(_warpIn - (delta / WarpInSeconds), 0f);
                }

                amount = _warpIn;
            }
        }

        Fighter.SetGlitch(amount, _glitchTime);
    }

    // --- ボス ---
    /// <summary>ステージの種類に合わせて、ボスの見た目と名前を切り替える。ボスのいないステージでは、精鋭ボスにしておく。</summary>
    private void ShowBoss(NodeKind node)
    {
        var (view, name, tier) = node switch
        {
            NodeKind.LargeBoss => (_bosses[1], DungeonHud.LargeBossName, "大型ボス"),
            NodeKind.AreaBoss => (_bosses[2], DungeonHud.AreaBossName, "エリアボス"),
            NodeKind.EliteBoss when _run is not null => (_bosses[0], DungeonHud.EliteBossName, "精鋭ボス"),
            _ => (_bosses[0], DungeonHud.EliteBossName, null),
        };
        foreach (var boss in _bosses)
        {
            boss.Visible = false;
        }

        _enemies[^1] = view;
        BattleHud.Dungeon.SetBossInfo(name, tier);
    }

    // --- ステージギミック ---
    private void AddStageHazards()
    {
        _hazards = new StageHazards3D { Name = "StageHazards" };
        Stage.AddChild(_hazards);
        _hazards.Warned += () => Audio.PlayHazardWarning();
        _hazards.Struck += PlayHazardImpact;
    }

    private void PlayHazardImpact(StageHazard hazard)
    {
        var ground = Stage.Map.GroundY;
        Audio.PlayHazardImpact();
        if (hazard.Kind == StageHazardKind.CrystalFall)
        {
            _shockwaves.SpawnArrival(Stage, hazard.S, ground, CrystalImpactColor, 1.5f);
            _particles.SpawnBurst(Stage, hazard.S, ground + 0.3f, CrystalImpactColor, count: 80, speed: 5.5f, size: 0.1f, life: 0.6f, rise: 0.7f);
            CameraRig.AddHitShake(CrystalShake);
            return;
        }

        for (var s = hazard.S - hazard.HalfWidth + (WaveBurstSpacing * 0.5f); s < hazard.S + hazard.HalfWidth; s += WaveBurstSpacing)
        {
            _shockwaves.SpawnArrival(Stage, s, ground, WaveColor, 0.9f);
            _particles.SpawnBurst(Stage, s, ground + 0.4f, WaveColor, count: 70, speed: 6f, size: 0.1f, life: 0.6f, rise: 0.8f);
        }

        CameraRig.AddHitShake(WaveShake);
    }

    // --- デバッグ用のステージジャンプ ---
    private void AddRunJumps()
    {
        foreach (var (text, chapter, stage) in (ReadOnlySpan<(string, int, int)>)[("1-1", 1, 1), ("1-3 精鋭", 1, 3), ("1-4 大型", 1, 4), ("8-4", 8, 4)])
        {
            _options.AddRunJump(text, () => JumpToStage(chapter, stage));
            if (stage == 1)
            {
                _options.AddRunJump("1-2 分岐", JumpToRoute);
            }
        }

        _options.AddRunJump("エリアボス", () => JumpToStage(0, 0, isAreaBoss: true));
        _options.AddRunJump("次ステージへ", () =>
        {
            if (_run is { } run)
            {
                var (chapter, stage, isAreaBoss) = RunRules.FromFloor(run.Run.Floor + 1);
                JumpToStage(chapter, stage, isAreaBoss);
            }
        });
        _options.OpenChanged += open =>
        {
            if (open)
            {
                _options.ShowRunJumps(_run is { Run.IsFinished: false });
            }
        };
    }

    private void JumpToStage(int chapter, int stage, bool isAreaBoss = false)
    {
        if (_run is { Run.IsFinished: false } run)
        {
            ChangeFloor(run, () =>
            {
                _chosenStage2Slot = null;
                return RunSim.DebugJumpToStage(_runRules, run, chapter, stage, isAreaBoss);
            });
        }
    }

    /// <summary>1-1 を突破した直後まで進め、X-2 の行き先を選ぶマップを開く。</summary>
    private void JumpToRoute()
    {
        if (_run is { Run.IsFinished: false } run)
        {
            ChangeFloor(run, () => AdvanceToRoute(run));
        }
    }

    private bool AdvanceToRoute(RunSnapshot run)
    {
        if (!RunSim.DebugJumpToStage(_runRules, run, 1, 1))
        {
            return false;
        }

        var map = _runRules.GetActiveMap(run.Run);
        for (var i = RunRules.FirstMinion; i < RunRules.FighterCount; i++)
        {
            run.Fighters[i] = FighterState.CreateVanished(map, map.MaxS) with { AttackInstanceId = run.Fighters[i].AttackInstanceId };
        }

        // WIPEOUT 演出の最後の1ティックだけを進め、行き先の抽選は本来の流れに任せる。
        (run.Run.Phase, run.Run.SubPhase, run.Run.PhaseTicks) = (RunPhase.Intermission, RunSubPhase.WipeoutTransition, RunRules.WipeoutTicks - 1);
        FinishWipeout(run);
        return true;
    }
}
