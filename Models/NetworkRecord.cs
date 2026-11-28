namespace PingMyNetwork.Models
{
    /// <summary>
    /// A scanned network and its devices.
    /// </summary>
    public sealed class NetworkRecord
    {
        #region Properties

        /// <summary>
        /// Stable id for this network in the app.
        /// </summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>
        /// The Wi-Fi name and router address key; see DeviceManager.NetworkKey.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// The access point BSSIDs seen on this network.
        /// </summary>
        public List<string> AccessPoints { get; set; } = [];

        /// <summary>
        /// The display name, usually the Wi-Fi name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Number of completed scans.
        /// </summary>
        public int ScanCount { get; set; }

        /// <summary>
        /// When the last scan finished.
        /// </summary>
        public DateTimeOffset? LastScan { get; set; }

        /// <summary>
        /// Whether this is an own network rather than a guest one; null until answered.
        /// </summary>
        public bool? IsMine { get; set; }

        /// <summary>
        /// Every device seen on this network.
        /// </summary>
        public List<NetworkDevice> Devices { get; set; } = [];

        #endregion
    }
}
