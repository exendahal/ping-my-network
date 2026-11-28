using System.Text.Json.Serialization;
using PingMyNetwork.Helper.Enums;

namespace PingMyNetwork.Models
{
    /// <summary>
    /// A device on a network, with saved and latest-scan data.
    /// </summary>
    /// <remarks>
    /// Only DeviceManager writes to it, under its lock.
    /// </remarks>
    public sealed class NetworkDevice
    {
        #region Properties

        /// <summary>
        /// Stable id, independent of the IP address.
        /// </summary>
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>
        /// The IPv4 address it last answered on.
        /// </summary>
        public string IpAddress { get; set; } = string.Empty;

        /// <summary>
        /// Host name from reverse DNS.
        /// </summary>
        public string? HostName { get; set; }

        /// <summary>
        /// NetBIOS computer name.
        /// </summary>
        public string? NetBiosName { get; set; }

        /// <summary>
        /// MAC address, where the platform reveals it.
        /// </summary>
        public string? MacAddress { get; set; }

        /// <summary>
        /// Whether the MAC address is a private, randomised one.
        /// </summary>
        public bool? IsRandomizedMac { get; set; }

        /// <summary>
        /// Maker of its network adapter, from the MAC address.
        /// </summary>
        public string? Vendor { get; set; }

        /// <summary>
        /// Name the device gives itself over UPnP.
        /// </summary>
        public string? FriendlyName { get; set; }

        /// <summary>
        /// Name the device advertises over mDNS / Bonjour, e.g. "Anna's iPhone".
        /// </summary>
        public string? MdnsName { get; set; }

        /// <summary>
        /// Model the device advertises over mDNS, e.g. "iPhone15,2" or "MacBookPro18,1".
        /// </summary>
        public string? MdnsModel { get; set; }

        /// <summary>
        /// Manufacturer from UPnP.
        /// </summary>
        public string? Manufacturer { get; set; }

        /// <summary>
        /// Model from UPnP.
        /// </summary>
        public string? ModelName { get; set; }

        /// <summary>
        /// Title of the device's web page.
        /// </summary>
        public string? HttpTitle { get; set; }

        /// <summary>
        /// Well-known TCP ports that accepted a connection.
        /// </summary>
        public List<int> OpenPorts { get; set; } = [];

        /// <summary>
        /// SHA-256 of the HTTPS certificate, used to identify devices when the MAC is hidden.
        /// </summary>
        public string? CertThumbprint { get; set; }

        /// <summary>
        /// Custom name, which overrides discovered names.
        /// </summary>
        public string? CustomName { get; set; }

        /// <summary>
        /// What kind of device it is.
        /// </summary>
        public DeviceKind Type { get; set; }

        /// <summary>
        /// Whether the type was set manually.
        /// </summary>
        public bool IsTypeSetByUser { get; set; }

        /// <summary>
        /// Whether the device is marked as known.
        /// </summary>
        public bool IsKnown { get; set; }

        /// <summary>
        /// When it was first seen on this network.
        /// </summary>
        public DateTimeOffset FirstSeen { get; set; }

        /// <summary>
        /// When it last answered.
        /// </summary>
        public DateTimeOffset LastSeen { get; set; }

        /// <summary>
        /// When its details were last fetched.
        /// </summary>
        public DateTimeOffset? DetailsFetchedAt { get; set; }

        /// <summary>
        /// Whether it answered the current or latest scan.
        /// </summary>
        [JsonIgnore]
        public bool IsOnline { get; set; }

        /// <summary>
        /// Ping round trip from the latest scan.
        /// </summary>
        [JsonIgnore]
        public long? RoundTripMs { get; set; }

        /// <summary>
        /// Whether it first appeared in the latest scan of a previously scanned network.
        /// </summary>
        [JsonIgnore]
        public bool IsNew { get; set; }

        /// <summary>
        /// Whether an unknown device returned after being away for at least an hour.
        /// </summary>
        [JsonIgnore]
        public bool IsBack { get; set; }

        /// <summary>
        /// True for the device running this app.
        /// </summary>
        [JsonIgnore]
        public bool IsThisDevice { get; set; }

        /// <summary>
        /// True for the router.
        /// </summary>
        [JsonIgnore]
        public bool IsGateway { get; set; }

        #endregion

        #region Methods

        /// <summary>
        /// Creates a copy of the device.
        /// </summary>
        /// <returns>The copy.</returns>
        public NetworkDevice Clone()
        {
            NetworkDevice copy = (NetworkDevice)MemberwiseClone();

            copy.OpenPorts = [.. OpenPorts];

            return copy;
        }

        #endregion
    }
}
