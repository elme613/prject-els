using Godot;
using static Els.Game.View.ViewParts;

namespace Els.Game.View;

/// <summary>
/// ラインのほぼ真横（わずかに見下ろす水平寄りの角度）から追従する2.5Dカメラ。注視点を s 軸上で滑らかに動かすため、
/// カーブに沿った回り込みも自然に連続する。
/// </summary>
[GlobalClass]
public partial class LineCameraRig : Node3D
{
    private float _s;
    private float _y;
    private float _lookAhead;
    private Vector3 _lateral = Vector3.Back;

    /// <summary>スキル暗転のズームの進み具合（0〜1）。</summary>
    private float _skillZoom;

    /// <summary>揺れの残り振幅(m)と経過秒数。</summary>
    private float _shake;
    private float _shakeTime;

    [Export] public Camera3D? Camera { get; set; }

    [Export] public float Distance { get; set; } = 12f;
    [Export] public float PitchDegrees { get; set; } = 6f;
    [Export] public float FocusHeight { get; set; } = 1.4f;

    /// <summary>最高速（空中ダッシュ）で移動しているときに先読みする距離(m)。</summary>
    [Export] public float LookAheadDistance { get; set; } = 2.2f;

    [Export] public float LookAheadSharpness { get; set; } = 3f;
    [Export] public float FollowSharpness { get; set; } = 12f;
    [Export] public float VerticalSharpness { get; set; } = 7f;
    [Export] public float TurnSharpness { get; set; } = 6f;

    /// <summary>スキル暗転中に寄る距離の倍率と、寄る速さ・戻る速さ。</summary>
    [Export] public float SkillZoomScale { get; set; } = 0.72f;
    [Export] public float SkillZoomInSharpness { get; set; } = 13f;
    [Export] public float SkillZoomOutSharpness { get; set; } = 5f;

    /// <summary>ヒット時の揺れの倍率。0 で無効。</summary>
    [Export] public float ShakeScale { get; set; } = 1f;
    [Export] public float ShakeSharpness { get; set; } = 13f;

    /// <summary>揺れの振幅の上限(m)。暗転スキルの長いヒットストップで揺れすぎ、画面を見失うのを防ぐ。</summary>
    [Export] public float MaxShake { get; set; } = 0.45f;

    /// <summary>補間なしで追従対象の正面へ移動する。</summary>
    public void Snap(Stage3D stage, float s, float y)
    {
        _s = s;
        _y = y;
        _lookAhead = 0f;
        _shake = 0f;
        _skillZoom = 0f;
        _lateral = stage.SampleFrame(s).Lateral;
        Apply(stage);
    }

    /// <summary>当たりの重さに応じて揺らす。弱攻撃(3F)は約1.5cm、フィニッシュ(8F)は約13cm、暗転スキル(15F以上)は上限の <see cref="MaxShake"/>。</summary>
    public void AddHitShake(int hitstopTicks)
    {
        _shake = Mathf.Max(_shake, Mathf.Min(0.0015f * Mathf.Pow(hitstopTicks, 2.15f), MaxShake) * ShakeScale);
        _shakeTime = 0f;
    }

    /// <param name="speedRatio">進行方向の符号付き速度比（最高速 = ±1）。</param>
    /// <param name="skillFocus">スキル暗転中か。追従対象へ寄り、明けると滑らかに戻る。</param>
    public void Follow(Stage3D stage, float s, float y, float speedRatio, bool skillFocus, float delta)
    {
        _skillZoom = Mathf.Lerp(
            _skillZoom, skillFocus ? 1f : 0f, Damp(skillFocus ? SkillZoomInSharpness : SkillZoomOutSharpness, delta));
        var targetLookAhead = speedRatio * LookAheadDistance;
        _lookAhead = Mathf.Lerp(_lookAhead, targetLookAhead, Damp(LookAheadSharpness, delta));
        _s = Mathf.Lerp(_s, s, Damp(FollowSharpness, delta));
        _y = Mathf.Lerp(_y, y, Damp(VerticalSharpness, delta));
        _shake = Mathf.Lerp(_shake, 0f, Damp(ShakeSharpness, delta));
        _shakeTime += delta;

        var targetLateral = stage.SampleFrame(_s + _lookAhead).Lateral;
        _lateral = _lateral.Slerp(targetLateral, Damp(TurnSharpness, delta)).Normalized();
        Apply(stage);
    }

    private void Apply(Stage3D stage)
    {
        if (Camera is null)
        {
            return;
        }

        var pitch = Mathf.DegToRad(PitchDegrees);
        var focus = stage.SampleFrame(_s + _lookAhead).Position + (Vector3.Up * (_y + FocusHeight));
        var back = (_lateral * Mathf.Cos(pitch)) + (Vector3.Up * Mathf.Sin(pitch));

        // カメラと注視点を同時にずらし、向きは変えずに画面だけを揺らす。
        var right = Vector3.Up.Cross(_lateral);
        focus += ((right * Mathf.Sin(_shakeTime * 71f)) + (Vector3.Up * Mathf.Cos(_shakeTime * 89f))) * _shake;

        // 注視点・法線は Stage3D 基準なので、ワールド座標へ直してから置く。
        var toWorld = stage.GlobalTransform;
        Camera.LookAtFromPosition(toWorld * (focus + (back * (Distance * Mathf.Lerp(1f, SkillZoomScale, _skillZoom)))), toWorld * focus, Vector3.Up);
    }
}
