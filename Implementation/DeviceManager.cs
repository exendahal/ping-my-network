using MauiWifiManager;
using MauiWifiManager.Abstractions;
using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.Models;

namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Scans, identifies and remembers the devices on the current network.
    /// </summary>
    /// <remarks>
    /// Runs off the UI thread and raises <see cref="Changed"/> from any thread.
    /// </remarks>
    public sealed class DeviceManager
    {
        #region Variables

        /// <summary>
        /// Maximum concurrent details lookups.
        /// </summary>
        private const int DETAILS_CONCURRENCY = 3;

        /// <summary>
        /// Sweeps per scan. See <see cref="ScanCoreAsync"/>.
        /// </summary>
        private const int SWEEP_PASSES = 2;

        private readonly IWifiNetworkService _Wifi;
        private readonly NetworkMonitor _Monitor;
        private readonly DeviceStore _Store;
        private readonly object _Gate = new();
        private readonly SemaphoreSlim _LoadGate = new(1, 1);

        /// <summary>
        /// How long the mDNS pass listens for answers to each service type.
        /// </summary>
        private static readonly TimeSpan MDNS_LISTEN = TimeSpan.FromSeconds(3);

        /// <summary>
        /// How long an unknown device must be gone before its return is announced.
        /// </summary>
        private static readonly TimeSpan AWAY_TIME = TimeSpan.FromHours(1);

        /// <summary>
        /// Most remembered devices offered as "the same device on a new address".
        /// </summary>
        private const int MOVE_CANDIDATES = 3;

        /// <summary>
        /// Common mDNS service types used to read device names.
        /// </summary>
        private static readonly string[] MDNS_TYPES =
        [
            "_companion-link._tcp",
            "_device-info._tcp",
            "_apple-mobdev2._tcp",
            "_airplay._tcp",
            "_raop._tcp",
            "_googlecast._tcp",
            "_spotify-connect._tcp",
            "_hap._tcp",
            "_ipp._tcp",
            "_printer._tcp",
            "_smb._tcp",
            "_workstation._tcp",
            "_amzn-wplay._tcp",
        ];

        private List<NetworkRecord>? _Networks;
        private NetworkRecord? _Network;
        private string? _NetworkKey;
        private List<NetworkRecord> _Candidates = [];
        private CancellationTokenSource? _ScanCancel;
        private Task _ScanTask = Task.CompletedTask;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the manager.
        /// </summary>
        /// <param name="wifi">The Wi-Fi manager.</param>
        /// <param name="monitor">The connection monitor.</param>
        /// <param name="store">The device store.</param>
        public DeviceManager(IWifiNetworkService wifi, NetworkMonitor monitor, DeviceStore store)
        {
            _Wifi = wifi;
            _Monitor = monitor;
            _Store = store;

            _Monitor.SnapshotChanged += OnSnapshotChanged;
            _Store.CloudRestored += OnCloudRestored;
        }

        #endregion

        #region Events

        /// <summary>
        /// Raised on any thread when a device or the scan state changes.
        /// </summary>
        public event EventHandler? Changed;

        /// <summary>
        /// Raised on any thread after switching to another network.
        /// </summary>
        public event EventHandler? NetworkSwitched;

        /// <summary>
        /// Raised on any thread for each unknown device that is new or back.
        /// </summary>
        public event EventHandler<NetworkDevice>? NewDeviceFound;

        #endregion

        #region Properties

        /// <summary>
        /// True while the sweep is running.
        /// </summary>
        public bool IsScanning { get; private set; }

        /// <summary>
        /// True while devices found by the sweep are being looked up in detail.
        /// </summary>
        public bool IsIdentifying { get; private set; }

        /// <summary>
        /// The network the devices belong to, or null before the first scan or when offline.
        /// </summary>
        public string? NetworkName
        {
            get
            {
                lock (_Gate)
                {
                    return _Network?.Name;
                }
            }
        }

        /// <summary>
        /// When the current network was last scanned.
        /// </summary>
        public DateTimeOffset? LastScan
        {
            get
            {
                lock (_Gate)
                {
                    return _Network?.LastScan;
                }
            }
        }

        /// <summary>
        /// Whether the current network is marked as own; null when not answered.
        /// </summary>
        public bool? IsMine
        {
            get
            {
                lock (_Gate)
                {
                    return _Network?.IsMine;
                }
            }
        }

        /// <summary>
        /// Remembered networks matching the name and router when the access point is new.
        /// </summary>
        public IReadOnlyList<NetworkRecord> Candidates
        {
            get
            {
                lock (_Gate)
                {
                    return [.. _Candidates];
                }
            }
        }

        /// <summary>
        /// Whether the candidates are other Wi-Fi names on the same router, rather than same-named networks.
        /// </summary>
        public bool IsLinkQuestion
        {
            get
            {
                lock (_Gate)
                {
                    return (_Candidates.Count > 0) && (NetworkKey(_Monitor.Current) is string key) && !_Candidates.Any(candidate => candidate.HasKey(key));
                }
            }
        }

        /// <summary>
        /// Why the last scan could not run, or null.
        /// </summary>
        public WifiErrorCodes? LastError { get; private set; }

        #endregion

        #region Methods

        /// <summary>
        /// Copies of the current network's devices.
        /// </summary>
        /// <returns>The devices; empty when there is no current network.</returns>
        public List<NetworkDevice> GetDevices()
        {
            lock (_Gate)
            {
                return _Network?.Devices.Select(device => device.Clone()).ToList() ?? [];
            }
        }

        /// <summary>
        /// A copy of one device.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <returns>The copy, or null when it is not on the current network.</returns>
        public NetworkDevice? GetDevice(string id)
        {
            lock (_Gate)
            {
                return _Network?.Devices.FirstOrDefault(device => device.Id == id)?.Clone();
            }
        }

        /// <summary>
        /// Loads the current network's remembered devices without scanning.
        /// </summary>
        /// <returns>A task that completes once loaded.</returns>
        public async Task LoadCurrentNetworkAsync()
        {
            await EnsureLoadedAsync();

            // The first vendor lookup loads the registry, so keep it off the UI thread.
            await Task.Run(RefreshVendors);

            SwitchTo(_Monitor.Current);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Scans the current network unless a scan is already running.
        /// </summary>
        /// <returns>A task that completes when the scan and the details lookups are done.</returns>
        public Task ScanAsync()
        {
            if (IsScanning)
            {
                return _ScanTask;
            }

            return _ScanTask = ScanCoreAsync();
        }

        /// <summary>
        /// Runs the sweep, mDNS naming and details lookups.
        /// </summary>
        /// <returns>A task that completes when the scan and the details lookups are done.</returns>
        private async Task ScanCoreAsync()
        {
            await EnsureLoadedAsync();

            NetworkSnapshot network = _Monitor.Current;

            if ((NetworkKey(network) is not string key) || (network.IpAddress is null))
            {
                LastError = WifiErrorCodes.NoConnection;
                Changed?.Invoke(this, EventArgs.Empty);
                return;
            }

            NetworkRecord? record = BeginScan(key, network);

            if ((record is null) && (await GuessNetworkAsync(network) is string choice))
            {
                Choose(choice.Length > 0 ? choice : null, network);
                SwitchTo(network);
                record = BeginScan(key, network);
            }

            if (record is null)
            {
                // Wait for the network choice so two networks are not mixed.
                Changed?.Invoke(this, EventArgs.Empty);
                return;
            }

            CancellationTokenSource cancel = new();

            _ScanCancel = cancel;
            LastError = null;
            IsScanning = true;
            Changed?.Invoke(this, EventArgs.Empty);

            try
            {
                // Many devices only answer the second sweep, after ARP resolves and they wake.
                for (var pass = 0; (pass < SWEEP_PASSES) && !cancel.IsCancellationRequested; pass++)
                {
                    WifiManagerResponse<List<LanDevice>> result = await _Wifi.DiscoverDevicesAsync(
                        new SweepProgress(device => Merge(device, network, record)),
                        cancel.Token);

                    LastError = result.ErrorCode == WifiErrorCodes.Success ? null : result.ErrorCode;
                }

                // This device and the router may not answer ping but are always present.
                foreach (string? address in new[] { network.IpAddress, network.Gateway })
                {
                    bool isFound;

                    lock (_Gate)
                    {
                        isFound = record.Devices.Any(device => device.IsOnline && (device.IpAddress == address));
                    }

                    if ((address is not null) && !isFound)
                    {
                        Merge(new LanDevice { IpAddress = address }, network, record);
                    }
                }

                lock (_Gate)
                {
                    record.ScanCount++;
                    record.LastScan = DateTimeOffset.Now;
                }
            }
            finally
            {
                IsScanning = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }

            await NameFromMdnsAsync(record, cancel.Token);
            await SaveAsync();
            await IdentifyNewDevicesAsync(cancel.Token);

            // Android hides MACs, so fold duplicates by name before announcing.
            lock (_Gate)
            {
                foreach (NetworkDevice device in record.Devices.Where(device => device.IsNew).ToList())
                {
                    FoldDuplicate(device, record);

                    // Held apart because only the address matched; mDNS often stays silent, so rejoin unless something disagrees.
                    if (record.Devices.Contains(device)
                        && (record.Devices.FirstOrDefault(older => (older != device) && !older.IsOnline
                            && (older.IpAddress == device.IpAddress)
                            && DeviceIdentity.CouldBeSame(older, device)) is NetworkDevice older))
                    {
                        MergeInto(older, device, record);
                    }
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
            AnnounceNewDevices(record);
        }

        /// <summary>
        /// Stops a running scan.
        /// </summary>
        public void CancelScan()
        {
            _ScanCancel?.Cancel();
        }

        /// <summary>
        /// Looks up one device's details and saves them.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="token">Cancels the lookup.</param>
        /// <returns>The ping result from the lookup, or null.</returns>
        public async Task<PingStatistics?> RefreshDetailsAsync(string id, CancellationToken token)
        {
            string? address = GetDevice(id)?.IpAddress;

            if (address is null)
            {
                return null;
            }

            WifiManagerResponse<LanDeviceDetails> details = await _Wifi.GetDeviceDetailsAsync(address, token);

            if ((details.ErrorCode != WifiErrorCodes.Success) || (details.Data is null))
            {
                return null;
            }

            (string? thumbprint, string? maker) = await ReadCertificateAsync(address, details.Data.OpenPorts, token);

            Apply(id, details.Data, thumbprint, maker);
            await SaveAsync();

            return details.Data.Ping;
        }

        /// <summary>
        /// Reads a device's HTTPS certificate thumbprint and organisation.
        /// </summary>
        /// <param name="address">The device's IP address.</param>
        /// <param name="openPorts">Open ports; 443 then 8443 is tried.</param>
        /// <param name="token">Cancels the read.</param>
        /// <returns>The SHA-256 thumbprint and subject organisation, or nulls.</returns>
        private static async Task<(string? Thumbprint, string? Maker)> ReadCertificateAsync(string address, IEnumerable<int> openPorts, CancellationToken token)
        {
            int port = openPorts.Contains(443) ? 443 : openPorts.Contains(8443) ? 8443 : 0;

            if (port == 0)
            {
                return (null, null);
            }

            try
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));

                using System.Net.Sockets.TcpClient client = new();
                await client.ConnectAsync(address, port, timeout.Token);

                // LAN certificates are self-signed; nothing is sent over this connection.
                using System.Net.Security.SslStream tls = new(client.GetStream());
                await tls.AuthenticateAsClientAsync(
                    new System.Net.Security.SslClientAuthenticationOptions
                    {
                        TargetHost = address,
                        RemoteCertificateValidationCallback = (_, _, _, _) => true,
                    },
                    timeout.Token);

                if (tls.RemoteCertificate is not { } remote)
                {
                    return (null, null);
                }

                using System.Security.Cryptography.X509Certificates.X509Certificate2 certificate = new(remote);
                string? maker = certificate.SubjectName.EnumerateRelativeDistinguishedNames()
                    .FirstOrDefault(name => name.GetSingleElementType().Value == "2.5.4.10")
                    ?.GetSingleElementValue();

                return (certificate.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256), maker);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
            {
                return (null, null);
            }
        }

        /// <summary>
        /// Pings one device.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="token">Cancels the ping.</param>
        /// <returns>The result, or null when the device is unknown or the ping failed to run.</returns>
        public async Task<PingStatistics?> PingAsync(string id, CancellationToken token)
        {
            string? address = GetDevice(id)?.IpAddress;

            return address is null ? null : (await _Wifi.PingAsync(address, 4, token)).Data;
        }

        /// <summary>
        /// Marks a device as known or unknown.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="isKnown">True to mark it known.</param>
        /// <returns>A task that completes once saved.</returns>
        public Task SetKnownAsync(string id, bool isKnown)
        {
            return EditAsync(id, device => device.IsKnown = isKnown);
        }

        /// <summary>
        /// Marks every device on the current network as known.
        /// </summary>
        /// <returns>A task that completes once saved.</returns>
        public async Task MarkAllKnownAsync()
        {
            lock (_Gate)
            {
                foreach (NetworkDevice device in _Network?.Devices ?? [])
                {
                    device.IsKnown = true;
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// Marks the current network as own or guest.
        /// </summary>
        /// <remarks>
        /// The first time a network is marked as own, all its devices become known.
        /// </remarks>
        /// <param name="isMine">True for "my network", false for a guest network.</param>
        /// <returns>A task that completes once saved.</returns>
        public async Task SetMineAsync(bool isMine)
        {
            lock (_Gate)
            {
                if (_Network is null)
                {
                    return;
                }

                if (isMine && (_Network.IsMine is null))
                {
                    foreach (NetworkDevice device in _Network.Devices)
                    {
                        device.IsKnown = true;
                    }
                }

                _Network.IsMine = isMine;
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// Sets which remembered network a new access point belongs to.
        /// </summary>
        /// <param name="id">The remembered network, or null for a new one.</param>
        /// <returns>A task that completes once saved.</returns>
        public async Task ChooseNetworkAsync(string? id)
        {
            NetworkSnapshot network = _Monitor.Current;

            if (!Choose(id, network))
            {
                return;
            }

            SwitchTo(network);
            Changed?.Invoke(this, EventArgs.Empty);
            NetworkSwitched?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// Files the access point under a remembered network or a new one.
        /// </summary>
        /// <param name="id">The remembered network, or null for a different place.</param>
        /// <param name="network">The connection.</param>
        /// <returns>False when there was nothing to choose.</returns>
        private bool Choose(string? id, NetworkSnapshot network)
        {
            lock (_Gate)
            {
                if ((_Candidates.Count == 0) || (NetworkKey(network) is not string key))
                {
                    return false;
                }

                NetworkRecord? record = _Candidates.FirstOrDefault(candidate => candidate.Id == id);

                if (record is null)
                {
                    record = new NetworkRecord { Key = key, Name = network.Ssid ?? string.Empty };
                    _Networks!.Add(record);
                }
                else if (!record.HasKey(key))
                {
                    // Another Wi-Fi name on the same router, linked by the user.
                    record.OtherKeys.Add(key);
                }

                Remember(record, network.Bssid);

                return true;
            }
        }

        /// <summary>
        /// Guesses the network by matching swept device identities against remembered networks.
        /// </summary>
        /// <remarks>
        /// Note: the scan that follows sweeps again.
        /// </remarks>
        /// <param name="network">The connection.</param>
        /// <returns>The network id, an empty string for a new network, or null when unsure.</returns>
        private async Task<string?> GuessNetworkAsync(NetworkSnapshot network)
        {
            List<NetworkRecord> candidates;

            lock (_Gate)
            {
                candidates = [.. _Candidates];
            }

            // A guest network can share the router, so linking another Wi-Fi name is always the user's call.
            if ((candidates.Count == 0) || IsLinkQuestion)
            {
                return null;
            }

            CancellationTokenSource cancel = new();
            NetworkRecord probe = new();

            _ScanCancel = cancel;
            IsScanning = true;
            Changed?.Invoke(this, EventArgs.Empty);

            try
            {
                await _Wifi.DiscoverDevicesAsync(new SweepProgress(device => Merge(device, network, probe)), cancel.Token);
                await NameFromMdnsAsync(probe, cancel.Token);
            }
            finally
            {
                IsScanning = false;
            }

            if (cancel.IsCancellationRequested)
            {
                return null;
            }

            lock (_Gate)
            {
                List<NetworkDevice> named = probe.Devices
                    .Where(device => !device.IsThisDevice && !device.IsGateway && DeviceIdentity.IsIdentifiable(device))
                    .ToList();
                List<(NetworkRecord Record, int Shared)> overlap = candidates
                    .Select(candidate => (candidate, named.Count(device => candidate.Devices.Any(known => DeviceIdentity.MatchesStrongly(known, device)))))
                    .OrderByDescending(pair => pair.Item2)
                    .ToList();

                if ((overlap[0].Shared >= 2) && ((overlap.Count == 1) || (overlap[1].Shared == 0)))
                {
                    return overlap[0].Record.Id;
                }

                if ((named.Count >= 2) && (overlap[0].Shared == 0))
                {
                    return string.Empty;
                }

                return null;
            }
        }

        /// <summary>
        /// Renames a device, or clears the name when empty.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="name">The new name.</param>
        /// <returns>A task that completes once saved.</returns>
        public Task RenameAsync(string id, string? name)
        {
            return EditAsync(id, device => device.CustomName = string.IsNullOrWhiteSpace(name) ? null : name.Trim());
        }

        /// <summary>
        /// Sets the device type.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="type">The kind of device.</param>
        /// <returns>A task that completes once saved.</returns>
        public Task SetTypeAsync(string id, DeviceKind type)
        {
            return EditAsync(id, device =>
            {
                device.Type = type;
                device.IsTypeSetByUser = true;
            });
        }

        /// <summary>
        /// Remembered devices that a new, unknown device may be, seen on a new address.
        /// </summary>
        /// <param name="id">The new device's id.</param>
        /// <returns>Copies of up to three offline devices, most recently seen first.</returns>
        /// <remarks>
        /// Without a MAC or name to go on, only the user can tell; this just narrows the choice.
        /// </remarks>
        public IReadOnlyList<NetworkDevice> MoveCandidates(string id)
        {
            lock (_Gate)
            {
                if ((_Network?.Devices.FirstOrDefault(device => device.Id == id) is not NetworkDevice device)
                    || device.IsKnown || !device.IsOnline || device.IsThisDevice || device.IsGateway)
                {
                    return [];
                }

                return _Network.Devices
                    .Where(other => (other != device)
                        && !other.IsOnline
                        && (other.IsKnown || (other.CustomName is not null))
                        // A moved device is first seen at its new address after it was last seen at the old one.
                        && (device.FirstSeen >= other.LastSeen)
                        && DeviceIdentity.CouldBeSame(other, device))
                    .OrderByDescending(other => other.LastSeen)
                    .Take(MOVE_CANDIDATES)
                    .Select(other => other.Clone())
                    .ToList();
            }
        }

        /// <summary>
        /// Folds a device into the remembered device the user says it is.
        /// </summary>
        /// <param name="id">The device just found.</param>
        /// <param name="olderId">The remembered device it is.</param>
        /// <returns>A task that completes once saved.</returns>
        public async Task MergeAsync(string id, string olderId)
        {
            lock (_Gate)
            {
                if ((_Network is not NetworkRecord network)
                    || (network.Devices.FirstOrDefault(device => device.Id == id) is not NetworkDevice device)
                    || (network.Devices.FirstOrDefault(other => other.Id == olderId) is not NetworkDevice older)
                    || (older == device))
                {
                    return;
                }

                MergeInto(older, device, network);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// Forgets a device.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <returns>A task that completes once saved.</returns>
        public async Task ForgetAsync(string id)
        {
            lock (_Gate)
            {
                _Network?.Devices.RemoveAll(device => device.Id == id);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// The network key: name plus router address.
        /// </summary>
        /// <param name="network">The connection.</param>
        /// <returns>The key, or null when not connected to a network with a router.</returns>
        private static string? NetworkKey(NetworkSnapshot network)
        {
            if (!network.IsConnected || (network.Gateway is null))
            {
                return null;
            }

            return $"{network.Ssid ?? network.ConnectionType.ToString()}|{network.Gateway}";
        }

        /// <summary>
        /// Switches the list when the connection moves to another network.
        /// </summary>
        /// <param name="sender">The monitor.</param>
        /// <param name="snapshot">The new connection.</param>
        private async void OnSnapshotChanged(object? sender, NetworkSnapshot snapshot)
        {
            lock (_Gate)
            {
                if ((_Networks is null) || (Resolve(snapshot).Identity == _NetworkKey))
                {
                    return;
                }
            }

            _ScanCancel?.Cancel();

            try
            {
                await _ScanTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                // Async void: rethrowing would crash the app.
                System.Diagnostics.Debug.WriteLine($"Scan failed before a network switch: {exception}");
            }

            if (SwitchTo(_Monitor.Current))
            {
                Changed?.Invoke(this, EventArgs.Empty);
                NetworkSwitched?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Replaces local copies with networks restored late from iCloud.
        /// </summary>
        /// <param name="sender">The store.</param>
        /// <param name="restored">The restored networks.</param>
        private void OnCloudRestored(object? sender, List<NetworkRecord> restored)
        {
            lock (_Gate)
            {
                if (_Networks is null)
                {
                    return;
                }

                HashSet<string> keys = [.. restored.SelectMany(record => record.OtherKeys.Append(record.Key))];

                _Networks.RemoveAll(record => (record.IsMine != true) && keys.Contains(record.Key));
                _Networks.AddRange(restored);

                _NetworkKey = null;
            }

            SwitchTo(_Monitor.Current);
            Changed?.Invoke(this, EventArgs.Empty);
            NetworkSwitched?.Invoke(this, EventArgs.Empty);
            _ = SaveAsync();
        }

        /// <summary>
        /// Shows the remembered devices of the current network.
        /// </summary>
        /// <param name="network">The connection.</param>
        /// <returns>True when that is a different network from the one shown before.</returns>
        private bool SwitchTo(NetworkSnapshot network)
        {
            lock (_Gate)
            {
                (string? identity, NetworkRecord? record, List<NetworkRecord> candidates) = Resolve(network);
                bool isSwitch = identity != _NetworkKey;

                _NetworkKey = identity;
                _Network = record;
                _Candidates = candidates;

                if (record is not null)
                {
                    Remember(record, network.Bssid);
                }

                foreach (NetworkDevice device in _Network?.Devices ?? [])
                {
                    if (isSwitch)
                    {
                        device.IsOnline = false;
                        device.IsNew = false;
                        device.IsBack = false;
                        device.RoundTripMs = null;
                    }

                    // Roles are not saved since addresses change.
                    device.IsThisDevice = device.IpAddress == network.IpAddress;
                    device.IsGateway = device.IpAddress == network.Gateway;
                }

                return isSwitch;
            }
        }

        /// <summary>
        /// Names devices from their mDNS service advertisements.
        /// </summary>
        /// <param name="record">The network being scanned.</param>
        /// <param name="token">Cancels the lookups.</param>
        /// <returns>A task that completes once every service type has been asked.</returns>
        private async Task NameFromMdnsAsync(NetworkRecord record, CancellationToken token)
        {
            List<NetworkServiceInfo> services = [];

            try
            {
                WifiManagerResponse<List<NetworkServiceInfo>>[] answers = await Task.WhenAll(
                    MDNS_TYPES.Select(type => _Wifi.BrowseServicesAsync(type, MDNS_LISTEN, token)));

                services = answers.SelectMany(answer => answer.Data ?? []).ToList();
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (services.Count == 0)
            {
                return;
            }

            lock (_Gate)
            {
                foreach (NetworkServiceInfo service in services.Where(service => service.IpAddress is not null))
                {
                    // An offline record can still hold the address its new sighting answered on.
                    if (record.Devices.FirstOrDefault(device => device.IsOnline && (device.IpAddress == service.IpAddress)) is not NetworkDevice device)
                    {
                        continue;
                    }

                    // Cast devices put their name in "fn"; the instance name is a serial.
                    device.MdnsName ??= service.Properties.GetValueOrDefault("fn")
                        ?? DeviceDescriber.CleanServiceName(service.Name);
                    device.HostName ??= service.HostName?.TrimEnd('.');
                    device.MdnsModel ??= service.Properties.GetValueOrDefault("model")
                        ?? service.Properties.GetValueOrDefault("md");

                    if (!device.IsTypeSetByUser)
                    {
                        device.Type = DeviceDescriber.GuessType(device);
                    }
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Raises NewDeviceFound for unknown devices that are new or back.
        /// </summary>
        /// <param name="record">The network just scanned.</param>
        private void AnnounceNewDevices(NetworkRecord record)
        {
            List<NetworkDevice> fresh;

            if (record.IsMine != true)
            {
                return;
            }

            lock (_Gate)
            {
                fresh = record.Devices
                    .Where(device => (device.IsNew || device.IsBack) && !device.IsKnown && !device.IsThisDevice)
                    .Select(device => device.Clone())
                    .ToList();
            }

            foreach (NetworkDevice device in fresh)
            {
                NewDeviceFound?.Invoke(this, device);
            }
        }

        /// <summary>
        /// Refreshes vendors from stored MACs and drops error-page titles.
        /// </summary>
        private void RefreshVendors()
        {
            lock (_Gate)
            {
                foreach (NetworkDevice device in _Networks!.SelectMany(network => network.Devices))
                {
                    device.HttpTitle = DeviceDescriber.UsefulTitle(device.HttpTitle);

                    if (device.MacAddress is not null)
                    {
                        device.Vendor = MacVendor.Lookup(device.MacAddress);

                        if (!device.IsTypeSetByUser)
                        {
                            device.Type = DeviceDescriber.GuessType(device);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Picks or creates the network record and marks devices as not yet seen.
        /// </summary>
        /// <param name="key">The network's key.</param>
        /// <param name="network">The connection.</param>
        /// <returns>The record being scanned, or null while the network choice is pending.</returns>
        private NetworkRecord? BeginScan(string key, NetworkSnapshot network)
        {
            lock (_Gate)
            {
                (string? identity, NetworkRecord? record, List<NetworkRecord> candidates) = Resolve(network);

                if (candidates.Count > 0)
                {
                    _NetworkKey = identity;
                    _Candidates = candidates;
                    _Network = null;
                    return null;
                }

                if (record is null)
                {
                    record = new NetworkRecord { Key = key };
                    _Networks!.Add(record);
                }

                Remember(record, network.Bssid);
                record.Name = network.Ssid ?? NetworkFormat.ConnectionType(network.ConnectionType);
                _NetworkKey = record.Id;
                _Candidates = [];

                foreach (NetworkDevice device in record.Devices)
                {
                    device.IsOnline = (device.IpAddress == network.IpAddress) || (device.IpAddress == network.Gateway);
                    device.IsNew = false;
                    device.IsBack = false;
                    device.RoundTripMs = null;
                }

                _Network = record;

                return record;
            }
        }

        /// <summary>
        /// Finds the remembered network for the connection, using BSSIDs to tell same-named networks apart.
        /// </summary>
        /// <remarks>
        /// Caller holds the lock. Windows reports no BSSID, so name and router decide there.
        /// </remarks>
        /// <param name="network">The connection.</param>
        /// <returns>The identity, the record or null, and candidate networks to ask about.</returns>
        private (string? Identity, NetworkRecord? Record, List<NetworkRecord> Candidates) Resolve(NetworkSnapshot network)
        {
            if (NetworkKey(network) is not string key)
            {
                return (null, null, []);
            }

            List<NetworkRecord> candidates = _Networks!.Where(record => record.HasKey(key)).ToList();
            string? bssid = network.Bssid;

            if (candidates.Count == 0)
            {
                // Routers often give each band its own name; offer to link it to the network it shares a router with.
                List<NetworkRecord> siblings = SameRouterNetworks(network, key);

                return siblings.Count > 0 ? ($"link:{key}|{bssid}", null, siblings) : ($"new:{key}", null, []);
            }

            if (bssid is null)
            {
                return (candidates[0].Id, candidates[0], []);
            }

            NetworkRecord? known = candidates.FirstOrDefault(record => record.AccessPoints.Contains(bssid, StringComparer.OrdinalIgnoreCase))
                ?? candidates.FirstOrDefault(record => record.AccessPoints.Any(point => DeviceIdentity.IsSameRouter(point, bssid)));

            if (known is not null)
            {
                return (known.Id, known, []);
            }

            // Records saved before access points were tracked.
            if ((candidates.Count == 1) && (candidates[0].AccessPoints.Count == 0))
            {
                return (candidates[0].Id, candidates[0], []);
            }

            return ($"ask:{key}|{bssid}", null, candidates);
        }

        /// <summary>
        /// Remembered networks under another Wi-Fi name on the same router. Caller holds the lock.
        /// </summary>
        /// <param name="network">The connection.</param>
        /// <param name="key">Its network key, which no remembered network has.</param>
        /// <returns>The networks, or empty.</returns>
        /// <remarks>
        /// Same router address and the same router hardware: a sibling BSSID, or on Windows, which reports no BSSID, the router's MAC.
        /// </remarks>
        private List<NetworkRecord> SameRouterNetworks(NetworkSnapshot network, string key)
        {
            string? bssid = network.Bssid;
            string? routerMac = bssid is null ? CachedMac(network.Gateway!) : null;

            return _Networks!
                .Where(record => record.Key.EndsWith($"|{network.Gateway}", StringComparison.Ordinal) && !record.HasKey(key))
                .Where(record => (bssid is not null)
                    ? record.AccessPoints.Any(point => DeviceIdentity.IsSameRouter(point, bssid))
                    : (routerMac is not null) && record.Devices.Any(device => (device.IpAddress == network.Gateway)
                        && string.Equals(device.MacAddress, routerMac, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        /// <summary>
        /// Remembers an access point as part of a network. Caller holds the lock.
        /// </summary>
        /// <param name="record">The network.</param>
        /// <param name="bssid">The access point, or null.</param>
        private static void Remember(NetworkRecord record, string? bssid)
        {
            if ((bssid is not null) && !record.AccessPoints.Contains(bssid, StringComparer.OrdinalIgnoreCase))
            {
                record.AccessPoints.Add(bssid);
            }
        }

        /// <summary>
        /// Adds or updates a device from a sweep answer.
        /// </summary>
        /// <param name="answer">What the sweep reported.</param>
        /// <param name="network">The connection.</param>
        /// <param name="record">The network being scanned.</param>
        private void Merge(LanDevice answer, NetworkSnapshot network, NetworkRecord record)
        {
            NetworkDevice sighting = new() { IpAddress = answer.IpAddress, HostName = answer.HostName, MacAddress = CachedMac(answer.IpAddress) };
            DateTimeOffset now = DateTimeOffset.Now;

            lock (_Gate)
            {
                // This device and the router hold their addresses, so the address may vouch for them.
                bool isRole = (answer.IpAddress == network.IpAddress) || (answer.IpAddress == network.Gateway);
                NetworkDevice? device = record.Devices.FirstOrDefault(known => isRole
                    ? DeviceIdentity.Matches(known, sighting)
                    : DeviceIdentity.IsTrustedMatch(known, sighting));

                if (device is null)
                {
                    device = new NetworkDevice
                    {
                        FirstSeen = now,

                        // Nothing is new on the first scan.
                        IsNew = record.ScanCount > 0,
                    };
                    record.Devices.Add(device);
                }
                else
                {
                    // Or'd in because the router and this device can merge twice per scan.
                    device.IsBack |= !device.IsKnown
                        && (record.LastScan - device.LastSeen > TimeSpan.FromMinutes(5))
                        && (now - device.LastSeen >= AWAY_TIME);
                }

                if ((sighting.MacAddress is not null) && !string.Equals(sighting.MacAddress, device.MacAddress, StringComparison.OrdinalIgnoreCase))
                {
                    device.MacAddress = sighting.MacAddress;
                    device.IsRandomizedMac = DeviceIdentity.IsPrivateMac(sighting.MacAddress);
                    device.Vendor = MacVendor.Lookup(sighting.MacAddress) ?? device.Vendor;
                }

                device.IpAddress = answer.IpAddress;
                device.HostName = answer.HostName ?? device.HostName;
                device.LastSeen = now;
                device.IsOnline = true;
                device.RoundTripMs = answer.RoundTripMs > 0 ? answer.RoundTripMs : device.RoundTripMs;
                device.IsThisDevice = answer.IpAddress == network.IpAddress;
                device.IsGateway = answer.IpAddress == network.Gateway;

                if (device.IsThisDevice)
                {
    #if DEBUG
                device.FriendlyName ??= DemoWifiService.IsOn ? DemoWifiService.ThisDeviceName : DeviceInfo.Current.Name;
#else
                device.FriendlyName ??= DeviceInfo.Current.Name;
#endif
                }

                if (device.IsGateway || device.IsThisDevice)
                {
                    device.IsKnown = true;
                }

                if (!device.IsTypeSetByUser)
                {
                    device.Type = DeviceDescriber.GuessType(device);
                }
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Looks up details for online devices not looked up yet.
        /// </summary>
        /// <param name="token">Cancels the lookups.</param>
        /// <returns>A task that completes when all lookups are done.</returns>
        private async Task IdentifyNewDevicesAsync(CancellationToken token)
        {
            List<string> pending;

            lock (_Gate)
            {
                pending = _Network?.Devices
                    // Note: a device whose TLS always fails is looked up again every scan.
                    .Where(device => device.IsOnline
                        && ((device.DetailsFetchedAt is null)
                            || ((device.CertThumbprint is null) && (device.OpenPorts.Contains(443) || device.OpenPorts.Contains(8443)))))
                    .Select(device => device.Id)
                    .ToList() ?? [];
            }

            if (pending.Count == 0)
            {
                return;
            }

            using SemaphoreSlim gate = new(DETAILS_CONCURRENCY);

            IsIdentifying = true;
            Changed?.Invoke(this, EventArgs.Empty);

            try
            {
                await Task.WhenAll(pending.Select(async id =>
                {
                    await gate.WaitAsync(token);

                    try
                    {
                        await RefreshDetailsAsync(id, token);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }));
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                IsIdentifying = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Applies lookup details to a device and folds duplicates.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="details">The lookup result.</param>
        /// <param name="thumbprint">Its HTTPS certificate's thumbprint, or null.</param>
        /// <param name="maker">The organisation its certificate names, or null.</param>
        private void Apply(string id, LanDeviceDetails details, string? thumbprint, string? maker)
        {
            lock (_Gate)
            {
                NetworkDevice? device = _Network?.Devices.FirstOrDefault(candidate => candidate.Id == id);

                if (device is null)
                {
                    return;
                }

                device.HostName ??= details.HostName;
                device.NetBiosName = details.NetBiosName ?? device.NetBiosName;
                device.MacAddress = details.MacAddress?.ToUpperInvariant() ?? device.MacAddress;
                device.IsRandomizedMac = details.IsRandomizedMac ?? device.IsRandomizedMac;
                device.Vendor = details.Vendor ?? device.Vendor;
                device.CertThumbprint = thumbprint ?? device.CertThumbprint;

                // Certificates often carry placeholder organisations, so only known makers are used.
                if ((device.Vendor is null) && (DeviceDescriber.TypeOfVendor(maker) != DeviceKind.Unknown))
                {
                    device.Vendor = maker;
                }

                device.FriendlyName = details.FriendlyName ?? device.FriendlyName;
                device.Manufacturer = details.Manufacturer ?? device.Manufacturer;
                device.ModelName = details.ModelName ?? device.ModelName;
                device.HttpTitle = DeviceDescriber.UsefulTitle(details.HttpTitle) ?? device.HttpTitle;
                device.OpenPorts = [.. details.OpenPorts];
                device.DetailsFetchedAt = DateTimeOffset.Now;

                if (details.Ping is { Received: > 0, AverageMs: double average })
                {
                    device.RoundTripMs = (long)Math.Round(average);
                }

                if (!device.IsTypeSetByUser)
                {
                    device.Type = DeviceDescriber.GuessType(device);
                }

                FoldDuplicate(device, _Network);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Merges a device into an older record with the same MAC or name. Caller holds the lock.
        /// </summary>
        /// <param name="device">The device that was just looked up.</param>
        /// <param name="network">The network it is on.</param>
        private static void FoldDuplicate(NetworkDevice device, NetworkRecord? network)
        {
            if (network is null)
            {
                return;
            }

            NetworkDevice? older = network.Devices.FirstOrDefault(other => (other != device)
                && DeviceIdentity.IsSameDeviceMoved(other, device));

            if (older is not null)
            {
                MergeInto(older, device, network);
            }
        }

        /// <summary>
        /// Moves a device's latest sighting onto its older record and drops the newer one. Caller holds the lock.
        /// </summary>
        /// <param name="older">The record to keep.</param>
        /// <param name="device">The newer record to fold in.</param>
        /// <param name="network">The network both are on.</param>
        private static void MergeInto(NetworkDevice older, NetworkDevice device, NetworkRecord network)
        {
            older.CustomName = device.CustomName ?? older.CustomName;
            older.IsKnown |= device.IsKnown;

            if (device.IsTypeSetByUser)
            {
                older.Type = device.Type;
                older.IsTypeSetByUser = true;
            }

            // Keep the newer id so an open details page stays on it.
            older.Id = device.Id;

            older.IsBack |= !older.IsKnown && (device.LastSeen - older.LastSeen >= AWAY_TIME);
            older.IpAddress = device.IpAddress;
            older.HostName = device.HostName ?? older.HostName;
            older.MacAddress = device.MacAddress ?? older.MacAddress;
            older.NetBiosName = device.NetBiosName ?? older.NetBiosName;
            older.FriendlyName = device.FriendlyName ?? older.FriendlyName;
            older.MdnsName = device.MdnsName ?? older.MdnsName;
            older.MdnsModel = device.MdnsModel ?? older.MdnsModel;
            older.Manufacturer = device.Manufacturer ?? older.Manufacturer;
            older.Vendor = device.Vendor ?? older.Vendor;
            older.CertThumbprint = device.CertThumbprint ?? older.CertThumbprint;
            older.ModelName = device.ModelName ?? older.ModelName;
            older.HttpTitle = device.HttpTitle ?? older.HttpTitle;
            older.OpenPorts = device.OpenPorts;
            older.IsRandomizedMac = device.IsRandomizedMac;
            older.DetailsFetchedAt = device.DetailsFetchedAt;
            older.LastSeen = device.LastSeen;
            older.IsOnline = device.IsOnline;
            older.RoundTripMs = device.RoundTripMs;
            older.IsThisDevice = device.IsThisDevice;
            older.IsGateway = device.IsGateway;
            older.IsNew = false;

            network.Devices.Remove(device);
        }

        /// <summary>
        /// The MAC for an address from the system ARP cache.
        /// </summary>
        /// <param name="address">The IPv4 address.</param>
        /// <returns>The MAC, or null.</returns>
        private static string? CachedMac(string address)
        {
#if WINDOWS
            if (!System.Net.IPAddress.TryParse(address, out System.Net.IPAddress? ip) || (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
            {
                return null;
            }

            byte[] mac = new byte[6];
            uint length = 6;

            return (SendARP(BitConverter.ToUInt32(ip.GetAddressBytes(), 0), 0, mac, ref length) == 0) && (length == 6) && mac.Any(part => part != 0)
                ? string.Join(":", mac.Select(part => part.ToString("X2")))
                : null;
#else
            return null;
#endif
        }

#if WINDOWS
        [System.Runtime.InteropServices.DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destination, uint source, byte[] macAddress, ref uint length);
#endif

        /// <summary>
        /// Applies one user edit and saves.
        /// </summary>
        /// <param name="id">The device's id.</param>
        /// <param name="edit">The change.</param>
        /// <returns>A task that completes once saved.</returns>
        private async Task EditAsync(string id, Action<NetworkDevice> edit)
        {
            lock (_Gate)
            {
                if (_Network?.Devices.FirstOrDefault(device => device.Id == id) is not NetworkDevice device)
                {
                    return;
                }

                edit(device);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            await SaveAsync();
        }

        /// <summary>
        /// Reads the store once per session.
        /// </summary>
        /// <returns>A task that completes once loaded.</returns>
        private async Task EnsureLoadedAsync()
        {
            if (_Networks is not null)
            {
                return;
            }

            await _LoadGate.WaitAsync();

            try
            {
                _Networks ??= await _Store.LoadAsync();
            }
            finally
            {
                _LoadGate.Release();
            }
        }

        /// <summary>
        /// Saves a snapshot of every network, taken under the lock.
        /// </summary>
        /// <returns>A task that completes once written.</returns>
        private Task SaveAsync()
        {
            byte[] mine;
            byte[] others;
            bool hasMine;

            lock (_Gate)
            {
                if (_Networks is null)
                {
                    return Task.CompletedTask;
                }

                List<NetworkRecord> own = _Networks.Where(network => network.IsMine == true).ToList();

                hasMine = own.Count > 0;
                mine = _Store.Serialize(own);
                others = _Store.Serialize(_Networks.Where(network => network.IsMine != true).ToList());
            }

            return _Store.SaveAsync(mine, others, hasMine);
        }

        #endregion

        #region Classes

        /// <summary>
        /// Reports sweep answers on the sweep's thread instead of the UI thread.
        /// </summary>
        /// <param name="report">What to do with each answer.</param>
        private sealed class SweepProgress(Action<LanDevice> report) : IProgress<LanDevice>
        {
            /// <summary>
            /// Passes one answer on.
            /// </summary>
            /// <param name="value">The device that answered.</param>
            public void Report(LanDevice value)
            {
                report(value);
            }
        }

        #endregion
    }
}
