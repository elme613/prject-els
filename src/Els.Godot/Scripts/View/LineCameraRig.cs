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

    /// <summary>メニュー用の構図へ移る進み具合（0〜1）。</summary>
    private float _menuFocus;

    /// <summary>揺れの残り振幅(m)と経過秒数。</summary>
    private float _shake;
    private float _shakeTime;

    /// <summary>揺れが収まる速さ。重い当たりほどゆっくり収める。</summary>
    private float _shakeDecay;

    /// <summary>スキルの溜めによる細かい地鳴りの振幅(m)。</summary>
    private float _rumble;

    /// <summary>注視点を収める s の範囲。null なら追従対象をそのまま追う。</summary>
    public (float Min, float Max)? FocusRange { get; set; }

    /// <summary>右側のメニューに隠れないよう、追従対象へ寄って画面の左側に映すか。滑らかに切り替わる。</summary>
    public bool MenuFraming { get; set; }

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

    /// <summary>最も重い当たり（<see cref="HeaviestHitTicks"/>）で、揺れが収まる速さ。長いヒットストップの間、余韻を残す。</summary>
    [Export] public float HeavyShakeSharpness { get; set; } = 6f;

    /// <summary>スキルを溜め切ったときの地鳴りの振幅(m)。</summary>
    [Export] public float ChargeRumble { get; set; } = 0.022f;

    /// <summary>通常攻撃で最も重い当たりと、揺れが上限に達する当たりのヒットストップ。</summary>
    private const int HeavyHitTicks = 10;
    private const int HeaviestHitTicks = 36;

    /// <summary>メニュー用の構図で、寄る距離の倍率・注視点の高さ・追従対象を映す横の位置（画面の中央が 0、左端が 1）・切り替わる速さ。</summary>
    private const float MenuZoomScale = 0.5f;
    private const float MenuFocusHeight = 0.95f;
    private const float MenuScreenX = 0.5f;
    private const float MenuSharpness = 7f;

    /// <summary>補間なしで追従対象の正面へ移動する。</summary>
    public void Snap(Stage3D stage, float s, float y)
    {
        _s = ClampFocus(s);
        _y = y;
        _lookAhead = 0f;
        _shake = 0f;
        _rumble = 0f;
        _skillZoom = 0f;
        _menuFocus = MenuFraming ? 1f : 0f;
        _lateral = stage.SampleFrame(s).Lateral;
        Apply(stage);
    }

    /// <summary>
    /// 当たりの重さに応じて揺らす。弱攻撃(3F)は約1.5cm、フィニッシュ(8F)は約13cm。
    /// 暗転スキルは10Fを超えた分だけ緩やかに強くし、<see cref="HeaviestHitTicks"/> で上限の <see cref="MaxShake"/> に達する。
    /// </summary>
    public void AddHitShake(int hitstopTicks)
    {
        var heaviness = Mathf.Clamp((hitstopTicks - HeavyHitTicks) / (float)(HeaviestHitTicks - HeavyHitTicks), 0f, 1f);
        var normal = Mathf.Min(0.0015f * Mathf.Pow(Mathf.Min(hitstopTicks, HeavyHitTicks), 2.15f), MaxShake);
        var amplitude = Mathf.Lerp(normal, MaxShake, heaviness) * ShakeScale;
        if (amplitude < _shake)
        {
            return;
        }

        _shake = amplitude;
        _shakeDecay = Mathf.Lerp(ShakeSharpness, HeavyShakeSharpness, heaviness);
        _shakeTime = 0f;
    }

    /// <param name="speedRatio">進行方向の符号付き速度比（最高速 = ±1）。</param>
    /// <param name="skillFocus">スキルの見せ場で追従対象へ寄る強さ（0〜1）。0 になると滑らかに戻る。</param>
    /// <param name="charge">スキルの溜めの進み具合（0〜1）。溜まるほど細かく揺らす。</param>
    public void Follow(Stage3D stage, float s, float y, float speedRatio, float skillFocus, float charge, float delta)
    {
        _skillZoom = Mathf.Lerp(
            _skillZoom, skillFocus, Damp(skillFocus > _skillZoom ? SkillZoomInSharpness : SkillZoomOutSharpness, delta));
        _menuFocus = Mathf.Lerp(_menuFocus, MenuFraming ? 1f : 0f, Damp(MenuSharpness, delta));
        _rumble = charge * charge * ChargeRumble * ShakeScale;
        var targetLookAhead = speedRatio * LookAheadDistance;
        _lookAhead = Mathf.Lerp(_lookAhead, targetLookAhead, Damp(LookAheadSharpness, delta));
        _s = Mathf.Lerp(_s, ClampFocus(s), Damp(FollowSharpness, delta));
        _y = Mathf.Lerp(_y, y, Damp(VerticalSharpness, delta));
        _shake = Mathf.Lerp(_shake, 0f, Damp(_shakeDecay, delta));
        _shakeTime += delta;

        var targetLateral = stage.SampleFrame(_s + _lookAhead).Lateral;
        _lateral = _lateral.Slerp(targetLateral, Damp(TurnSharpness, delta)).Normalized();
        Apply(stage);
    }

    private float ClampFocus(float s) => FocusRange is { } range && !MenuFraming ? Mathf.Clamp(s, range.Min, range.Max) : s;

    private void Apply(Stage3D stage)
    {
        if (Camera is null)
        {
            return;
        }

        var pitch = Mathf.DegToRad(PitchDegrees);
        var focus = stage.SampleFrame(_s + _lookAhead).Position + (Vector3.Up * (_y + Mathf.Lerp(FocusHeight, MenuFocusHeight, _menuFocus)));
        var back = (_lateral * Mathf.Cos(pitch)) + (Vector3.Up * Mathf.Sin(pitch));

        // カメラと注視点を同時にずらし、向きは変えずに画面だけを揺らす。
        var right = Vector3.Up.Cross(_lateral);
        focus += ((right * Mathf.Sin(_shakeTime * 71f)) + (Vector3.Up * Mathf.Cos(_shakeTime * 89f))) * Mathf.Max(_shake, _rumble);

        var distance = Distance * Mathf.Lerp(1f, SkillZoomScale, _skillZoom) * Mathf.Lerp(1f, MenuZoomScale, _menuFocus);
        if (_menuFocus > 0f)
        {
            var size = Camera.GetViewport().GetVisibleRect().Size;
            focus += right * (Mathf.Tan(Mathf.DegToRad(Camera.Fov * 0.5f)) * distance * (size.X / size.Y) * MenuScreenX * _menuFocus);
        }

        // 注視点・法線は Stage3D 基準なので、ワールド座標へ直してから置く。
        var toWorld = stage.GlobalTransform;
        Camera.LookAtFromPosition(toWorld * (focus + (back * distance)), toWorld * focus, Vector3.Up);
    }
}
