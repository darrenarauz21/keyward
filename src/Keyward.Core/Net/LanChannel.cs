using System.Net.Sockets;
using Keyward.Core.Exceptions;

namespace Keyward.Core.Net;

/// <summary>
/// One TCP conversation, framed.
///
/// Nothing here is trusted. The peer is on the same network, which says nothing about
/// who they are: every frame is bounded before it is read, and every read has a
/// deadline so a peer that opens a socket and says nothing cannot pin a task forever.
/// </summary>
internal sealed class LanChannel : IDisposable
{
    /// <summary>Long enough for a person to read digits aloud, short enough to give up.</summary>
    internal static TimeSpan PairingTimeout => TimeSpan.FromMinutes(3);

    /// <summary>Plenty for a bundle of entries on a local network.</summary>
    internal static TimeSpan TransferTimeout => TimeSpan.FromSeconds(30);

    private readonly TcpClient client;
    private readonly NetworkStream stream;

    private LanChannel(TcpClient client)
    {
        this.client = client;
        stream = client.GetStream();
    }

    internal static async Task<LanChannel> ConnectAsync(
        string address,
        int port,
        CancellationToken cancellationToken)
    {
        var client = new TcpClient();

        try
        {
            await client.ConnectAsync(address, port, cancellationToken).ConfigureAwait(false);
            return new LanChannel(client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal static LanChannel Adopt(TcpClient accepted) => new(accepted);

    internal async Task SendAsync(
        LanMessageKind kind,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        byte[] frame = LanFraming.Write(kind, body.Span);
        await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one frame, giving up after <paramref name="timeout"/>. The deadline is
    /// the point: without it, a peer that connects and stalls holds a task open until
    /// the process ends.
    /// </summary>
    internal async Task<(LanMessageKind Kind, byte[] Body)> ReceiveAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);

        byte[] header = new byte[LanFraming.HeaderSize];
        await ReadExactlyAsync(header, deadline.Token).ConfigureAwait(false);

        int length = LanFraming.ReadHeader(header, out LanMessageKind kind);

        byte[] body = new byte[length];

        if (length > 0)
        {
            await ReadExactlyAsync(body, deadline.Token).ConfigureAwait(false);
        }

        return (kind, body);
    }

    public void Dispose()
    {
        stream.Dispose();
        client.Dispose();
    }

    private async Task ReadExactlyAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        int read = 0;

        while (read < buffer.Length)
        {
            int chunk = await stream
                .ReadAsync(buffer.AsMemory(read), cancellationToken)
                .ConfigureAwait(false);

            if (chunk == 0)
            {
                throw new VaultIntegrityException("The connection closed mid-message.");
            }

            read += chunk;
        }
    }
}
