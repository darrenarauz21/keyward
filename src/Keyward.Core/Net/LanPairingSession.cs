using Keyward.Core.Abstractions;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;

namespace Keyward.Core.Net;

/// <summary>Why a pairing attempt ended.</summary>
public enum PairingOutcome
{
    /// <summary>Both people confirmed the digits. The devices are paired.</summary>
    Paired,

    /// <summary>The other side said no.</summary>
    RejectedByPeer,

    /// <summary>The digits typed here did not match the ones derived from the exchange.</summary>
    CodeMismatch,

    /// <summary>Nobody answered in time, or the connection dropped.</summary>
    Abandoned,
}

/// <summary>
/// One pairing attempt in progress, from the moment the two devices have exchanged
/// keys to the moment both people have confirmed the digits.
///
/// The session deliberately cannot complete on its own. Receiving the peer's
/// confirmation is not enough: this side's user has to confirm too. If only the
/// typing side checked, someone in the middle could forge the "all good" message
/// towards the other end, and that end would pair with the attacker believing it had
/// paired with a colleague.
/// </summary>
public sealed class LanPairingSession : IDisposable
{
    private readonly LanChannel channel;
    private readonly IContactService contacts;
    private readonly PairingGreeting peer;
    private readonly IClock clock;

    private bool disposed;

    internal LanPairingSession(
        LanChannel channel,
        IContactService contacts,
        PairingGreeting peer,
        string code,
        bool isInitiator,
        IClock clock)
    {
        this.channel = channel;
        this.contacts = contacts;
        this.peer = peer;
        this.clock = clock;

        Code = code;
        IsInitiator = isInitiator;
    }

    /// <summary>The machine's own name, as it announced itself.</summary>
    public string DeviceName => peer.DeviceName;

    /// <summary>The digits both screens must show. Derived, never transmitted.</summary>
    public string Code { get; }

    /// <summary>Formatted in two groups, which is how people read them out.</summary>
    public string DisplayCode => PairingCode.ForDisplay(Code);

    /// <summary>True on the side that started the pairing.</summary>
    public bool IsInitiator { get; }

    /// <summary>
    /// Checks digits the user typed against the ones derived here. Used on the side
    /// that is entering the code rather than reading it out.
    /// </summary>
    public bool IsTypedCodeCorrect(string? typed) => PairingCode.Matches(Code, typed);

    /// <summary>
    /// Confirms from this side and waits for the other. Saves the peer as a verified
    /// contact only when both confirmations are in.
    /// </summary>
    public async Task<PairingOutcome> ConfirmAsync(
        string contactName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contactName);

        try
        {
            await channel.SendAsync(LanMessageKind.PairingConfirmed, default, cancellationToken)
                .ConfigureAwait(false);

            (LanMessageKind kind, _) = await channel
                .ReceiveAsync(LanChannel.PairingTimeout, cancellationToken)
                .ConfigureAwait(false);

            if (kind == LanMessageKind.PairingRejected)
            {
                return PairingOutcome.RejectedByPeer;
            }

            if (kind != LanMessageKind.PairingConfirmed)
            {
                return PairingOutcome.Abandoned;
            }

            Contact contact = await contacts
                .AddAsync(contactName, peer.Identity, cancellationToken)
                .ConfigureAwait(false);

            // Comparing the digits is the verification. Making the user repeat it on
            // the contacts screen afterwards would teach them the step is decorative.
            await contacts.MarkVerifiedAsync(contact.Id, cancellationToken).ConfigureAwait(false);
            await contacts
                .SetDeviceAsync(contact.Id, peer.DeviceName, clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);

            return PairingOutcome.Paired;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or VaultIntegrityException)
        {
            return PairingOutcome.Abandoned;
        }
    }

    /// <summary>Tells the other side this is off, so it stops waiting.</summary>
    public async Task RejectAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await channel.SendAsync(LanMessageKind.PairingRejected, default, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The other side is already gone, which is the outcome we wanted anyway.
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        channel.Dispose();
    }
}
