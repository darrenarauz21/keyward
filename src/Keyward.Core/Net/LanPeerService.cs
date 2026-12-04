using System.Net;
using System.Net.Sockets;
using Keyward.Core.Abstractions;
using Keyward.Core.Cryptography;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;
using Keyward.Core.Services;

namespace Keyward.Core.Net;

/// <summary>Entries that arrived from a paired device.</summary>
public sealed class LanTransferEventArgs : EventArgs
{
    public required Contact Sender { get; init; }

    public required int EntryCount { get; init; }
}

/// <summary>A paired device told this one the pairing is off.</summary>
public sealed class LanRevocationEventArgs : EventArgs
{
    public required Contact Peer { get; init; }
}

/// <summary>
/// The TCP side of local network sharing: listening for other instances, pairing with
/// them, and moving sealed bundles once paired.
///
/// The connection itself is not treated as a secure channel and does not try to be.
/// Everything that matters rides inside the same sealed bundle used for .klshare
/// files, which is signed by the sender and sealed to the recipient. A network
/// attacker can drop or delay traffic; they cannot read it or forge it.
/// </summary>
public sealed class LanPeerService : IDisposable
{
    private readonly IdentityService identity;
    private readonly IContactService contacts;
    private readonly ShareService share;
    private readonly IClock clock;

    private CancellationTokenSource? lifetime;
    private TcpListener? listener;
    private string deviceName = string.Empty;
    private bool disposed;

    public LanPeerService(
        IdentityService identity,
        IContactService contacts,
        ShareService share,
        IClock clock)
    {
        this.identity = identity;
        this.contacts = contacts;
        this.share = share;
        this.clock = clock;
    }

    /// <summary>Another device is asking to pair. The view shows the digits and decides.</summary>
    public event EventHandler<LanPairingSession>? PairingRequested;

    public event EventHandler<LanTransferEventArgs>? TransferReceived;

    public event EventHandler<LanRevocationEventArgs>? PairingRevoked;

    /// <summary>Reported rather than thrown: a blocked port must not stop the app.</summary>
    public string? LastError { get; private set; }

    /// <summary>The port being listened on, or zero when the listener did not start.</summary>
    public int Port { get; private set; }

    /// <summary>Starts listening. Returns the port, or zero when it could not bind.</summary>
    public int Start(string machineName)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (listener is not null)
        {
            return Port;
        }

        deviceName = machineName;
        LastError = null;

        try
        {
            // Port zero: the operating system picks a free one and the beacon
            // advertises it, so two instances on one machine never collide.
            listener = new TcpListener(IPAddress.Any, 0);
            listener.Start();

            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        catch (SocketException ex)
        {
            LastError = ex.Message;
            listener = null;
            Port = 0;
            return 0;
        }

        lifetime = new CancellationTokenSource();
        _ = Task.Run(() => AcceptLoopAsync(lifetime.Token), CancellationToken.None);

        return Port;
    }

    public void Stop()
    {
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;

        listener?.Stop();
        listener = null;
        Port = 0;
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
    /// Starts a pairing with a device seen on the network. The returned session holds
    /// the digits; nothing is saved until both people confirm.
    /// </summary>
    public async Task<LanPairingSession> BeginPairingAsync(
        DiscoveredDevice device,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        VaultIdentity self = await identity.GetOrCreateAsync(cancellationToken).ConfigureAwait(false);

        LanChannel channel = await LanChannel
            .ConnectAsync(device.Address, device.Port, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            byte[] ephemeral = NewEphemeral();

            var greeting = new PairingGreeting
            {
                DeviceName = deviceName,
                Identity = self.PublicKeys,
                Ephemeral = ephemeral,
            };

            await channel
                .SendAsync(LanMessageKind.PairingHello, greeting.Serialize(), cancellationToken)
                .ConfigureAwait(false);

            (LanMessageKind kind, byte[] body) = await channel
                .ReceiveAsync(LanChannel.PairingTimeout, cancellationToken)
                .ConfigureAwait(false);

            if (kind != LanMessageKind.PairingAck)
            {
                throw new VaultIntegrityException("The other device did not answer the pairing.");
            }

            PairingGreeting peer = PairingGreeting.Deserialize(body);

            return new LanPairingSession(
                channel,
                contacts,
                peer,
                PairingCode.Derive(self.PublicKeys, ephemeral, peer.Identity, peer.Ephemeral),
                isInitiator: true,
                clock);
        }
        catch
        {
            channel.Dispose();
            throw;
        }
    }

    /// <summary>Seals entries to a paired device and hands them over the network.</summary>
    public async Task SendEntriesAsync(
        Contact contact,
        DiscoveredDevice device,
        IReadOnlyList<Guid> credentialIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(device);

        byte[] bundle = await share.SealBundleAsync(contact, credentialIds, cancellationToken)
            .ConfigureAwait(false);

        using LanChannel channel = await LanChannel
            .ConnectAsync(device.Address, device.Port, cancellationToken)
            .ConfigureAwait(false);

        await channel.SendAsync(LanMessageKind.Transfer, bundle, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells a device the pairing is over. Best effort: the pairing is already gone
    /// locally, and a peer that is switched off finds out when it next tries to send.
    /// </summary>
    public async Task NotifyRevokedAsync(
        Contact contact,
        DiscoveredDevice device,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(device);

        try
        {
            VaultIdentity self = await identity.GetOrCreateAsync(cancellationToken).ConfigureAwait(false);

            using LanChannel channel = await LanChannel
                .ConnectAsync(device.Address, device.Port, cancellationToken)
                .ConfigureAwait(false);

            // Carries this vault's signing key so the other side can tell which
            // pairing is being ended. An unsigned notice can only ever be a hint, so
            // the receiving side treats it as one: see HandleRevokedAsync.
            await channel
                .SendAsync(LanMessageKind.Revoked, self.PublicKeys.SigningKey, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            LastError = ex.Message;
        }
    }

    private static byte[] NewEphemeral()
    {
        using var key = System.Security.Cryptography.ECDiffieHellman.Create(
            System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

        System.Security.Cryptography.ECParameters parameters =
            key.ExportParameters(includePrivateParameters: false);

        byte[] point = new byte[IdentityKeys.PublicKeySizeBytes];
        point[0] = 0x04;
        parameters.Q.X!.CopyTo(point, 1);
        parameters.Q.Y!.CopyTo(point, 33);

        return point;
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient accepted;

            try
            {
                if (listener is not { } active)
                {
                    return;
                }

                accepted = await active.AcceptTcpClientAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return;
            }

            // Each connection runs on its own so one slow or hostile peer cannot stop
            // the listener answering anyone else.
            _ = Task.Run(() => HandleConnectionAsync(accepted, token), CancellationToken.None);
        }
    }

    private async Task HandleConnectionAsync(TcpClient accepted, CancellationToken token)
    {
        LanChannel channel = LanChannel.Adopt(accepted);
        bool handedOver = false;

        try
        {
            (LanMessageKind kind, byte[] body) = await channel
                .ReceiveAsync(LanChannel.TransferTimeout, token)
                .ConfigureAwait(false);

            switch (kind)
            {
                case LanMessageKind.PairingHello:
                    handedOver = await HandleHelloAsync(channel, body, token).ConfigureAwait(false);
                    break;

                case LanMessageKind.Transfer:
                    await HandleTransferAsync(body, token).ConfigureAwait(false);
                    break;

                case LanMessageKind.Revoked:
                    await HandleRevokedAsync(body, token).ConfigureAwait(false);
                    break;

                default:
                    // Anything else at this point is a peer that does not know the
                    // protocol, or is probing. Drop it without answering.
                    break;
            }
        }
        catch (Exception ex) when (ex is VaultIntegrityException or IOException
            or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            LastError = ex.Message;
        }
        finally
        {
            // A pairing session owns the channel from here on; anything else is done.
            if (!handedOver)
            {
                channel.Dispose();
            }
        }
    }

    /// <summary>Answers a pairing offer and hands the session to the view.</summary>
    private async Task<bool> HandleHelloAsync(
        LanChannel channel,
        byte[] body,
        CancellationToken token)
    {
        PairingGreeting peer = PairingGreeting.Deserialize(body);

        VaultIdentity self = await identity.GetOrCreateAsync(token).ConfigureAwait(false);
        byte[] ephemeral = NewEphemeral();

        var answer = new PairingGreeting
        {
            DeviceName = deviceName,
            Identity = self.PublicKeys,
            Ephemeral = ephemeral,
        };

        await channel
            .SendAsync(LanMessageKind.PairingAck, answer.Serialize(), token)
            .ConfigureAwait(false);

        var session = new LanPairingSession(
            channel,
            contacts,
            peer,
            PairingCode.Derive(self.PublicKeys, ephemeral, peer.Identity, peer.Ephemeral),
            isInitiator: false,
            clock);

        if (PairingRequested is null)
        {
            // Nothing is listening, so nobody can confirm. Say no rather than leave
            // the other device waiting for three minutes.
            await session.RejectAsync(token).ConfigureAwait(false);
            session.Dispose();
            return false;
        }

        PairingRequested.Invoke(this, session);
        return true;
    }

    private async Task HandleTransferAsync(byte[] bundle, CancellationToken token)
    {
        ShareFileContents contents = ShareFileFormat.Read(bundle);
        Contact? sender = await FindContactAsync(contents.Message.Sender.SigningKey, token)
            .ConfigureAwait(false);

        // Unlike a file, which a person chooses to open and can inspect first, a
        // network transfer arrives unasked. Only a device that was actually paired
        // gets to put entries into this vault.
        if (sender is null || !sender.IsVerified)
        {
            LastError = "A transfer arrived from a device that is not paired.";
            return;
        }

        int imported = await share.OpenBundleAsync(bundle, token).ConfigureAwait(false);

        TransferReceived?.Invoke(this, new LanTransferEventArgs
        {
            Sender = sender,
            EntryCount = imported,
        });
    }

    /// <summary>
    /// A peer says the pairing is off. Acted on only for a device that really is
    /// paired; even then it only drops this side's pairing, which is the same thing
    /// the user could do by hand, so a forged notice costs a re-pairing and nothing more.
    /// </summary>
    private async Task HandleRevokedAsync(byte[] signingKey, CancellationToken token)
    {
        Contact? peer = await FindContactAsync(signingKey, token).ConfigureAwait(false);

        if (peer is null || !peer.IsPairedDevice)
        {
            return;
        }

        await contacts.DeleteAsync(peer.Id, token).ConfigureAwait(false);
        PairingRevoked?.Invoke(this, new LanRevocationEventArgs { Peer = peer });
    }

    private async Task<Contact?> FindContactAsync(byte[] signingKey, CancellationToken token)
    {
        IReadOnlyList<Contact> all = await contacts.GetAllAsync(token).ConfigureAwait(false);

        return all.FirstOrDefault(
            contact => contact.PublicKeys.SigningKey.AsSpan().SequenceEqual(signingKey));
    }
}
