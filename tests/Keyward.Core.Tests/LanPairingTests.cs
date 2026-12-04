using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Keyward.Core.Cryptography;
using Keyward.Core.Data;
using Keyward.Core.Models;
using Keyward.Core.Net;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// Two instances pairing and transferring over a real TCP connection on loopback.
///
/// The handshake is the part that cannot be reasoned about on paper: it involves two
/// machines, two users, and a message ordering that has to hold when one side walks
/// away. These run it for real.
/// </summary>
public sealed class LanPairingTests : IAsyncLifetime, IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"keyward-lan-{Guid.NewGuid():N}");

    private Node alice = null!;
    private Node bob = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(root);

        alice = await Node.CreateAsync(Path.Combine(root, "alice"), "PC-ALICIA");
        bob = await Node.CreateAsync(Path.Combine(root, "bob"), "PC-BENITO");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        alice?.Dispose();
        bob?.Dispose();

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static DiscoveredDevice Endpoint(Node node) => new()
    {
        DeviceName = node.DeviceName,
        Address = "127.0.0.1",
        Port = node.Port,
        Fingerprint = "unused-in-these-tests",
        LastSeen = DateTimeOffset.UtcNow,
    };

    [Fact]
    public async Task BothDevices_SeeTheSameDigits()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        // Neither side transmits the code; both derive it. Agreeing is the proof that
        // nothing sat in between.
        Assert.Equal(fromAlice.Code, atBob.Code);
        Assert.Equal(8, fromAlice.Code.Length);
    }

    [Fact]
    public async Task TheInitiatorKnowsItStartedThePairing()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Assert.True(fromAlice.IsInitiator);
        Assert.False(atBob.IsInitiator);
    }

    [Fact]
    public async Task EachSideSeesTheOthersMachineName()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Assert.Equal("PC-BENITO", fromAlice.DeviceName);
        Assert.Equal("PC-ALICIA", atBob.DeviceName);
    }

    [Fact]
    public async Task TypingTheCorrectDigits_IsAccepted()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Assert.True(fromAlice.IsTypedCodeCorrect(atBob.DisplayCode));
        Assert.False(fromAlice.IsTypedCodeCorrect("00000000"));
    }

    [Fact]
    public async Task WhenBothConfirm_EachSavesTheOtherAsAVerifiedPairedDevice()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Task<PairingOutcome> aliceSide = fromAlice.ConfirmAsync("Benito");
        Task<PairingOutcome> bobSide = atBob.ConfirmAsync("Alicia");

        Assert.Equal(PairingOutcome.Paired, await aliceSide);
        Assert.Equal(PairingOutcome.Paired, await bobSide);

        Contact benito = Assert.Single(await alice.Contacts.GetAllAsync());
        Assert.Equal("Benito", benito.Name);
        Assert.True(benito.IsVerified);
        Assert.True(benito.IsPairedDevice);

        // The machine name rides along as the subtitle under the chosen name.
        Assert.Equal("PC-BENITO", benito.DeviceName);
    }

    [Fact]
    public async Task WhenOneSideRejects_TheOtherIsToldAndNothingIsSaved()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Task<PairingOutcome> aliceSide = fromAlice.ConfirmAsync("Benito");
        await atBob.RejectAsync();

        Assert.Equal(PairingOutcome.RejectedByPeer, await aliceSide);
        Assert.Empty(await alice.Contacts.GetAllAsync());
        Assert.Empty(await bob.Contacts.GetAllAsync());
    }

    [Fact]
    public async Task AConfirmationFromThePeerAlone_DoesNotPairThisSide()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        // Alice confirms; Bob never does. Bob must not end up paired just because a
        // confirmation arrived, or someone in the middle could forge one.
        _ = fromAlice.ConfirmAsync("Benito");
        await Task.Delay(200);

        Assert.Empty(await bob.Contacts.GetAllAsync());
    }

    // ------------------------------------------------------------------- transfers

    [Fact]
    public async Task APairedDevice_CanHandOverAnEntry()
    {
        await PairAsync();

        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact benito = Assert.Single(await alice.Contacts.GetAllAsync());

        var arrived = new TaskCompletionSource<LanTransferEventArgs>();
        bob.Peers.TransferReceived += (_, e) => arrived.TrySetResult(e);

        await alice.Peers.SendEntriesAsync(benito, Endpoint(bob), [secret.Id]);

        LanTransferEventArgs transfer = await WithTimeoutAsync(arrived.Task);

        Assert.Equal(1, transfer.EntryCount);
        Assert.Equal("Alicia", transfer.Sender.Name);

        CredentialEntry received = Assert.Single(await bob.Credentials.GetAllAsync());
        Assert.Equal("hunter2", received.Secret.Password);
    }

    [Fact]
    public async Task AnUnpairedDevice_CannotPushEntriesIn()
    {
        // Malory knows Bob's address and has him as a contact, but Bob never paired
        // with her. A transfer that arrives unasked from a stranger is refused.
        using Node malory = await Node.CreateAsync(Path.Combine(root, "malory"), "PC-MALORY");

        VaultIdentity bobIdentity = await bob.Identity.GetOrCreateAsync();
        Contact bobAsContact = await malory.Contacts.AddAsync("Benito", bobIdentity.PublicKeys);

        CredentialEntry poison = await malory.AddEntryAsync("Free money", "trust me");
        await malory.Peers.SendEntriesAsync(bobAsContact, Endpoint(bob), [poison.Id]);

        await Task.Delay(300);

        Assert.Empty(await bob.Credentials.GetAllAsync());
    }

    [Fact]
    public async Task Revoking_DropsThePairingOnBothSides()
    {
        await PairAsync();

        Contact benito = Assert.Single(await alice.Contacts.GetAllAsync());

        var revoked = new TaskCompletionSource<LanRevocationEventArgs>();
        bob.Peers.PairingRevoked += (_, e) => revoked.TrySetResult(e);

        await alice.Contacts.DeleteAsync(benito.Id);
        await alice.Peers.NotifyRevokedAsync(benito, Endpoint(bob));

        await WithTimeoutAsync(revoked.Task);

        Assert.Empty(await alice.Contacts.GetAllAsync());
        Assert.Empty(await bob.Contacts.GetAllAsync());
    }

    [Fact]
    public async Task AfterRevoking_TheOldPairingNoLongerAcceptsTransfers()
    {
        await PairAsync();

        Contact benito = Assert.Single(await alice.Contacts.GetAllAsync());
        Contact alicia = Assert.Single(await bob.Contacts.GetAllAsync());

        await bob.Contacts.DeleteAsync(alicia.Id);

        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        await alice.Peers.SendEntriesAsync(benito, Endpoint(bob), [secret.Id]);

        await Task.Delay(300);

        // Alice still thinks they are paired; Bob does not, and Bob is the one who decides.
        Assert.Empty(await bob.Credentials.GetAllAsync());
    }

    // ---------------------------------------------------------------------- helpers

    private async Task PairAsync()
    {
        using var incoming = new PairingInbox(bob);

        using LanPairingSession fromAlice = await alice.Peers.BeginPairingAsync(Endpoint(bob));
        using LanPairingSession atBob = await incoming.WaitAsync();

        Task<PairingOutcome> aliceSide = fromAlice.ConfirmAsync("Benito");
        Task<PairingOutcome> bobSide = atBob.ConfirmAsync("Alicia");

        Assert.Equal(PairingOutcome.Paired, await aliceSide);
        Assert.Equal(PairingOutcome.Paired, await bobSide);
    }

    private static async Task<T> WithTimeoutAsync<T>(Task<T> task)
    {
        Task finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.Same(task, finished);
        return await task;
    }

    /// <summary>Catches the incoming pairing the way the view would.</summary>
    private sealed class PairingInbox : IDisposable
    {
        private readonly Node node;
        private readonly TaskCompletionSource<LanPairingSession> arrived = new();

        internal PairingInbox(Node node)
        {
            this.node = node;
            node.Peers.PairingRequested += OnRequested;
        }

        internal async Task<LanPairingSession> WaitAsync()
        {
            Task finished = await Task.WhenAny(arrived.Task, Task.Delay(TimeSpan.FromSeconds(10)));
            Assert.Same(arrived.Task, finished);
            return await arrived.Task;
        }

        public void Dispose() => node.Peers.PairingRequested -= OnRequested;

        private void OnRequested(object? sender, LanPairingSession session) =>
            arrived.TrySetResult(session);
    }

    /// <summary>One unlocked vault with its network services listening.</summary>
    private sealed class Node : IDisposable
    {
        private Node(
            ICredentialService credentials,
            IContactService contacts,
            IdentityService identity,
            LanPeerService peers,
            string deviceName)
        {
            Credentials = credentials;
            Contacts = contacts;
            Identity = identity;
            Peers = peers;
            DeviceName = deviceName;
        }

        internal ICredentialService Credentials { get; }

        internal IContactService Contacts { get; }

        internal IdentityService Identity { get; }

        internal LanPeerService Peers { get; }

        internal string DeviceName { get; }

        internal int Port => Peers.Port;

        internal static async Task<Node> CreateAsync(string root, string deviceName)
        {
            Directory.CreateDirectory(root);

            var factory = new SqliteConnectionFactory(new VaultPaths(root));
            await new DatabaseInitializer(factory).EnsureCreatedAsync();

            var protector = new AesGcmPayloadProtector();
            var session = new FakeVaultSession(SecureRandom.GetBytes(CryptoConstants.KeySizeBytes));
            var clock = new FixedClock(new DateTimeOffset(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));

            var credentials = new CredentialService(new CredentialRepository(factory), protector, session, clock);
            var contactRepo = new ContactRepository(factory);
            var contacts = new ContactService(contactRepo, protector, session, clock);
            var identity = new IdentityService(new IdentityRepository(factory), contactRepo, protector, session, clock);
            var share = new ShareService(credentials, contacts, identity, new ShareEventRepository(factory), clock);

            var peers = new LanPeerService(identity, contacts, share, clock);
            int port = peers.Start(deviceName);

            Assert.True(port > 0, $"the listener did not start: {peers.LastError}");

            return new Node(credentials, contacts, identity, peers, deviceName);
        }

        internal Task<CredentialEntry> AddEntryAsync(string title, string password) =>
            Credentials.CreateAsync(
                new CredentialSecret { Title = title, Password = password },
                folderId: null);

        public void Dispose() => Peers.Dispose();
    }
}
