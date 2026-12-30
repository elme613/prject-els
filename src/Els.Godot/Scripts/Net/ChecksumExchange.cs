using System;
using Els.Sim;

namespace Els.Game.Net;

/// <summary>
/// 1試合分の同期の確認。<see cref="Interval"/> フレームごとに自分の確定した状態のチェックサムを覚え、相手から届いた値と比べる。
/// </summary>
internal sealed class ChecksumExchange
{
    public const int Interval = 30;

    /// <summary>覚えておく自分のチェックサムの数。相手の進みが遅れていても、比べられるだけ残す。</summary>
    private const int HistoryLength = 8;

    private readonly FrameChecksum[] _history = new FrameChecksum[HistoryLength];

    /// <summary>各プレイヤーから届いた、まだ比べていないチェックサム。</summary>
    private readonly FrameChecksum?[] _pending = new FrameChecksum?[NetProtocol.MaxPlayers];

    private int _nextFrame = Interval;

    /// <summary>自分の最も新しいチェックサム。パケットが失われてもよいよう、次の値ができるまで毎回送る。</summary>
    public FrameChecksum? Latest { get; private set; }

    /// <summary>新しく確定したフレームがあれば、チェックサムを記録する。</summary>
    public void Record(RollbackSession session)
    {
        while (_nextFrame <= session.ConfirmedFrame)
        {
            if (session.TryGetConfirmedChecksum(_nextFrame, out var value))
            {
                var checksum = new FrameChecksum(_nextFrame, value);
                _history[GetSlot(_nextFrame)] = checksum;
                Latest = checksum;
            }
            else if (session.CurrentFrame - _nextFrame < RollbackSession.BufferFrames)
            {
                // 巻き戻し待ち。やり直しが済んでから記録する。
                return;
            }

            _nextFrame += Interval;
        }
    }

    /// <summary>届いたチェックサムを預かる。前の値を比べ終えるまでは、新しい値で上書きしない。</summary>
    public void Receive(int playerIndex, FrameChecksum checksum)
    {
        if (checksum.Frame > 0 && checksum.Frame % Interval == 0)
        {
            _pending[playerIndex] ??= checksum;
        }
    }

    /// <summary>自分も確定したフレームについて、預かった値と比べる。</summary>
    /// <returns>食い違ったフレーム。なければ null。</returns>
    public int? FindMismatch()
    {
        foreach (ref var pending in _pending.AsSpan())
        {
            if (pending is not { } remote || remote.Frame >= _nextFrame)
            {
                continue;
            }

            pending = null;
            var local = _history[GetSlot(remote.Frame)];
            if (local.Frame == remote.Frame && local.Value != remote.Value)
            {
                return remote.Frame;
            }
        }

        return null;
    }

    private static int GetSlot(int frame) => frame / Interval % HistoryLength;
}
