using static Els.Sim.InputButtons;

namespace Els.Sim.Tests;

/// <summary>再現できる、でたらめな操作の列。移動は長めに、攻撃とスキルは短く押す。</summary>
internal static class InputScript
{
    public static InputFrame[] Create(int seed, int count)
    {
        var random = new Random(seed);
        InputButtons[] moves = [None, Left, Right, Left, Right, Down, Up];
        InputButtons[] actions = [None, None, Jump, AttackZ, AttackZ, AttackX, AttackX, Skill1, Skill2, Skill3, Skill4];
        var frames = new InputFrame[count];
        var (move, action) = (None, None);
        var (moveLeft, actionLeft) = (0, 0);
        for (var i = 0; i < count; i++)
        {
            if (moveLeft-- <= 0)
            {
                (move, moveLeft) = (moves[random.Next(moves.Length)], random.Next(2, 40));
            }

            if (actionLeft-- <= 0)
            {
                (action, actionLeft) = (action == None ? actions[random.Next(actions.Length)] : None, random.Next(1, 8));
            }

            frames[i] = new InputFrame(move | action);
        }

        return frames;
    }
}
