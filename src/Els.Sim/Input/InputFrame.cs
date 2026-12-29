namespace Els.Sim;

/// <summary>
/// 1ティック分の入力（押下状態のみ）。立ち上がりは <see cref="FighterState.PrevButtons"/> との差分で
/// Sim側が求めるため、通信・リプレイではこの値だけを送ればよい。
/// </summary>
public readonly record struct InputFrame(InputButtons Buttons)
{
    public static readonly InputFrame Empty = new(InputButtons.None);

    public bool IsHeld(InputButtons button) => (Buttons & button) != 0;
}
