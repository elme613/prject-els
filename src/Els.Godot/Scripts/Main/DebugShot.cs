using Godot;

namespace Els.Game.Main;

/// <summary>
/// 開発用。起動引数に --els-shot があるときだけ、本気モードと暗転スキルを自動で出して
/// 画面を agent-scratch へ保存し、自動で終了する。見た目の確認用。
/// </summary>
public partial class DebugShot : Node
{
    private int _frame;

    public override void _PhysicsProcess(double delta)
    {
        _frame++;
        switch (_frame)
        {
            case 60:
                Input.ActionPress("serious_mode");
                break;
            case 66:
                Input.ActionRelease("serious_mode");
                break;
            case 170:
                Input.ActionPress("skill_4");
                break;
            case 176:
                Input.ActionRelease("skill_4");
                break;
            case 40:
            case 215:
            case 240:
            case 275:
                Capture(_frame);
                break;
            case 320:
                GetTree().Quit();
                break;
        }
    }

    private async void Capture(int frame)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = GetViewport().GetTexture().GetImage();
        image.SavePng($"C:/Users/ELM/agent-scratch/els-frame{frame}.png");
    }
}
