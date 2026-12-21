using System.IO;
using System.Text;
using CrowLink.Services.Mobile;

internal static class MobileWebSocketRegression
{
    private static byte[] Frame(byte opcode, bool final, byte[] payload, bool mask = true)
    {
        using var data = new MemoryStream(); data.WriteByte((byte)(opcode | (final ? 128 : 0)));
        data.WriteByte((byte)(payload.Length | (mask ? 128 : 0)));
        byte[] key = [1, 2, 3, 4]; if (mask) data.Write(key);
        for (var i = 0; i < payload.Length; i++) data.WriteByte((byte)(payload[i] ^ (mask ? key[i % 4] : 0)));
        return data.ToArray();
    }
    private sealed class Wire(byte[] input) : Stream
    {
        private readonly MemoryStream _input = new(input);
        public readonly MemoryStream Output = new();
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] b, int o, int n) => _input.Read(b, o, n);
        public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken token = default) => _input.ReadAsync(b, token);
        public override void Write(byte[] b, int o, int n) => Output.Write(b, o, n);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken token = default) => Output.WriteAsync(b, token);
        public override void Flush() { } public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
    }
    public static async Task RunAsync()
    {
        var utf8 = Encoding.UTF8.GetBytes("한글");
        using var wire = new Wire([.. Frame(1, false, utf8[..1]), .. Frame(9, true, [42]), .. Frame(0, true, utf8[1..]), .. Frame(1, true, Encoding.UTF8.GetBytes("next"))]);
        await using var socket = new MobileWebSocket(wire);
        if (await socket.ReceiveTextAsync(CancellationToken.None) != "한글" || await socket.ReceiveTextAsync(CancellationToken.None) != "next")
            throw new Exception("Fragment reassembly or next-message boundary failed.");
        if (!wire.Output.ToArray().SequenceEqual(new byte[] { 138, 1, 42 })) throw new Exception("Interleaved ping was not answered.");
        async Task Reject(byte[] bytes, int limit = 16)
        {
            using var badWire = new Wire(bytes); await using var badSocket = new MobileWebSocket(badWire);
            try { await badSocket.ReceiveTextAsync(CancellationToken.None, limit); }
            catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
            throw new Exception("Invalid or oversized WebSocket message was accepted.");
        }
        await Reject(Frame(0, true, [1]));
        await Reject([.. Frame(1, false, [1]), .. Frame(1, true, [2])]);
        await Reject(Frame(9, false, []));
        await Reject(Frame(1, true, [1], false));
        await Reject([.. Frame(1, false, new byte[9]), .. Frame(0, true, new byte[9])]);
        await Reject(Frame(1, false, [1]));
        await Reject([.. Frame(1, false, [1]), 128, 255, 255, 255, 255, 255, 255, 255, 255, 255]);
    }
}
