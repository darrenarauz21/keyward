using Keyward.Core.Models;

namespace Keyward.Core.Net;

/// <summary>A Keyward instance currently announcing itself on the network.</summary>
public sealed class DiscoveredDevice
{
    /// <summary>The machine's own name, shown under whatever the user called it.</summary>
    public required string DeviceName { get; init; }

    public required string Address { get; init; }

    public required int Port { get; init; }

    /// <summary>Identity fingerprint as claimed by the beacon. Only proven in the handshake.</summary>
    public required string Fingerprint { get; init; }

    public required DateTimeOffset LastSeen { get; init; }

    /// <summary>Stable key for one device, so a changed name does not create a second row.</summary>
    public string Key => $"{Address}:{Port}";
}

/// <summary>
/// The list of devices currently on the network, kept up to date from beacons.
///
/// Split out from the sockets on purpose: everything interesting here is about time
/// and identity, and neither needs a network to test.
/// </summary>
internal sealed class LanDeviceRegistry
{
    private readonly Dictionary<string, DiscoveredDevice> devices = new(StringComparer.Ordinal);

    /// <summary>Records a beacon. Returns true when the visible list actually changed.</summary>
    internal bool Record(LanAnnouncement announcement, string address, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(announcement);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        var device = new DiscoveredDevice
        {
            DeviceName = announcement.DeviceName,
            Address = address,
            Port = announcement.Port,
            Fingerprint = announcement.Fingerprint,
            LastSeen = now,
        };

        bool isNew = !devices.TryGetValue(device.Key, out DiscoveredDevice? existing);

        devices[device.Key] = device;

        // A repeat beacon from an unchanged device is the common case and must not
        // churn the list, or the UI flickers three times a second.
        return isNew
            || !string.Equals(existing!.DeviceName, device.DeviceName, StringComparison.Ordinal)
            || !string.Equals(existing.Fingerprint, device.Fingerprint, StringComparison.Ordinal);
    }

    /// <summary>Drops devices that have stopped announcing. Returns true when any went.</summary>
    internal bool Prune(DateTimeOffset now)
    {
        List<string> expired = [.. devices
            .Where(pair => now - pair.Value.LastSeen > LanBeacon.DeviceTimeout)
            .Select(pair => pair.Key)];

        foreach (string key in expired)
        {
            devices.Remove(key);
        }

        return expired.Count > 0;
    }

    /// <summary>
    /// The current list, with this machine's own beacon removed: multicast comes back
    /// to the sender, and offering to pair with yourself is noise.
    /// </summary>
    internal IReadOnlyList<DiscoveredDevice> Snapshot(string ownFingerprint) =>
        [.. devices.Values
            .Where(device => !string.Equals(device.Fingerprint, ownFingerprint, StringComparison.Ordinal))
            .OrderBy(device => device.DeviceName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(device => device.Address, StringComparer.Ordinal)];

    internal void Clear() => devices.Clear();
}
