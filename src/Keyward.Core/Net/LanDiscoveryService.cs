using System.Net;
using System.Net.Sockets;
using Keyward.Core.Abstractions;

namespace Keyward.Core.Net;

/// <summary>
/// Announces this instance on the local network and keeps a list of the others.
///
/// Everything here is best effort. A network with multicast filtered, a firewall that
/// refuses the bind, a laptop moving between networks: all of these are ordinary and
/// none of them may take the application down. They result in an empty list, which is
/// the honest answer to "who else is here".
/// </summary>
public sealed class LanDiscoveryService : IDisposable
{
    private readonly LanDeviceRegistry registry = new();
    private readonly IClock clock;
    private readonly Lock gate = new();

    private CancellationTokenSource? lifetime;
    private UdpClient? socket;
    private string ownFingerprint = string.Empty;
    private bool disposed;

    public LanDiscoveryService(IClock clock) => this.clock = clock;

    /// <summary>Raised when the visible list of devices changed.</summary>
    public event EventHandler? DevicesChanged;

    /// <summary>True while the beacon is actually running.</summary>
    public bool IsRunning => lifetime is { IsCancellationRequested: false };

    /// <summary>
    /// Last failure, so the view can explain an empty list instead of implying there
    /// is nobody out there.
    /// </summary>
    public string? LastError { get; private set; }

    public IReadOnlyList<DiscoveredDevice> Devices
    {
        get
        {
            lock (gate)
            {
                return registry.Snapshot(ownFingerprint);
            }
        }
    }

    /// <summary>Starts announcing and listening. Safe to call when already running.</summary>
    public void Start(LanAnnouncement self)
    {
        ArgumentNullException.ThrowIfNull(self);
        ObjectDisposedException.ThrowIf(disposed, this);

        if (IsRunning)
        {
            return;
        }

        ownFingerprint = self.Fingerprint;
        LastError = null;

        try
        {
            socket = CreateSocket();
        }
        catch (SocketException ex)
        {
            // Most often the firewall, or another application holding the port.
            LastError = ex.Message;
            return;
        }

        lifetime = new CancellationTokenSource();
        CancellationToken token = lifetime.Token;

        _ = Task.Run(() => AnnounceLoopAsync(self, token), CancellationToken.None);
        _ = Task.Run(() => ListenLoopAsync(token), CancellationToken.None);
        _ = Task.Run(() => PruneLoopAsync(token), CancellationToken.None);
    }

    public void Stop()
    {
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;

        socket?.Dispose();
        socket = null;

        lock (gate)
        {
            registry.Clear();
        }

        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Stop();
    }

    /// <summary>
    /// Reuse is required, not merely convenient: two Keyward instances on one machine
    /// both have to bind the discovery port, and during development that is the normal
    /// case rather than the exotic one.
    /// </summary>
    private static UdpClient CreateSocket()
    {
        var client = new UdpClient();

        client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        client.Client.Bind(new IPEndPoint(IPAddress.Any, LanBeacon.MulticastPort));
        client.JoinMulticastGroup(IPAddress.Parse(LanBeacon.MulticastAddress));

        // Loopback on, so an instance hears its own beacon. The registry filters it out
        // by fingerprint, and hearing it is a cheap confirmation that multicast works.
        client.MulticastLoopback = true;

        return client;
    }

    private async Task AnnounceLoopAsync(LanAnnouncement self, CancellationToken token)
    {
        byte[] packet = LanBeacon.Write(self);
        var destination = new IPEndPoint(
            IPAddress.Parse(LanBeacon.MulticastAddress),
            LanBeacon.MulticastPort);

        while (!token.IsCancellationRequested)
        {
            try
            {
                if (socket is { } client)
                {
                    await client.SendAsync(packet, destination, token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                // A network that came and went. Keep trying: laptops move.
                LastError = ex.Message;
            }

            try
            {
                await Task.Delay(LanBeacon.AnnounceInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ListenLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            UdpReceiveResult result;

            try
            {
                if (socket is not { } client)
                {
                    return;
                }

                result = await client.ReceiveAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return;
            }

            // Anything at all can arrive on a multicast port. A packet that is not ours
            // is not an error, it is Tuesday.
            if (LanBeacon.TryRead(result.Buffer) is not { } announcement)
            {
                continue;
            }

            bool changed;

            lock (gate)
            {
                changed = registry.Record(
                    announcement,
                    result.RemoteEndPoint.Address.ToString(),
                    clock.UtcNow);
            }

            if (changed)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private async Task PruneLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(LanBeacon.AnnounceInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            bool changed;

            lock (gate)
            {
                changed = registry.Prune(clock.UtcNow);
            }

            if (changed)
            {
                DevicesChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
