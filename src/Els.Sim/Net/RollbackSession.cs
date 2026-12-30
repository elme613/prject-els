namespace Els.Sim;

/// <summary>送信する、自分の入力1フレーム分。</summary>
public readonly record struct LocalInput(int Frame, InputFrame Input);

/// <summary>
/// ロールバック方式の通信対戦・協力プレイの進行役。相手の入力を待たずに予測で進み、外れていたら巻き戻してやり直す。
/// 通信そのものは行わない。1フレームごとの使い方は次のとおり。
/// <list type="number">
/// <item>届いた相手の入力を <see cref="ReceiveRemoteInput"/> で渡す。</item>
/// <item><see cref="SetLocalInput"/> で自分の入力を決め、<see cref="CopyRecentLocalInputs"/> の履歴とともに送る。</item>
/// <item><see cref="AdvanceFrame"/> で進める。</item>
/// </list>
/// </summary>
public sealed class RollbackSession
{
    /// <summary>スナップショットと入力を覚えておくフレーム数。</summary>
    public const int BufferFrames = 128;

    /// <summary><see cref="MatchConfig.InputDelay"/> と <see cref="MatchConfig.MaxPredictionFrames"/> の合計の上限。先行した相手の入力も、巻き戻しに要る入力も失わない範囲。</summary>
    public const int MaxLatencyFrames = (BufferFrames / 2) - 2;

    private const int NoRollback = int.MaxValue;

    private readonly MatchSimulation _simulation;
    private readonly InputQueue[] _inputs;

    /// <summary>フレーム f の開始時点の状態を、f を <see cref="BufferFrames"/> で割った余りの枠に置く。</summary>
    private readonly SimSnapshot[] _snapshots = new SimSnapshot[BufferFrames];
    private readonly FighterEvents[] _discardedEvents;

    /// <summary>予測が外れていた最も古いフレーム。なければ <see cref="NoRollback"/>。</summary>
    private int _rollbackFrame = NoRollback;

    public RollbackSession(MatchConfig config)
    {
        if (config.InputDelay < 0 || config.MaxPredictionFrames < 0
            || config.MaxPredictionFrames > MaxLatencyFrames - config.InputDelay)
        {
            throw new ArgumentException(
                $"InputDelay と MaxPredictionFrames は 0 以上で、合計 {MaxLatencyFrames} 以下である必要があります: {config.InputDelay}, {config.MaxPredictionFrames}",
                nameof(config));
        }

        if (config.LocalPlayerIndex < 0 || config.LocalPlayerIndex >= config.PlayerCount)
        {
            throw new ArgumentException($"LocalPlayerIndex が人数の範囲外です: {config.LocalPlayerIndex}", nameof(config));
        }

        _simulation = new MatchSimulation(config);
        _discardedEvents = new FighterEvents[_simulation.FighterCount];
        _snapshots[0] = _simulation.CreateInitialState();
        for (var i = 1; i < BufferFrames; i++)
        {
            _snapshots[i] = _simulation.CreateEmptyState();
        }

        _inputs = new InputQueue[config.PlayerCount];
        for (var i = 0; i < _inputs.Length; i++)
        {
            _inputs[i] = new InputQueue();
            for (var frame = 0; frame < config.InputDelay; frame++)
            {
                _inputs[i].Confirm(frame, InputFrame.Empty);
            }
        }
    }

    public MatchConfig Config => _simulation.Config;

    /// <summary>試合のルール。各ファイターの性能や、敵の枠の番号を引くのに使う。</summary>
    public MatchSimulation Simulation => _simulation;

    /// <summary>次に進めるフレームの番号。</summary>
    public int CurrentFrame { get; private set; }

    /// <summary>全員の入力が揃い、これ以上巻き戻らないフレーム。<see cref="CurrentFrame"/> と等しければ予測なしで進んでいる。</summary>
    public int ConfirmedFrame => Math.Min(ConfirmedInputCount, CurrentFrame);

    /// <summary>これまでに巻き戻した回数。</summary>
    public int RollbackCount { get; private set; }

    /// <summary>これまでに一度で巻き戻した最大のフレーム数。</summary>
    public int MaxRollbackFrames { get; private set; }

    /// <summary>予測で進める上限に達し、相手の入力を待っているか。</summary>
    public bool IsWaitingForRemote => CurrentFrame - ConfirmedInputCount >= Config.MaxPredictionFrames;

    // --- 今の状態。次に AdvanceFrame を呼ぶまで有効 ---
    public ReadOnlySpan<FighterState> CurrentFighters => Current.Fighters;

    /// <summary>1フレーム前の状態。描画の補間に使う。巻き戻した後は、やり直した結果に置き換わっている。</summary>
    public ReadOnlySpan<FighterState> PreviousFighters => Previous.Fighters;

    public ReadOnlySpan<ProjectileState> CurrentProjectiles => Current.Projectiles;

    public ReadOnlySpan<ProjectileState> PreviousProjectiles => Previous.Projectiles;

    public ref readonly WorldState World => ref Current.World;

    /// <summary>協力の進行状態。対戦では初期値のまま。</summary>
    public ref readonly DungeonState Dungeon => ref Current.Dungeon;

    /// <summary>対戦の進行状態。協力では初期値のまま。</summary>
    public ref readonly PvpState Pvp => ref Current.Pvp;

    private SimSnapshot Current => GetSnapshot(CurrentFrame);

    private SimSnapshot Previous => GetSnapshot(Math.Max(CurrentFrame - 1, 0));

    /// <summary>全員の入力が、最初から途切れずに揃っているフレーム数。</summary>
    private int ConfirmedInputCount
    {
        get
        {
            var count = int.MaxValue;
            foreach (var queue in _inputs)
            {
                count = Math.Min(count, queue.ConfirmedCount);
            }

            return count;
        }
    }

    /// <summary>
    /// 今の入力を、<see cref="MatchConfig.InputDelay"/> フレーム後の自分の入力として確定する。
    /// 送信済みの入力と食い違わないよう、同じフレームで重ねて呼んでも最初の入力を保つ。
    /// </summary>
    /// <returns>確定したフレーム番号と入力。そのまま全員へ送る。</returns>
    public LocalInput SetLocalInput(InputFrame input)
    {
        var frame = CurrentFrame + Config.InputDelay;
        var queue = _inputs[Config.LocalPlayerIndex];
        if (queue.TryGet(frame, out var existing))
        {
            return new LocalInput(frame, existing);
        }

        queue.Confirm(frame, input);
        return new LocalInput(frame, input);
    }

    /// <summary>
    /// 相手の入力を受け取る。順番が入れ替わっても、同じものが重ねて届いてもよい。
    /// 予測と違っていたら、次の <see cref="AdvanceFrame"/> で巻き戻す。
    /// </summary>
    /// <returns>
    /// 新しく受け取ったら true。すでに確定したフレーム（開始直後の <see cref="MatchConfig.InputDelay"/> フレームを含む）や、
    /// 先すぎて覚えられないフレームなら、何もせず false。
    /// </returns>
    public bool ReceiveRemoteInput(int playerIndex, int frame, InputFrame input)
    {
        if (playerIndex < 0 || playerIndex >= _inputs.Length || playerIndex == Config.LocalPlayerIndex)
        {
            throw new ArgumentOutOfRangeException(nameof(playerIndex), playerIndex, "相手プレイヤーの番号ではありません。");
        }

        var queue = _inputs[playerIndex];
        if (frame < queue.ConfirmedCount || queue.TryGet(frame, out _))
        {
            return false;
        }

        // 巻き戻しにまだ使う古い入力を、上書きしない範囲だけ受け取る。
        var oldestNeeded = Math.Min(ConfirmedFrame, _rollbackFrame);
        if (frame - oldestNeeded >= BufferFrames - 1)
        {
            return false;
        }

        queue.Confirm(frame, input);
        if (frame < CurrentFrame && queue.GetUsed(frame) != input)
        {
            _rollbackFrame = Math.Min(_rollbackFrame, frame);
        }

        return true;
    }

    /// <summary>連続したフレームの入力をまとめて受け取る。<see cref="CopyRecentLocalInputs"/> で作ったパケット用。</summary>
    public void ReceiveRemoteInputs(int playerIndex, int firstFrame, ReadOnlySpan<InputFrame> inputs)
    {
        for (var i = 0; i < inputs.Length; i++)
        {
            ReceiveRemoteInput(playerIndex, firstFrame + i, inputs[i]);
        }
    }

    /// <summary>
    /// 確定した自分の入力を、新しい方から <paramref name="destination"/> に入るだけ、古い順に写す。
    /// 毎回まとめて送れば、パケットが失われても次で補える。相手を待っている間も送り続けること。
    /// </summary>
    /// <param name="firstFrame">先頭の入力のフレーム番号。</param>
    /// <returns>写した数。</returns>
    public int CopyRecentLocalInputs(Span<InputFrame> destination, out int firstFrame)
    {
        var queue = _inputs[Config.LocalPlayerIndex];
        var count = Math.Min(destination.Length, Math.Min(queue.ConfirmedCount, BufferFrames));
        firstFrame = queue.ConfirmedCount - count;
        for (var i = 0; i < count; i++)
        {
            queue.TryGet(firstFrame + i, out destination[i]);
        }

        return count;
    }

    /// <summary>
    /// 予測が外れていれば巻き戻してやり直し、その後1フレーム進める。先に <see cref="SetLocalInput"/> を呼んでおくこと。
    /// </summary>
    /// <param name="outEvents">
    /// 進めたフレームで各ファイターに起きた出来事。長さは <see cref="MatchSimulation.FighterCount"/>。やり直したフレームの出来事は含まない。
    /// </param>
    /// <returns>進めたら true。相手の入力を待っていて進めなければ false で、<paramref name="outEvents"/> は空になる（やり直しだけは行う）。</returns>
    public bool AdvanceFrame(Span<FighterEvents> outEvents)
    {
        if (outEvents.Length != _simulation.FighterCount)
        {
            throw new ArgumentException($"出来事の出力先は {_simulation.FighterCount} 枠必要です: {outEvents.Length}", nameof(outEvents));
        }

        if (!_inputs[Config.LocalPlayerIndex].TryGet(CurrentFrame + Config.InputDelay, out _))
        {
            throw new InvalidOperationException($"{nameof(AdvanceFrame)} の前に {nameof(SetLocalInput)} を呼んでください。");
        }

        ResimulateFromMisprediction();
        if (IsWaitingForRemote)
        {
            outEvents.Clear();
            return false;
        }

        StepFrom(CurrentFrame, outEvents);
        CurrentFrame++;
        return true;
    }

    /// <summary>
    /// 同期のずれを調べるため、確定したフレームの開始時点のチェックサムを求める。同じフレームの値を相手と比べる。
    /// </summary>
    /// <returns>まだ確定していないか、古すぎて残っていなければ false。</returns>
    public bool TryGetConfirmedChecksum(int frame, out uint checksum)
    {
        // 予測が外れたフレームより後は、やり直すまで古い結果のまま。
        if (frame < 0 || frame > Math.Min(ConfirmedFrame, _rollbackFrame) || GetSnapshot(frame).Frame != frame)
        {
            checksum = 0;
            return false;
        }

        checksum = GetSnapshot(frame).ComputeChecksum();
        return true;
    }

    /// <summary>今の状態を、予測を含んだまま写し取る。</summary>
    public SimSnapshot CaptureCurrent() => Current.Clone();

    private void ResimulateFromMisprediction()
    {
        if (_rollbackFrame == NoRollback)
        {
            return;
        }

        RollbackCount++;
        MaxRollbackFrames = Math.Max(MaxRollbackFrames, CurrentFrame - _rollbackFrame);
        for (var frame = _rollbackFrame; frame < CurrentFrame; frame++)
        {
            StepFrom(frame, _discardedEvents);
        }

        _rollbackFrame = NoRollback;
    }

    /// <summary><paramref name="frame"/> の開始時点の状態から、次のフレームの状態を作る。</summary>
    private void StepFrom(int frame, Span<FighterEvents> events)
    {
        Span<InputFrame> inputs = stackalloc InputFrame[_inputs.Length];
        for (var i = 0; i < inputs.Length; i++)
        {
            inputs[i] = _inputs[i].Use(frame);
        }

        var next = GetSnapshot(frame + 1);
        next.CopyFrom(GetSnapshot(frame));
        _simulation.Step(next, inputs, events);
    }

    private SimSnapshot GetSnapshot(int frame) => _snapshots[frame % BufferFrames];
}
