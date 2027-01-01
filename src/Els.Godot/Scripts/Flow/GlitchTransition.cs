using System;
using Godot;

namespace Els.Game.Flow;

/// <summary>
/// 画面をグリッチさせながらデジタルの幕で閉じ、見えない間に中身を差し替え、幕をほどいて開く。一時停止中も動く。
/// 色は、キャラクターのグリッチワープと揃える。
/// </summary>
public partial class GlitchTransition : CanvasLayer
{
    private const float CloseSeconds = 0.17f;
    private const float OpenSeconds = 0.24f;

    /// <summary>差し替えで処理が詰まっても、途中のコマを飛ばさないための、1フレームの長さの上限。</summary>
    private const float MaxStep = 1f / 30f;

    /// <summary>ノイズの模様を切り替える、1秒あたりの回数。</summary>
    private const float NoiseRate = 30f;

    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;

        uniform sampler2D screen : hint_screen_texture, filter_linear, repeat_disable;

        // 段階の進み具合（0〜1）。opening が 0 なら閉じ、1 なら開いている。
        uniform float progress = 0.0;
        uniform float opening = 0.0;
        uniform float noise_step = 0.0;

        const vec3 CYAN = vec3(0.25, 0.95, 1.0);
        const vec3 MAGENTA = vec3(1.0, 0.25, 0.85);
        const vec3 CURTAIN = vec3(0.012, 0.018, 0.055);

        const float ROWS = 30.0;
        const float COLUMNS = 40.0;
        const float ROW_DELAY = 0.55;
        const float JAG = 0.22;

        float hash(vec2 p) {
            p = fract(p * vec2(0.1031, 0.1030) + vec2(0.137, 0.731));
            p += dot(p, p.yx + 33.33);
            return fract((p.x + p.y) * p.x * 97.31);
        }

        void fragment() {
            vec2 uv = UV;

            // 太さの違う帯が混ざるよう、隣り合う行をところどころ束ねる。
            float row = floor(uv.y * ROWS);
            row = hash(vec2(floor(row / 3.0), 4.7)) > 0.5 ? floor(row / 3.0) * 3.0 : row;
            float column = floor(uv.x * COLUMNS);
            float side = hash(vec2(row, 11.0));
            float along = side > 0.5 ? uv.x : 1.0 - uv.x;

            // 帯ごとに遅れて左右から走る先端。progress が 1 なら、必ず画面の端まで届く。
            float reach = (progress * (1.0 + ROW_DELAY) - hash(vec2(row, 23.0 + opening * 9.0)) * ROW_DELAY) * (1.0 + JAG);
            float ahead = reach - along - hash(vec2(column, row + opening * 57.0)) * JAG;
            float passed = progress >= 1.0 ? 1.0 : progress <= 0.0 ? 0.0 : step(0.0, ahead);
            float cover = mix(passed, 1.0 - passed, opening);
            float closed = mix(progress, 1.0 - progress, opening);
            float storm = smoothstep(0.0, 0.35, closed) * (1.0 - smoothstep(0.92, 1.0, closed));

            // 幕の外に残る画面は、帯ごとに横へずらして色を分ける。
            float slice = floor(uv.y * 54.0);
            float jump = hash(vec2(slice, noise_step));
            float shift = (jump - 0.5) * step(0.45, hash(vec2(slice, noise_step + 71.0))) * 0.13 * storm;
            float split = (0.003 + abs(shift) * 0.22) * storm;
            vec2 at = vec2(uv.x + shift, uv.y);
            vec3 scene = vec3(
                texture(screen, at + vec2(split, 0.0)).r,
                texture(screen, at).g,
                texture(screen, at - vec2(split, 0.0)).b);
            float scan = 0.5 + 0.5 * sin(uv.y * 1130.0);
            scene *= 1.0 - scan * 0.22 * storm;

            // 幕の中は、藍黒に走査線とわずかなデータの粒だけを残す。
            vec3 tint = hash(vec2(row, 37.0)) > 0.5 ? CYAN : MAGENTA;
            vec3 curtain = CURTAIN * (0.8 + scan * 0.5);
            float grain = step(0.965, hash(vec2(floor(uv.x * 96.0), slice + noise_step * 13.0)));
            curtain += tint * grain * 0.2 * storm;

            vec3 color = mix(scene, curtain, cover);

            // 走る先端の光と、画面を横切る細い閃き。
            float edge = exp(-abs(ahead) * 34.0) * storm;
            color += tint * edge * 0.75;
            float streak = step(0.93, hash(vec2(floor(uv.y * 180.0), noise_step + 5.0)))
                * step(0.5, hash(vec2(floor(uv.x * 9.0), slice + noise_step)));
            color = mix(color, tint, streak * storm * 0.5);

            COLOR = vec4(color, 1.0);
        }
        """;

    private static readonly StringName ProgressParameter = "progress";
    private static readonly StringName OpeningParameter = "opening";
    private static readonly StringName NoiseStepParameter = "noise_step";

    private ShaderMaterial _material = null!;
    private ColorRect _curtain = null!;
    private Action? _atPeak;
    private bool _opening;
    private float _progress;
    private float _time;

    /// <summary>閉じている途中か、開いている途中か。</summary>
    public bool IsBusy => IsClosing || _opening;

    /// <summary>閉じている途中で、まだ中身を差し替えていないか。</summary>
    public bool IsClosing => _atPeak is not null;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _curtain = new ColorRect { Name = "Curtain", Material = _material, Visible = false };
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>幕を閉じきってから <paramref name="atPeak"/> を1度だけ呼び、幕を開く。</summary>
    /// <returns>前の切り替えが終わっていなければ、何もせずに false。</returns>
    public bool Run(Action atPeak)
    {
        if (IsBusy)
        {
            return false;
        }

        _atPeak = atPeak;
        _progress = 0f;
        Draw();
        return true;
    }

    /// <summary>途中の切り替えをやめ、幕をすぐに消す。まだ呼んでいない差し替えは呼ばない。</summary>
    public void Cancel()
    {
        _atPeak = null;
        _opening = false;
        _progress = 0f;
        Draw();
    }

    public override void _Process(double delta)
    {
        if (!IsBusy)
        {
            return;
        }

        var step = Mathf.Min((float)delta, MaxStep);
        _time = Mathf.PosMod(_time + step, 8f);
        _progress = Mathf.Min(_progress + (step / (_opening ? OpenSeconds : CloseSeconds)), 1f);
        if (_progress < 1f)
        {
            Draw();
            return;
        }

        if (_atPeak is { } atPeak)
        {
            // 開き始めの 0 は、閉じきったときと同じ不透明な幕になる。
            _atPeak = null;
            _opening = true;
            _progress = 0f;
            Draw();
            atPeak();
            return;
        }

        Cancel();
    }

    private void Draw()
    {
        _curtain.Visible = IsBusy;
        _material.SetShaderParameter(ProgressParameter, _progress);
        _material.SetShaderParameter(OpeningParameter, _opening ? 1f : 0f);
        _material.SetShaderParameter(NoiseStepParameter, Mathf.Floor(_time * NoiseRate));
    }
}
