using Godot;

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

    /// <summary>補間なしで追従対象の正面へ移動する。</summary>
    public void Snap(Stage3D stage, float s, float y)
    {
        _s = s;
        _y = y;
        _lookAhead = 0f;
        _lateral = stage.SampleFrame(s).Lateral;
        Apply(stage);
    }

    /// <param name="speedRatio">進行方向の符号付き速度比（最高速 = ±1）。</param>
    public void Follow(Stage3D stage, float s, float y, float speedRatio, float delta)
    {
        var targetLookAhead = speedRatio * LookAheadDistance;
        _lookAhead = Mathf.Lerp(_lookAhead, targetLookAhead, Damp(LookAheadSharpness, delta));
        _s = Mathf.Lerp(_s, s, Damp(FollowSharpness, delta));
        _y = Mathf.Lerp(_y, y, Damp(VerticalSharpness, delta));

        var targetLateral = stage.SampleFrame(_s + _lookAhead).Lateral;
        _lateral = _lateral.Slerp(targetLateral, Damp(TurnSharpness, delta)).Normalized();
        Apply(stage);
    }

    private static float Damp(float sharpness, float delta) => 1f - Mathf.Exp(-sharpness * delta);

    private void Apply(Stage3D stage)
    {
        if (Camera is null)
        {
            return;
        }

        var pitch = Mathf.DegToRad(PitchDegrees);
        var focus = stage.SampleFrame(_s + _lookAhead).Position + (Vector3.Up * (_y + FocusHeight));
        var back = (_lateral * Mathf.Cos(pitch)) + (Vector3.Up * Mathf.Sin(pitch));

        // 注視点・法線は Stage3D 基準なので、ワールド座標へ直してから置く。
        var toWorld = stage.GlobalTransform;
        Camera.LookAtFromPosition(toWorld * (focus + (back * Distance)), toWorld * focus, Vector3.Up);
    }
}
