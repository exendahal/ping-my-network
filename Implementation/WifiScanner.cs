using MauiWifiManager;
using MauiWifiManager.Abstractions;
using PingMyNetwork.Helper.Utilities;

namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Keeps a live list of nearby Wi-Fi networks.
    /// </summary>
    /// <remarks>
    /// Android throttles apps to four scans per two minutes; the library's session paces itself.
    /// </remarks>
    public sealed class WifiScanner
    {
        #region Variables

        private readonly IWifiNetworkService _Wifi;
        private readonly object _Gate = new();
        private readonly Dictionary<string, NetworkData> _Networks = new(StringComparer.OrdinalIgnoreCase);

        private CancellationTokenSource? _SessionCancel;
        private bool _IsRunning;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the scanner.
        /// </summary>
        /// <param name="wifi">The Wi-Fi manager.</param>
        public WifiScanner(IWifiNetworkService wifi)
        {
            _Wifi = wifi;
        }

        #endregion

        #region Events

        /// <summary>
        /// Raised on any thread when the list or scan readiness changes.
        /// </summary>
        public event EventHandler? Changed;

        #endregion

        #region Properties

        /// <summary>
        /// Whether this platform can scan for networks.
        /// </summary>
        public static bool IsSupported => OperatingSystem.IsAndroid() || OperatingSystem.IsWindows();

        /// <summary>
        /// Whether a scan can run now, or why not.
        /// </summary>
        public WifiScanAvailability Availability { get; private set; } = WifiScanAvailability.Ready;

        /// <summary>
        /// When the list last changed.
        /// </summary>
        public DateTimeOffset? LastUpdate { get; private set; }

        #endregion

        #region Methods

        /// <summary>
        /// A copy of the networks seen in the latest scan.
        /// </summary>
        /// <returns>The networks.</returns>
        public List<NetworkData> GetNetworks()
        {
            lock (_Gate)
            {
                return [.. _Networks.Values];
            }
        }

        /// <summary>
        /// Starts scanning.
        /// </summary>
        /// <returns>A task that completes once the session has started.</returns>
        public async Task StartAsync()
        {
            if (!IsSupported || _IsRunning)
            {
                return;
            }

            _IsRunning = true;

            _Wifi.ScanResultsAvailable += OnScanResults;
            _Wifi.DeviceDiscovered += OnDiscovered;
            _Wifi.DeviceLost += OnLost;
            LocationAccess.Changed += OnLocationChanged;

            await RefreshAvailabilityAsync();

            CancellationTokenSource cancel = new();

            _SessionCancel = cancel;
            await _Wifi.StartScanningForDevicesAsync(cancel.Token);

            // Fill the list now instead of waiting for the session.
            WifiManagerResponse<List<NetworkData>> first = await _Wifi.ScanWifiNetworksAsync(cancel.Token);

            if (first.Data is { } networks)
            {
                Replace(networks);
            }
        }

        /// <summary>
        /// Stops scanning.
        /// </summary>
        /// <returns>A task that completes once the session has stopped.</returns>
        public async Task StopAsync()
        {
            if (!_IsRunning)
            {
                return;
            }

            _IsRunning = false;

            _Wifi.ScanResultsAvailable -= OnScanResults;
            _Wifi.DeviceDiscovered -= OnDiscovered;
            _Wifi.DeviceLost -= OnLost;
            LocationAccess.Changed -= OnLocationChanged;

            _SessionCancel?.Cancel();
            _SessionCancel = null;

            await _Wifi.StopScanningAsync();
        }

        /// <summary>
        /// Requests scan permissions and rechecks readiness.
        /// </summary>
        /// <returns>A task that completes once answered.</returns>
        public async Task RequestPermissionsAsync()
        {
            await _Wifi.RequestPermissionsAsync();
            await RefreshAvailabilityAsync();
        }

        /// <summary>
        /// Checks whether a scan can run now.
        /// </summary>
        /// <returns>A task that completes once checked.</returns>
        private async Task RefreshAvailabilityAsync()
        {
            WifiManagerResponse<WifiScanAvailability> ready = await _Wifi.CanStartScanAsync();

            Availability = ready.ErrorCode == WifiErrorCodes.Success ? ready.Data : WifiScanAvailability.Ready;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Rechecks readiness when location changes and scans if ready.
        /// </summary>
        /// <param name="sender">Unused.</param>
        /// <param name="e">Unused.</param>
        private async void OnLocationChanged(object? sender, EventArgs e)
        {
            // Async void: an unhandled exception would crash the app.
            try
            {
                await RefreshAvailabilityAsync();

                if ((Availability != WifiScanAvailability.Ready) || (_SessionCancel is not CancellationTokenSource cancel))
                {
                    return;
                }

                WifiManagerResponse<List<NetworkData>> result = await _Wifi.ScanWifiNetworksAsync(cancel.Token);

                if (result.Data is { } networks)
                {
                    Replace(networks);
                }
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Wi-Fi scan after a location change failed: {exception}");
            }
        }

        /// <summary>
        /// Replaces the list with a full scan result.
        /// </summary>
        /// <param name="sender">The Wi-Fi manager.</param>
        /// <param name="e">The scan result.</param>
        private void OnScanResults(object? sender, WifiScanResultsEventArgs e)
        {
            Replace(e.Networks);
        }

        /// <summary>
        /// Adds a network that came into range.
        /// </summary>
        /// <param name="sender">The Wi-Fi manager.</param>
        /// <param name="network">The network.</param>
        private void OnDiscovered(object? sender, NetworkData network)
        {
            lock (_Gate)
            {
                _Networks[KeyOf(network)] = network;
            }

            Touch();
        }

        /// <summary>
        /// Removes a network that went out of range.
        /// </summary>
        /// <param name="sender">The Wi-Fi manager.</param>
        /// <param name="network">The network.</param>
        private void OnLost(object? sender, NetworkData network)
        {
            lock (_Gate)
            {
                _Networks.Remove(KeyOf(network));
            }

            Touch();
        }

        /// <summary>
        /// Replaces the list with a full scan.
        /// </summary>
        /// <param name="networks">The networks.</param>
        private void Replace(IEnumerable<NetworkData> networks)
        {
            lock (_Gate)
            {
                _Networks.Clear();

                foreach (NetworkData network in networks)
                {
                    _Networks[KeyOf(network)] = network;
                }
            }

            Touch();
        }

        /// <summary>
        /// Records the update time and raises Changed.
        /// </summary>
        private void Touch()
        {
            LastUpdate = DateTimeOffset.Now;

            if (Availability is WifiScanAvailability.Throttled)
            {
                Availability = WifiScanAvailability.Ready;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// The key for an access point.
        /// </summary>
        /// <param name="network">The network.</param>
        /// <returns>The key.</returns>
        private static string KeyOf(NetworkData network)
        {
            return $"{network.Ssid}|{network.Bssid}";
        }

        #endregion
    }
}
