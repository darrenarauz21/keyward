using System.Text;
using System.Text.Json;
using Keyward.Core.Models;
using Keyward.Core.Services;

namespace Keyward.Core.Net;

/// <summary>
/// What one Keyward instance shouts onto the local network so the others can list it.
///
/// Deliberately thin: a display name, the port to call back on, and a fingerprint.
/// No public keys, because they are bulky and the real ones arrive over TCP anyway;
/// no vault contents, obviously. The fingerprint is only an identifier for matching a
/// beacon to a device already paired — it proves nothing on its own, since anyone can
/// copy it into their own beacon. Proof happens in the handshake.
/// </summary>
public sealed class LanAnnouncement
{
    /// <summary>The machine's own name, shown as the subtitle under the chosen name.</summary>
    public required string DeviceName { get; init; }

    /// <summary>TCP port this instance is listening on for pairing and transfers.</summary>
    public required int Port { get; init; }

    /// <summary>Identity fingerprint, for recognising a device that is already paired.</summary>
    public required string Fingerprint { get; init; }
}

/// <summary>
/// Encoding for the discovery packet.
///
/// A plain UDP multicast beacon rather than mDNS: the goal is "which machines on this
/// network run Keyward", not a general service directory, and a DNS-SD responder is a
/// large amount of protocol for an answer this small. Separating the encoding from the
/// sockets also means the wire format can be tested without a network.
/// </summary>
internal static class LanBeacon
{
    /// <summary>Administratively scoped multicast: routers keep it on the local network.</summary>
    internal const string MulticastAddress = "239.255.77.66";

    internal const int MulticastPort = 47660;

    /// <summary>How often an instance announces itself.</summary>
    internal static TimeSpan AnnounceInterval => TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long a device stays listed after its last beacon. Generous enough to ride
    /// out a dropped packet, short enough that a machine that left the network stops
    /// being offered as something to connect to.
    /// </summary>
    internal static TimeSpan DeviceTimeout => TimeSpan.FromSeconds(12);

    private static ReadOnlySpan<byte> Magic => "KWLAN001"u8;

    /// <summary>Caps the packet so a malformed or hostile beacon cannot be used to allocate.</summary>
    private const int MaximumPacketSize = 512;

    internal static byte[] Write(LanAnnouncement announcement)
    {
        ArgumentNullException.ThrowIfNull(announcement);

        byte[] body = JsonSerializer.SerializeToUtf8Bytes(
            new LanAnnouncementDocument
            {
                DeviceName = Truncate(announcement.DeviceName, 64),
                Port = announcement.Port,
                Fingerprint = announcement.Fingerprint,
            },
            VaultJsonContext.Default.LanAnnouncementDocument);

        byte[] packet = new byte[Magic.Length + body.Length];
        Magic.CopyTo(packet);
        body.CopyTo(packet, Magic.Length);

        return packet;
    }

    /// <summary>
    /// Parses a beacon. Returns null for anything that is not one, because this reads
    /// unsolicited packets from any machine on the network and a malformed one is an
    /// ordinary event, not an error worth throwing over.
    /// </summary>
    internal static LanAnnouncement? TryRead(ReadOnlySpan<byte> packet)
    {
        if (packet.Length <= Magic.Length
            || packet.Length > MaximumPacketSize
            || !packet[..Magic.Length].SequenceEqual(Magic))
        {
            return null;
        }

        try
        {
            LanAnnouncementDocument? document = JsonSerializer.Deserialize(
                packet[Magic.Length..],
                VaultJsonContext.Default.LanAnnouncementDocument);

            if (document is null
                || document.Port is <= 0 or > 65535
                || string.IsNullOrWhiteSpace(document.Fingerprint))
            {
                return null;
            }

            return new LanAnnouncement
            {
                // Both fields come from another machine, so neither is trusted as a
                // length or as a label: they are clamped here and shown as text only.
                DeviceName = Truncate(document.DeviceName, 64),
                Port = document.Port,
                Fingerprint = Truncate(document.Fingerprint, 128),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Truncate(string? value, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= maximum ? trimmed : trimmed[..maximum];
    }
}
