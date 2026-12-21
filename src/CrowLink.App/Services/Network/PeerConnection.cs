using System.Net.Sockets;
using CrowLink.Models;
using CrowLink.Protocol;

namespace CrowLink.Services.Network;

public sealed class PeerConnection : IAsyncDisposable
{
    private readonly IDisposable _client;
    private int _disposed;

    public PeerConnection(DeviceInfo device, IDisposable client, ProtocolSerializer protocol)
    {
        Device = device;
        _client = client;
        Protocol = protocol;
    }

    public DeviceInfo Device { get; }
    public ProtocolSerializer Protocol { get; }
    public bool IsConnected => _disposed == 0 && (_client is not TcpClient tcp || tcp.Connected);

    public Task SendJsonAsync<T>(MessageType type, T payload, CancellationToken cancellationToken) =>
        Protocol.WriteJsonAsync(type, payload, cancellationToken);

    public Task SendAsync(MessageType type, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        Protocol.WriteAsync(type, payload, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await Protocol.DisposeAsync().ConfigureAwait(false);
        _client.Dispose();
    }
}
