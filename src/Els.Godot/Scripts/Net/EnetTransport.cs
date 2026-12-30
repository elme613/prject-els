using System;
using Godot;

namespace Els.Game.Net;

/// <summary>ENetによる直接接続。</summary>
internal sealed class EnetTransport : INetTransport
{
    private readonly ENetMultiplayerPeer _peer = new();

    public event Action<int>? PeerConnected;

    public event Action<int>? PeerDisconnected;

    public MultiplayerPeer.ConnectionStatus Status => _peer.GetConnectionStatus();

    public string? CloseReason => null;

    public bool RefuseNewConnections
    {
        set => _peer.RefuseNewConnections = value;
    }

    public Error Host(int port, int maxClients)
    {
        var error = _peer.CreateServer(port, maxClients);
        if (error == Error.Ok)
        {
            _peer.PeerConnected += id => PeerConnected?.Invoke((int)id);
            _peer.PeerDisconnected += id => PeerDisconnected?.Invoke((int)id);
        }

        return error;
    }

    public Error Join(string address, int port) => _peer.CreateClient(address, port);

    public void Poll() => _peer.Poll();

    public bool TryReceive(out int sender, out byte[] packet)
    {
        if (_peer.GetAvailablePacketCount() <= 0)
        {
            sender = 0;
            packet = [];
            return false;
        }

        sender = _peer.GetPacketPeer();
        packet = _peer.GetPacket();
        return true;
    }

    public void Send(int targetPeerId, ReadOnlySpan<byte> payload, bool reliable)
    {
        _peer.SetTargetPeer(targetPeerId);
        _peer.TransferMode = reliable ? MultiplayerPeer.TransferModeEnum.Reliable : MultiplayerPeer.TransferModeEnum.Unreliable;
        _peer.PutPacket(payload);
    }

    public void DisconnectPeer(int peerId) => _peer.DisconnectPeer(peerId);

    public void Flush() => _peer.Host?.Flush();

    public void Close() => _peer.Close();
}
