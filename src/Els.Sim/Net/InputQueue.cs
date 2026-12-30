namespace Els.Sim;

/// <summary>1人分の入力のリングバッファ。届いた入力と、シミュレーションで実際に使った入力（予測を含む）を覚える。</summary>
internal sealed class InputQueue
{
    private const int Capacity = RollbackSession.BufferFrames;

    /// <summary>各枠に入っている入力のフレーム番号。空なら -1。</summary>
    private readonly int[] _frames = new int[Capacity];
    private readonly InputFrame[] _inputs = new InputFrame[Capacity];
    private readonly InputFrame[] _used = new InputFrame[Capacity];

    public InputQueue() => Array.Fill(_frames, -1);

    /// <summary>最初から途切れずに届いているフレーム数。これより前の入力はすべて確定している。</summary>
    public int ConfirmedCount { get; private set; }

    public bool TryGet(int frame, out InputFrame input)
    {
        var slot = frame % Capacity;
        var found = _frames[slot] == frame;
        input = found ? _inputs[slot] : InputFrame.Empty;
        return found;
    }

    public void Confirm(int frame, InputFrame input)
    {
        var slot = frame % Capacity;
        _frames[slot] = frame;
        _inputs[slot] = input;
        while (_frames[ConfirmedCount % Capacity] == ConfirmedCount)
        {
            ConfirmedCount++;
        }
    }

    /// <summary>シミュレーションに使う入力を決めて記録する。届いていなければ、その前の最も新しい入力が続くと予測する。</summary>
    public InputFrame Use(int frame)
    {
        var found = TryGet(frame, out var input);
        for (var f = frame - 1; !found && f >= Math.Max(ConfirmedCount - 1, 0); f--)
        {
            found = TryGet(f, out input);
        }

        _used[frame % Capacity] = input;
        return input;
    }

    /// <summary><see cref="Use"/> で最後にこのフレームへ使った入力。</summary>
    public InputFrame GetUsed(int frame) => _used[frame % Capacity];
}
