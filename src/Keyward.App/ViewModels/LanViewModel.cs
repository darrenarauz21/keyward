using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Keyward.Core.Net;

namespace Keyward.App.ViewModels;

/// <summary>
/// Devices running Keyward on this network, and what can be done with them.
///
/// Discovery only runs while this screen is open. Announcing yourself is a small but
/// real disclosure — "this machine holds a password vault" — and there is no reason to
/// broadcast it while the user is somewhere else in the application.
/// </summary>
public sealed partial class LanViewModel : ObservableViewModel
{
    private readonly LanDiscoveryService discovery;
    private readonly LanPeerService peers;
    private readonly IIdentityService identityService;
    private readonly IContactService contactService;
    private readonly ICredentialService credentialService;
    private readonly ILocalizationService localization;
    private readonly IUiDispatcher dispatcher;

    private IReadOnlyList<Contact> contacts = [];

    public LanViewModel(
        LanDiscoveryService discovery,
        LanPeerService peers,
        IIdentityService identityService,
        IContactService contactService,
        ICredentialService credentialService,
        ILocalizationService localization,
        IUiDispatcher dispatcher)
    {
        this.discovery = discovery;
        this.peers = peers;
        this.identityService = identityService;
        this.contactService = contactService;
        this.credentialService = credentialService;
        this.localization = localization;
        this.dispatcher = dispatcher;
    }

    /// <summary>Raised when another device asks to pair, so the view can show the digits.</summary>
    public event EventHandler<LanPairingSession>? PairingRequested;

    public ObservableCollection<NetworkDeviceItem> Devices { get; } = [];

    [ObservableProperty]
    private NetworkDeviceItem? selectedDevice;

    [ObservableProperty]
    private string thisDeviceName = Environment.MachineName;

    /// <summary>Explains an empty list when the network, not the absence of peers, is the cause.</summary>
    [ObservableProperty]
    private string networkError = string.Empty;

    public bool HasDevices => Devices.Count > 0;

    public bool IsSearching => discovery.IsRunning && Devices.Count == 0 && NetworkError.Length == 0;

    public bool HasSelection => SelectedDevice is not null;

    public bool CanPair => SelectedDevice is { IsPaired: false };

    public bool CanShare => SelectedDevice is { IsPaired: true };

    /// <summary>Starts announcing and listening. Called when the view appears.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        VaultIdentity identity = await identityService.GetOrCreateAsync(cancellationToken);
        string fingerprint = await identityService.GetOwnFingerprintAsync(cancellationToken);

        int port = peers.Start(ThisDeviceName);

        if (port == 0)
        {
            NetworkError = peers.LastError ?? string.Empty;
            RaiseListProperties();
            return;
        }

        peers.PairingRequested += OnPairingRequested;
        peers.TransferReceived += OnTransferReceived;
        peers.PairingRevoked += OnPairingRevoked;

        discovery.DevicesChanged += OnDevicesChanged;
        discovery.Start(new LanAnnouncement
        {
            DeviceName = ThisDeviceName,
            Port = port,
            Fingerprint = fingerprint,
        });

        NetworkError = discovery.LastError ?? string.Empty;

        await RefreshAsync(cancellationToken);
    }

    /// <summary>Stops announcing. Called when the view goes away.</summary>
    public void Stop()
    {
        discovery.DevicesChanged -= OnDevicesChanged;
        peers.PairingRequested -= OnPairingRequested;
        peers.TransferReceived -= OnTransferReceived;
        peers.PairingRevoked -= OnPairingRevoked;

        discovery.Stop();
        peers.Stop();

        Devices.Clear();
        SelectedDevice = null;
        RaiseListProperties();
    }

    /// <summary>Rebuilds the list, marking which devices are already paired.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        contacts = await contactService.GetAllAsync(cancellationToken);

        Guid? previous = SelectedDevice?.Contact?.Id;
        string? previousKey = SelectedDevice?.Key;

        Devices.Clear();

        foreach (DiscoveredDevice device in discovery.Devices)
        {
            // A beacon carries a fingerprint, and a paired contact knows its own, so a
            // device that was paired is recognised even after it changed address.
            Contact? paired = contacts.FirstOrDefault(
                contact => string.Equals(contact.Fingerprint, device.Fingerprint, StringComparison.Ordinal));

            Devices.Add(new NetworkDeviceItem(device, paired, localization));
        }

        SelectedDevice = Devices.FirstOrDefault(item => item.Contact?.Id == previous)
            ?? Devices.FirstOrDefault(item => string.Equals(item.Key, previousKey, StringComparison.Ordinal));

        RaiseListProperties();
    }

    public Task<LanPairingSession> BeginPairingAsync(
        NetworkDeviceItem device,
        CancellationToken cancellationToken) =>
        peers.BeginPairingAsync(device.Device, cancellationToken);

    /// <summary>Entries this vault could hand over. The user picks from these; none go by default.</summary>
    public Task<IReadOnlyList<CredentialEntry>> GetSendableEntriesAsync(
        CancellationToken cancellationToken) =>
        credentialService.GetAllAsync(cancellationToken);

    public async Task SendAsync(
        NetworkDeviceItem device,
        IReadOnlyList<Guid> entryIds,
        CancellationToken cancellationToken)
    {
        if (device.Contact is not { } contact)
        {
            return;
        }

        IsBusy = true;

        try
        {
            await peers.SendEntriesAsync(contact, device.Device, entryIds, cancellationToken);
            StatusMessage = localization.GetString("Lan_Status_Sent", entryIds.Count, device.DisplayName);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Ends a pairing. The local side goes first so the pairing is gone even if the
    /// other machine is switched off; telling it is a courtesy, not a condition.
    /// </summary>
    public async Task RevokeAsync(NetworkDeviceItem device, CancellationToken cancellationToken)
    {
        if (device.Contact is not { } contact)
        {
            return;
        }

        await contactService.DeleteAsync(contact.Id, cancellationToken);
        await peers.NotifyRevokedAsync(contact, device.Device, cancellationToken);

        await RefreshAsync(cancellationToken);
        StatusMessage = localization.GetString("Lan_Status_Revoked", device.DisplayName);
    }

    public async Task CompletePairingAsync(string name, CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken);
        StatusMessage = localization.GetString("Lan_Status_Paired", name);
    }

    partial void OnSelectedDeviceChanged(NetworkDeviceItem? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanPair));
        OnPropertyChanged(nameof(CanShare));
    }

    partial void OnNetworkErrorChanged(string value) => OnPropertyChanged(nameof(IsSearching));

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        dispatcher.Post(() => _ = RefreshAsync(CancellationToken.None));

    private void OnPairingRequested(object? sender, LanPairingSession session) =>
        dispatcher.Post(() => PairingRequested?.Invoke(this, session));

    private void OnTransferReceived(object? sender, LanTransferEventArgs e) =>
        dispatcher.Post(() =>
            StatusMessage = localization.GetString("Lan_Status_Received", e.EntryCount, e.Sender.Name));

    private void OnPairingRevoked(object? sender, LanRevocationEventArgs e) =>
        dispatcher.Post(() =>
        {
            StatusMessage = localization.GetString("Lan_Status_RevokedByPeer", e.Peer.Name);
            _ = RefreshAsync(CancellationToken.None);
        });

    private void RaiseListProperties()
    {
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(IsSearching));
    }
}

/// <summary>One device on the network, as the list shows it.</summary>
public sealed class NetworkDeviceItem
{
    public NetworkDeviceItem(DiscoveredDevice device, Contact? contact, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(localization);

        Device = device;
        Contact = contact;

        Status = contact is null
            ? localization.GetString("Lan_Device_Unpaired")
            : localization.GetString("Lan_Device_Paired");
    }

    internal DiscoveredDevice Device { get; }

    /// <summary>The paired contact, or null when this device is not paired yet.</summary>
    public Contact? Contact { get; }

    public string Key => Device.Key;

    /// <summary>
    /// The name the user chose once paired, falling back to the machine's own name
    /// while it is still a stranger.
    /// </summary>
    public string DisplayName => Contact?.Name is { Length: > 0 } name ? name : Device.DeviceName;

    /// <summary>The machine's real name, always shown underneath.</summary>
    public string DeviceName => Device.DeviceName;

    public string Address => Device.Address;

    public bool IsPaired => Contact is not null;

    public string Status { get; }
}
