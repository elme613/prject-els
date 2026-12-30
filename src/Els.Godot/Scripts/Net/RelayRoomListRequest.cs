using System;
using Els.RelayServer;
using Godot;

namespace Els.Game.Net;

/// <summary>中継サーバーへの、部屋の一覧の問い合わせ。ルームには入らずに、専用のソケットで1度だけ答えを受け取る。</summary>
internal sealed class RelayRoomListRequest
{
    // 時間はすべてミリ秒。
    private const ulong ResendInterval = 500;
    private const ulong Timeout = 4000;

    private readonly PacketPeerUdp _socket = new();
    private byte[] _request = [];
    private uint _requestId;
    private ulong _startedAt;
    private ulong _sentAt;

    /// <summary>答えを待っているか。</summary>
    public bool IsActive { get; private set; }

    /// <summary>問い合わせを始める。前の問い合わせは取りやめる。</summary>
    public Error Start(string serverAddress, int port)
    {
        Cancel();
        var error = serverAddress.Length == 0 ? Error.InvalidParameter : RelayTransport.Connect(_socket, serverAddress, port);
        if (error != Error.Ok)
        {
            return error;
        }

        _requestId = (uint)Random.Shared.Next(1, int.MaxValue);
        _request = RelayProtocol.WriteListRooms(_requestId);
        _startedAt = _sentAt = Time.GetTicksMsec();
        IsActive = true;
        _socket.PutPacket(_request);
        return Error.Ok;
    }

    public void Cancel()
    {
        IsActive = false;
        _socket.Close();
    }

    /// <returns>終わったら true。<paramref name="rooms"/> は届いた一覧で、時間切れなら null。</returns>
    public bool Poll(out RelayRoomInfo[]? rooms)
    {
        rooms = null;
        if (!IsActive)
        {
            return false;
        }

        while (_socket.GetAvailablePacketCount() > 0)
        {
            if (RelayProtocol.TryReadRoomList(_socket.GetPacket(), out var requestId, out var received) && requestId == _requestId)
            {
                rooms = received;
                Cancel();
                return true;
            }
        }

        var now = Time.GetTicksMsec();
        if (now - _startedAt >= Timeout)
        {
            Cancel();
            return true;
        }

        if (now - _sentAt >= ResendInterval)
        {
            _sentAt = now;
            _socket.PutPacket(_request);
        }

        return false;
    }
}
