using System;
using Godot;

namespace Els.Game.Flow;

/// <summary>画面を暗くして、見えない間に中身を差し替え、また明るくする幕。一時停止中も動く。</summary>
public partial class ScreenFader : CanvasLayer
{
    /// <summary>差し替えで処理が詰まっても、明るくなる途中を飛ばさないための、1フレームの長さの上限。</summary>
    private const float MaxStep = 1f / 30f;

    private ColorRect _curtain = null!;
    private Action? _atBlack;
    private bool _opening;

    /// <summary>暗くなるまでと、明るくなるまでの秒数。</summary>
    public float Duration { get; init; } = 0.28f;

    /// <summary>暗くなっている途中か、明るくなっている途中か。</summary>
    public bool IsBusy => _atBlack is not null || _opening;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _curtain = new ColorRect { Name = "Curtain", Color = new Color(0.02f, 0.03f, 0.06f, 0f), Visible = false };
        AddChild(_curtain);
        _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    /// <summary>暗くしてから <paramref name="atBlack"/> を呼び、明るくする。</summary>
    /// <returns>前の切り替えが終わっていなければ、何もせずに false。</returns>
    public bool Run(Action atBlack)
    {
        if (IsBusy)
        {
            return false;
        }

        _atBlack = atBlack;
        return true;
    }

    /// <summary>真っ暗な状態から明るくする。起動直後に使う。</summary>
    public void OpenFromBlack()
    {
        SetAlpha(1f);
        _opening = true;
    }

    public override void _Process(double delta)
    {
        var step = Mathf.Min((float)delta, MaxStep) / Duration;
        if (_atBlack is { } atBlack)
        {
            SetAlpha(Mathf.Min(_curtain.Color.A + step, 1f));
            if (_curtain.Color.A >= 1f)
            {
                _atBlack = null;
                _opening = true;
                atBlack();
            }
        }
        else if (_opening)
        {
            SetAlpha(Mathf.Max(_curtain.Color.A - step, 0f));
            _opening = _curtain.Color.A > 0f;
        }
    }

    private void SetAlpha(float alpha)
    {
        _curtain.Color = _curtain.Color with { A = alpha };
        _curtain.Visible = alpha > 0f;
    }
}
