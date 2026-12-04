using Keyward.Core.Net;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// The beacon format and the list it feeds. Both read data from any machine on the
/// network, so both have to survive nonsense without throwing or over-allocating.
/// </summary>
public sealed class LanDiscoveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 12, 12, 0, 0, TimeSpan.Zero);

    private static LanAnnouncement Announcement(string name = "OFICINA-PC", string fingerprint = "11111 22222") =>
        new() { DeviceName = name, Port = 47661, Fingerprint = fingerprint };

    // ---------------------------------------------------------------- wire format

    [Fact]
    public void Beacon_RoundTrips()
    {
        LanAnnouncement? read = LanBeacon.TryRead(LanBeacon.Write(Announcement()));

        Assert.NotNull(read);
        Assert.Equal("OFICINA-PC", read!.DeviceName);
        Assert.Equal(47661, read.Port);
        Assert.Equal("11111 22222", read.Fingerprint);
    }

    [Fact]
    public void Beacon_IsSmallEnoughForOneDatagram()
    {
        byte[] packet = LanBeacon.Write(Announcement(new string('N', 200)));

        // Fragmented discovery packets are a source of silent unreliability.
        Assert.True(packet.Length < 512, $"beacon was {packet.Length} bytes");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a beacon at all")]
    [InlineData("KWLAN001")]
    [InlineData("KWLAN001{ broken json")]
    [InlineData("KWLAN999{}")]
    public void Beacon_RejectsRubbishWithoutThrowing(string payload) =>
        Assert.Null(LanBeacon.TryRead(System.Text.Encoding.UTF8.GetBytes(payload)));

    [Fact]
    public void Beacon_RejectsAnOversizedPacket()
    {
        byte[] huge = new byte[4096];
        "KWLAN001"u8.CopyTo(huge);

        Assert.Null(LanBeacon.TryRead(huge));
    }

    [Fact]
    public void Beacon_RejectsAnImpossiblePort()
    {
        byte[] packet = System.Text.Encoding.UTF8.GetBytes(
            """KWLAN001{"deviceName":"x","port":0,"fingerprint":"abc"}""");

        Assert.Null(LanBeacon.TryRead(packet));
    }

    [Fact]
    public void Beacon_ClampsAnAbsurdDeviceName()
    {
        // The name comes from another machine, so it is a length to defend against.
        LanAnnouncement? read = LanBeacon.TryRead(LanBeacon.Write(Announcement(new string('N', 500))));

        Assert.NotNull(read);
        Assert.Equal(64, read!.DeviceName.Length);
    }

    // ------------------------------------------------------------------- the list

    [Fact]
    public void Registry_ListsADeviceItHasHeardFrom()
    {
        var registry = new LanDeviceRegistry();

        Assert.True(registry.Record(Announcement(), "192.168.1.10", Now));

        DiscoveredDevice device = Assert.Single(registry.Snapshot("mine"));
        Assert.Equal("OFICINA-PC", device.DeviceName);
        Assert.Equal("192.168.1.10", device.Address);
    }

    [Fact]
    public void Registry_DoesNotReportAChangeForARepeatedBeacon()
    {
        var registry = new LanDeviceRegistry();
        registry.Record(Announcement(), "192.168.1.10", Now);

        // Beacons arrive every few seconds; a redraw on each one would flicker.
        Assert.False(registry.Record(Announcement(), "192.168.1.10", Now.AddSeconds(3)));
    }

    [Fact]
    public void Registry_ReportsAChangeWhenTheDeviceRenamesItself()
    {
        var registry = new LanDeviceRegistry();
        registry.Record(Announcement(), "192.168.1.10", Now);

        Assert.True(registry.Record(Announcement("PORTATIL"), "192.168.1.10", Now.AddSeconds(3)));
    }

    [Fact]
    public void Registry_KeepsOneRowPerDeviceAcrossBeacons()
    {
        var registry = new LanDeviceRegistry();

        registry.Record(Announcement(), "192.168.1.10", Now);
        registry.Record(Announcement("PORTATIL"), "192.168.1.10", Now.AddSeconds(3));

        Assert.Single(registry.Snapshot("mine"));
    }

    [Fact]
    public void Registry_DropsADeviceThatStoppedAnnouncing()
    {
        var registry = new LanDeviceRegistry();
        registry.Record(Announcement(), "192.168.1.10", Now);

        Assert.False(registry.Prune(Now.AddSeconds(5)));
        Assert.True(registry.Prune(Now.Add(LanBeacon.DeviceTimeout).AddSeconds(1)));
        Assert.Empty(registry.Snapshot("mine"));
    }

    [Fact]
    public void Registry_HidesThisMachineFromItsOwnList()
    {
        var registry = new LanDeviceRegistry();

        registry.Record(Announcement(fingerprint: "mine"), "192.168.1.10", Now);
        registry.Record(Announcement(fingerprint: "theirs"), "192.168.1.11", Now);

        // Multicast comes back to the sender; offering to pair with yourself is noise.
        DiscoveredDevice only = Assert.Single(registry.Snapshot("mine"));
        Assert.Equal("192.168.1.11", only.Address);
    }

    [Fact]
    public void Registry_ListsTwoInstancesOnOneMachineSeparately()
    {
        var registry = new LanDeviceRegistry();

        registry.Record(
            new LanAnnouncement { DeviceName = "PC", Port = 47661, Fingerprint = "a" },
            "192.168.1.10",
            Now);

        registry.Record(
            new LanAnnouncement { DeviceName = "PC", Port = 47662, Fingerprint = "b" },
            "192.168.1.10",
            Now);

        Assert.Equal(2, registry.Snapshot("mine").Count);
    }
}
