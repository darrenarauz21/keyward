using Keyward.Core.Abstractions;
using Keyward.Core.Configuration;
using Keyward.Core.Cryptography;
using Keyward.Core.Data;
using Keyward.Core.Exceptions;
using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

/// <summary>
/// Two real vaults, two real SQLite files, a real .klshare on disk. Level 0 sharing
/// only means anything end to end: the primitives can be perfect while the wiring
/// hands the file to the wrong key.
/// </summary>
public sealed class ShareServiceTests : IAsyncLifetime, IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"keyward-share-{Guid.NewGuid():N}");

    private Vault alice = null!;
    private Vault bob = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(root);

        alice = await Vault.CreateAsync(Path.Combine(root, "alice"));
        bob = await Vault.CreateAsync(Path.Combine(root, "bob"));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private string SharePath => Path.Combine(root, "handover.klshare");

    // -------------------------------------------------------------------- identity

    [Fact]
    public async Task Identity_IsCreatedOnceAndThenReused()
    {
        VaultIdentity first = await alice.Identity.GetOrCreateAsync();
        VaultIdentity second = await alice.Identity.GetOrCreateAsync();

        Assert.Equal(first.PublicKeys.SigningKey, second.PublicKeys.SigningKey);
        Assert.True(await alice.Identity.ExistsAsync());
    }

    [Fact]
    public async Task Identity_DiffersBetweenVaults()
    {
        VaultIdentity a = await alice.Identity.GetOrCreateAsync();
        VaultIdentity b = await bob.Identity.GetOrCreateAsync();

        Assert.NotEqual(a.PublicKeys.SigningKey, b.PublicKeys.SigningKey);
    }

    [Fact]
    public async Task RotatingIdentity_DropsEveryContactBackToUnverified()
    {
        Contact contact = await IntroduceAsync(alice, bob, "Bob");
        await alice.Contacts.MarkVerifiedAsync(contact.Id);

        Assert.True((await alice.Contacts.GetAsync(contact.Id))!.IsVerified);

        await alice.Identity.RotateAsync();

        // A rotation nobody notices is exactly what an attacker swapping keys wants.
        Assert.False((await alice.Contacts.GetAsync(contact.Id))!.IsVerified);
    }

    [Fact]
    public async Task Contact_StartsUnverified()
    {
        Contact contact = await IntroduceAsync(alice, bob, "Bob");

        Assert.False(contact.IsVerified);
    }

    [Fact]
    public async Task PairFingerprint_MatchesOnBothSides()
    {
        Contact aliceSeesBob = await IntroduceAsync(alice, bob, "Bob");
        Contact bobSeesAlice = await IntroduceAsync(bob, alice, "Alice");

        Assert.Equal(
            await alice.Identity.GetPairFingerprintAsync(aliceSeesBob),
            await bob.Identity.GetPairFingerprintAsync(bobSeesAlice));
    }

    // ------------------------------------------------------------------- round trip

    [Fact]
    public async Task Export_ThenImport_MovesTheSecretWithNoPassphrase()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");
        await IntroduceAsync(bob, alice, "Alice");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        Assert.Equal(1, await bob.Share.ImportAsync(SharePath));

        CredentialEntry arrived = Assert.Single(await bob.Credentials.GetAllAsync());
        Assert.Equal("Router", arrived.Secret.Title);
        Assert.Equal("hunter2", arrived.Secret.Password);
    }

    [Fact]
    public async Task Import_RejectsAFileSealedToSomeoneElse()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        // A third vault holding the file learns nothing from it.
        Vault malory = await Vault.CreateAsync(Path.Combine(root, "malory"));
        await Assert.ThrowsAnyAsync<Exception>(() => malory.Share.ImportAsync(SharePath));
    }

    [Fact]
    public async Task Inspect_SaysWhoSentItBeforeAnythingIsImported()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");
        await IntroduceAsync(bob, alice, "Alice");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        ShareFilePreview preview = await bob.Share.InspectAsync(SharePath);

        Assert.True(preview.IsForThisVault);
        Assert.Equal("Alice", preview.KnownSender?.Name);
        Assert.Equal(1, preview.EntryCount);

        // Inspecting must not be a back door around confirming the sender.
        Assert.Empty(await bob.Credentials.GetAllAsync());
    }

    [Fact]
    public async Task Inspect_FlagsAFileThatIsNotForThisVault()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        Vault malory = await Vault.CreateAsync(Path.Combine(root, "malory2"));
        ShareFilePreview preview = await malory.Share.InspectAsync(SharePath);

        Assert.False(preview.IsForThisVault);
        Assert.Null(preview.KnownSender);
    }

    [Fact]
    public async Task Inspect_ReportsAStrangerAsUnknown()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        // Bob never added Alice, so the file opens but names nobody.
        ShareFilePreview preview = await bob.Share.InspectAsync(SharePath);

        Assert.True(preview.IsForThisVault);
        Assert.Null(preview.KnownSender);
    }

    [Fact]
    public async Task Import_RejectsATamperedFile()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        byte[] file = await File.ReadAllBytesAsync(SharePath);
        file[^20] ^= 0xFF;
        await File.WriteAllBytesAsync(SharePath, file);

        await Assert.ThrowsAnyAsync<Exception>(() => bob.Share.ImportAsync(SharePath));
    }

    [Fact]
    public async Task Import_RejectsAFileThatIsNotAShare()
    {
        await File.WriteAllTextAsync(SharePath, "not a share file at all");

        await Assert.ThrowsAsync<VaultIntegrityException>(() => bob.Share.ImportAsync(SharePath));
    }

    // ------------------------------------------------------------------ provenance

    [Fact]
    public async Task Sending_RecordsWhoGotWhatAndWhen()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);

        SharedCredential record = Assert.Single(await alice.Share.GetHistoryAsync());

        Assert.Equal(ShareDirection.Sent, record.Direction);
        Assert.Equal("Bob", record.Contact?.Name);
        Assert.Equal(secret.Id, record.Entry.Id);
    }

    [Fact]
    public async Task SharedWith_IsTheRotationListForSomeoneLeaving()
    {
        CredentialEntry router = await alice.AddEntryAsync("Router", "hunter2");
        CredentialEntry mail = await alice.AddEntryAsync("Mail", "correct-horse");
        await alice.AddEntryAsync("Never shared", "secret");

        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");
        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [router.Id, mail.Id]);

        IReadOnlyList<SharedCredential> toRotate = await alice.Share.GetSharedWithAsync(bobAsContact.Id);

        Assert.Equal(2, toRotate.Count);
        Assert.DoesNotContain(toRotate, s => s.Entry.Secret.Title == "Never shared");
    }

    [Fact]
    public async Task DeletingAContact_KeepsWhatTheyWereSent()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);
        await alice.Contacts.DeleteAsync(bobAsContact.Id);

        // Losing the record of what a departed colleague holds would defeat the point.
        SharedCredential record = Assert.Single(await alice.Share.GetHistoryAsync());

        Assert.Null(record.Contact);
        Assert.Equal(secret.Id, record.Entry.Id);
    }

    [Fact]
    public async Task Receiving_RecordsProvenanceWhenTheSenderIsKnown()
    {
        CredentialEntry secret = await alice.AddEntryAsync("Router", "hunter2");
        Contact bobAsContact = await IntroduceAsync(alice, bob, "Bob");
        await IntroduceAsync(bob, alice, "Alice");

        await alice.Share.ExportAsync(SharePath, bobAsContact.Id, [secret.Id]);
        await bob.Share.ImportAsync(SharePath);

        SharedCredential record = Assert.Single(await bob.Share.GetHistoryAsync());

        Assert.Equal(ShareDirection.Received, record.Direction);
        Assert.Equal("Alice", record.Contact?.Name);
    }


    // ------------------------------------------------------------- identity cards

    [Fact]
    public async Task IdentityCard_RoundTripsThePublicKeys()
    {
        string cardPath = Path.Combine(root, "alice.klid");
        await alice.Identity.ExportCardAsync(cardPath, "Alice");

        IdentityCard card = await bob.Identity.ReadCardAsync(cardPath);
        VaultIdentity aliceIdentity = await alice.Identity.GetOrCreateAsync();

        Assert.Equal("Alice", card.Label);
        Assert.Equal(aliceIdentity.PublicKeys.SigningKey, card.PublicKeys.SigningKey);
        Assert.Equal(aliceIdentity.PublicKeys.AgreementKey, card.PublicKeys.AgreementKey);
    }

    [Fact]
    public async Task IdentityCard_CarriesTheFingerprintBothSidesWillCompare()
    {
        string alicePath = Path.Combine(root, "alice.klid");
        string bobPath = Path.Combine(root, "bob.klid");

        await alice.Identity.ExportCardAsync(alicePath, "Alice");
        await bob.Identity.ExportCardAsync(bobPath, "Bob");

        IdentityCard bobReadsAlice = await bob.Identity.ReadCardAsync(alicePath);
        IdentityCard aliceReadsBob = await alice.Identity.ReadCardAsync(bobPath);

        // Both people are told the same digits, which is what makes reading them
        // aloud to each other a meaningful check.
        Assert.Equal(bobReadsAlice.Fingerprint, aliceReadsBob.Fingerprint);
    }

    [Fact]
    public async Task IdentityCard_CarriesNoPrivateKeyMaterial()
    {
        string cardPath = Path.Combine(root, "alice.klid");
        await alice.Identity.ExportCardAsync(cardPath, "Alice");

        string contents = await File.ReadAllTextAsync(cardPath);

        // The card is meant to be handed out freely, so it must be public-only.
        Assert.DoesNotContain("seed", contents, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private", contents, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReadCard_RejectsAFileThatIsNotACard()
    {
        string cardPath = Path.Combine(root, "junk.klid");
        await File.WriteAllTextAsync(cardPath, "definitely not a card");

        await Assert.ThrowsAsync<VaultIntegrityException>(() => bob.Identity.ReadCardAsync(cardPath));
    }

    [Fact]
    public async Task ReadCard_RejectsAKeyThatIsNotOnTheCurve()
    {
        string cardPath = Path.Combine(root, "alice.klid");
        await alice.Identity.ExportCardAsync(cardPath, "Alice");

        // Flip a coordinate byte so the point stops satisfying the curve equation.
        string json = await File.ReadAllTextAsync(cardPath);
        IdentityCard card = await bob.Identity.ReadCardAsync(cardPath);

        byte[] broken = (byte[])card.PublicKeys.AgreementKey.Clone();
        broken[40] ^= 0xFF;

        string corrupted = json.Replace(
            System.Convert.ToBase64String(card.PublicKeys.AgreementKey),
            System.Convert.ToBase64String(broken),
            StringComparison.Ordinal);

        await File.WriteAllTextAsync(cardPath, corrupted);

        await Assert.ThrowsAsync<VaultIntegrityException>(() => bob.Identity.ReadCardAsync(cardPath));
    }
    // ---------------------------------------------------------------------- helpers

    /// <summary>Adds <paramref name="other"/> to <paramref name="owner"/>'s contacts.</summary>
    private static async Task<Contact> IntroduceAsync(Vault owner, Vault other, string name)
    {
        VaultIdentity identity = await other.Identity.GetOrCreateAsync();
        return await owner.Contacts.AddAsync(name, identity.PublicKeys);
    }

    /// <summary>One unlocked vault, wired the way the application wires it.</summary>
    private sealed class Vault
    {
        private Vault(
            ICredentialService credentials,
            IContactService contacts,
            IdentityService identity,
            IShareService share)
        {
            Credentials = credentials;
            Contacts = contacts;
            Identity = identity;
            Share = share;
        }

        internal ICredentialService Credentials { get; }

        internal IContactService Contacts { get; }

        internal IdentityService Identity { get; }

        internal IShareService Share { get; }

        internal static async Task<Vault> CreateAsync(string root)
        {
            Directory.CreateDirectory(root);

            var factory = new SqliteConnectionFactory(new VaultPaths(root));
            await new DatabaseInitializer(factory).EnsureCreatedAsync();

            var protector = new AesGcmPayloadProtector();
            var session = new FakeVaultSession(SecureRandom.GetBytes(CryptoConstants.KeySizeBytes));
            var clock = new FixedClock(new DateTimeOffset(2026, 9, 12, 12, 0, 0, TimeSpan.Zero));

            var credentialRepo = new CredentialRepository(factory);
            var contactRepo = new ContactRepository(factory);
            var identityRepo = new IdentityRepository(factory);
            var eventRepo = new ShareEventRepository(factory);

            var credentials = new CredentialService(credentialRepo, protector, session, clock);
            var contacts = new ContactService(contactRepo, protector, session, clock);
            var identity = new IdentityService(identityRepo, contactRepo, protector, session, clock);
            var share = new ShareService(credentials, contacts, identity, eventRepo, clock);

            return new Vault(credentials, contacts, identity, share);
        }

        internal Task<CredentialEntry> AddEntryAsync(string title, string password) =>
            Credentials.CreateAsync(
                new CredentialSecret { Title = title, Password = password },
                folderId: null);
    }
}
