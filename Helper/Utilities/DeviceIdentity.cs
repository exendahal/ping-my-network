using System.Diagnostics;
using PingMyNetwork.Models;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Decides whether two sightings are the same device.
    /// </summary>
    /// <remarks>
    /// The strongest identifier both sightings have decides: MAC, then NetBIOS name, then host name, then IP.
    /// Generic default names such as Android.local count as no name.
    /// </remarks>
    public static class DeviceIdentity
    {
        #region Variables

        /// <summary>
        /// Default names shared by whole product lines, without the local domain.
        /// </summary>
        private static readonly HashSet<string> GENERIC_NAMES = new(StringComparer.OrdinalIgnoreCase)
        {
            "android", "iphone", "ipad", "localhost", "espressif",
        };

        #endregion

        #region Methods

        /// <summary>
        /// Whether two sightings are the same device.
        /// </summary>
        /// <param name="first">One sighting.</param>
        /// <param name="second">The other.</param>
        /// <returns>True when the strongest shared identifier is equal.</returns>
        public static bool Matches(NetworkDevice first, NetworkDevice second)
        {
            return DecideIdentity(first, second) ?? (first.IpAddress == second.IpAddress);
        }

        /// <summary>
        /// Whether a sighting is a remembered device, without letting an address alone vouch for an identifiable device.
        /// </summary>
        /// <param name="known">The remembered device.</param>
        /// <param name="sighting">What a scan just found.</param>
        /// <returns>True when they are one device.</returns>
        /// <remarks>
        /// Another device that takes over a known device's address must not inherit its name and Known status.
        /// When the sighting's own names turn up later, the duplicate folds back into the known record.
        /// </remarks>
        public static bool IsTrustedMatch(NetworkDevice known, NetworkDevice sighting)
        {
            return DecideIdentity(known, sighting) ?? ((known.IpAddress == sighting.IpAddress) && !IsIdentifiable(known));
        }

        /// <summary>
        /// Whether nothing the two devices reveal says they are different.
        /// </summary>
        /// <param name="first">One device.</param>
        /// <param name="second">The other.</param>
        /// <returns>True when no MAC, name, certificate or maker disagrees.</returns>
        public static bool CouldBeSame(NetworkDevice first, NetworkDevice second)
        {
            return (DecideMac(first.MacAddress, second.MacAddress) != false)
                && (DecideOwnName(first, second) != false)
                && (Decide(first.CertThumbprint, second.CertThumbprint) != false)
                && (Decide(first.Vendor, second.Vendor) != false);
        }

        /// <summary>
        /// Decides by the strongest identifier both sightings have, ignoring the IP address.
        /// </summary>
        /// <param name="first">One sighting.</param>
        /// <param name="second">The other.</param>
        /// <returns>Whether they are one device, or null when no identifier decides.</returns>
        private static bool? DecideIdentity(NetworkDevice first, NetworkDevice second)
        {
            if (DecideMac(first.MacAddress, second.MacAddress) is bool byMac)
            {
                return byMac;
            }

            if (IsPrivateMacChange(first.MacAddress, second.MacAddress))
            {
                return DecideOwnName(first, second) ?? false;
            }

            return DecideName(first.NetBiosName, second.NetBiosName) ?? DecideName(first.HostName, second.HostName);
        }

        /// <summary>
        /// Whether two sightings share a device-specific identifier other than the IP address.
        /// </summary>
        /// <param name="first">One sighting.</param>
        /// <param name="second">The other.</param>
        /// <returns>True when a MAC, HTTPS certificate, mDNS, NetBIOS or host name is equal.</returns>
        /// <remarks>
        /// Note: firmware that ships one certificate on every unit would merge those devices.
        /// </remarks>
        public static bool MatchesStrongly(NetworkDevice first, NetworkDevice second)
        {
            return (Decide(first.MacAddress, second.MacAddress) == true)
                || (Decide(first.CertThumbprint, second.CertThumbprint) == true)
                || (DecideName(first.MdnsName, second.MdnsName) == true)
                || (DecideName(first.NetBiosName, second.NetBiosName) == true)
                || (DecideName(first.HostName, second.HostName) == true);
        }

        /// <summary>
        /// Whether a device has an identifier other than its IP address.
        /// </summary>
        /// <param name="device">The device.</param>
        /// <returns>True when it has a MAC, certificate or non-generic name.</returns>
        public static bool IsIdentifiable(NetworkDevice device)
        {
            return !string.IsNullOrWhiteSpace(device.MacAddress)
                || !string.IsNullOrWhiteSpace(device.CertThumbprint)
                || (OwnName(device.MdnsName) ?? OwnName(device.NetBiosName) ?? OwnName(device.HostName)) is not null;
        }

        /// <summary>
        /// Whether an older record is the same device seen on a new address.
        /// </summary>
        /// <param name="older">The remembered record.</param>
        /// <param name="newer">The device just found.</param>
        /// <returns>True when they are one device.</returns>
        public static bool IsSameDeviceMoved(NetworkDevice older, NetworkDevice newer)
        {
            if (DecideMac(older.MacAddress, newer.MacAddress) is bool byMac)
            {
                return byMac;
            }

            return !older.IsOnline && (IsPrivateMacChange(older.MacAddress, newer.MacAddress)
                ? DecideOwnName(older, newer) == true
                : MatchesStrongly(older, newer));
        }

        /// <summary>
        /// Whether a MAC is a locally administered (private) address.
        /// </summary>
        /// <param name="mac">The MAC address.</param>
        /// <returns>True for a private address.</returns>
        public static bool IsPrivateMac(string? mac)
        {
            return (mac is not null) && TryParseMac(mac, out byte[] bytes) && ((bytes[0] & 0x02) != 0);
        }

        /// <summary>
        /// Compares MACs, deferring when a private MAC may have rotated.
        /// </summary>
        /// <param name="first">The first sighting's MAC.</param>
        /// <param name="second">The second sighting's MAC.</param>
        /// <returns>Whether they are one device, or null when the MACs cannot say.</returns>
        private static bool? DecideMac(string? first, string? second)
        {
            return IsPrivateMacChange(first, second) ? null : Decide(first, second);
        }

        /// <summary>
        /// Whether both sightings have a MAC, they differ, and one of them is private.
        /// </summary>
        /// <param name="first">The first sighting's MAC.</param>
        /// <param name="second">The second sighting's MAC.</param>
        /// <returns>True when a private MAC may have rotated.</returns>
        private static bool IsPrivateMacChange(string? first, string? second)
        {
            return (Decide(first, second) == false) && (IsPrivateMac(first) || IsPrivateMac(second));
        }

        /// <summary>
        /// Compares device names, strongest first, skipping generic defaults.
        /// </summary>
        /// <param name="first">One sighting.</param>
        /// <param name="second">The other.</param>
        /// <returns>Whether they are one device, or null when they share no kind of name.</returns>
        private static bool? DecideOwnName(NetworkDevice first, NetworkDevice second)
        {
            return DecideName(first.MdnsName, second.MdnsName)
                ?? DecideName(first.NetBiosName, second.NetBiosName)
                ?? DecideName(first.HostName, second.HostName);
        }

        /// <summary>
        /// Whether two BSSIDs share the first five bytes, ignoring the locally administered bit.
        /// </summary>
        /// <param name="first">One BSSID.</param>
        /// <param name="second">The other.</param>
        /// <returns>True when they come from one router.</returns>
        public static bool IsSameRouter(string first, string second)
        {
            if (!TryParseMac(first, out byte[] a) || !TryParseMac(second, out byte[] b))
            {
                return false;
            }

            return ((a[0] | 0x02) == (b[0] | 0x02)) && a.AsSpan(1, 4).SequenceEqual(b.AsSpan(1, 4));
        }

        /// <summary>
        /// Reads a MAC address written with colons or dashes.
        /// </summary>
        /// <param name="text">The address.</param>
        /// <param name="bytes">Its six bytes.</param>
        /// <returns>True when it is a MAC address.</returns>
        private static bool TryParseMac(string text, out byte[] bytes)
        {
            string[] parts = text.Split(':', '-');

            bytes = new byte[6];

            if (parts.Length != 6)
            {
                return false;
            }

            for (var i = 0; i < 6; i++)
            {
                if (!byte.TryParse(parts[i], System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Compares two names, ignoring generic ones.
        /// </summary>
        /// <param name="first">The first sighting's name.</param>
        /// <param name="second">The second sighting's name.</param>
        /// <returns>Whether they are equal, or null when either is missing or generic.</returns>
        private static bool? DecideName(string? first, string? second)
        {
            return Decide(OwnName(first), OwnName(second));
        }

        /// <summary>
        /// Returns the name, or null when it is generic.
        /// </summary>
        /// <param name="name">The name as reported.</param>
        /// <returns>The name, or null.</returns>
        public static string? OwnName(string? name)
        {
            return GENERIC_NAMES.Contains(DeviceDescriber.ShortHostName(name) ?? string.Empty) ? null : name;
        }

        /// <summary>
        /// Compares two identifiers, when both are present.
        /// </summary>
        /// <param name="first">The first sighting's value.</param>
        /// <param name="second">The second sighting's value.</param>
        /// <returns>Whether they are equal, or null when either is missing.</returns>
        private static bool? Decide(string? first, string? second)
        {
            if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
            {
                return null;
            }

            return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks the matching rules against known cases in Debug builds.
        /// </summary>
        [Conditional("DEBUG")]
        public static void SelfCheck()
        {
            // Same router.
            Debug.Assert(IsSameRouter("A4:2B:B0:11:22:30", "a4:2b:b0:11:22:34"));
            Debug.Assert(IsSameRouter("A4:2B:B0:11:22:30", "A6:2B:B0:11:22:31"));

            // Different routers.
            Debug.Assert(!IsSameRouter("A4:2B:B0:11:22:30", "A4:2B:B0:11:98:30"));
            Debug.Assert(!IsSameRouter("A4:2B:B0:11:22:30", "not a mac"));

            // IP alone is not strong.
            Debug.Assert(!MatchesStrongly(new NetworkDevice { IpAddress = "192.168.1.5" }, new NetworkDevice { IpAddress = "192.168.1.5" }));
            Debug.Assert(MatchesStrongly(new NetworkDevice { MdnsName = "Anna's iPhone" }, new NetworkDevice { MdnsName = "anna's iphone" }));

            NetworkDevice phone = new() { IpAddress = "192.168.1.20", HostName = "galaxy-s24.lan" };

            Debug.Assert(Matches(phone, new NetworkDevice { IpAddress = "192.168.1.45", HostName = "GALAXY-S24.lan" }));
            Debug.Assert(!Matches(phone, new NetworkDevice { IpAddress = "192.168.1.20", HostName = "printer.lan" }));

            // No names: IP decides.
            Debug.Assert(Matches(
                new NetworkDevice { IpAddress = "192.168.1.9" },
                new NetworkDevice { IpAddress = "192.168.1.9" }));

            // MAC wins.
            Debug.Assert(!Matches(
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "tv", MacAddress = "A4:BB:CC:00:00:01" },
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "tv", MacAddress = "A4:BB:CC:00:00:02" }));

            // Moved by mDNS name, unless still online or MACs differ.
            Debug.Assert(IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.20", MdnsName = "Anna's iPhone" },
                new NetworkDevice { IpAddress = "192.168.1.47", MdnsName = "Anna's iPhone" }));

            Debug.Assert(!IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.20", MdnsName = "Anna's iPhone", IsOnline = true },
                new NetworkDevice { IpAddress = "192.168.1.47", MdnsName = "Anna's iPhone" }));
            Debug.Assert(!IsSameDeviceMoved(
                new NetworkDevice { HostName = "tv", MacAddress = "A4:BB:CC:00:00:01" },
                new NetworkDevice { HostName = "tv", MacAddress = "A4:BB:CC:00:00:02" }));

            // Rotated private MAC: name decides.
            Debug.Assert(Matches(
                new NetworkDevice { IpAddress = "192.168.1.8", MacAddress = "06:34:14:08:35:24", MdnsName = "Pixel 3" },
                new NetworkDevice { IpAddress = "192.168.1.12", MacAddress = "3A:6F:F4:E1:C9:F7", MdnsName = "Pixel 3" }));
            Debug.Assert(IsSameDeviceMoved(
                new NetworkDevice { MacAddress = "06:34:14:08:35:24", HostName = "galaxy-s24.lan" },
                new NetworkDevice { MacAddress = "3A:6F:F4:E1:C9:F7", HostName = "galaxy-s24.lan" }));
            Debug.Assert(!Matches(
                new NetworkDevice { IpAddress = "192.168.1.8", MacAddress = "06:34:14:08:35:24", HostName = "Android.local" },
                new NetworkDevice { IpAddress = "192.168.1.8", MacAddress = "3A:6F:F4:E1:C9:F7", HostName = "Android.local" }));

            Debug.Assert(!Matches(
                new NetworkDevice { IpAddress = "192.168.1.8", MacAddress = "A8:93:4A:E4:E7:B1" },
                new NetworkDevice { IpAddress = "192.168.1.8", MacAddress = "F4:70:18:C2:58:0B" }));
            Debug.Assert(IsPrivateMac("06:34:14:08:35:24") && !IsPrivateMac("A8:93:4A:E4:E7:B1"));

            // Certificate thumbprint.
            Debug.Assert(IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.65", CertThumbprint = "1D68FD3A" },
                new NetworkDevice { IpAddress = "192.168.1.70", CertThumbprint = "1d68fd3a" }));
            Debug.Assert(!IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.64", CertThumbprint = "950290B2" },
                new NetworkDevice { IpAddress = "192.168.1.70", CertThumbprint = "1D68FD3A" }));

            // Generic names.
            Debug.Assert(!Matches(
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "Android.local" },
                new NetworkDevice { IpAddress = "192.168.1.14", HostName = "android.local" }));
            Debug.Assert(!IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "Android.local" },
                new NetworkDevice { IpAddress = "192.168.1.14", HostName = "Android.local", MdnsName = "Pixel 8" }));
            Debug.Assert(!IsIdentifiable(new NetworkDevice { HostName = "iPhone.lan", NetBiosName = "localhost" }));
            Debug.Assert(Matches(
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "Android.local" },
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "Android.local" }));
            Debug.Assert(IsSameDeviceMoved(
                new NetworkDevice { IpAddress = "192.168.1.9", HostName = "Android.local", MdnsName = "MiTV-AXSO0" },
                new NetworkDevice { IpAddress = "192.168.1.14", HostName = "Android.local", MdnsName = "MiTV-AXSO0" }));
            Debug.Assert(IsIdentifiable(new NetworkDevice { HostName = "android-5f2c9e.lan" }));

            // One-sided name: IP decides.
            Debug.Assert(Matches(
                new NetworkDevice { IpAddress = "192.168.1.30", HostName = "nas.lan" },
                new NetworkDevice { IpAddress = "192.168.1.30" }));

            // An address alone does not vouch for an identifiable device, only for an anonymous one.
            Debug.Assert(!IsTrustedMatch(
                new NetworkDevice { IpAddress = "192.168.1.30", MdnsName = "Anna's iPhone" },
                new NetworkDevice { IpAddress = "192.168.1.30" }));
            Debug.Assert(IsTrustedMatch(
                new NetworkDevice { IpAddress = "192.168.1.30" },
                new NetworkDevice { IpAddress = "192.168.1.30" }));
            Debug.Assert(IsTrustedMatch(
                new NetworkDevice { IpAddress = "192.168.1.30", HostName = "nas.lan" },
                new NetworkDevice { IpAddress = "192.168.1.31", HostName = "NAS.lan" }));

            // Could be the same unless something disagrees.
            Debug.Assert(CouldBeSame(new NetworkDevice { IpAddress = "192.168.1.2" }, new NetworkDevice { IpAddress = "192.168.1.9" }));
            Debug.Assert(CouldBeSame(
                new NetworkDevice { MacAddress = "06:34:14:08:35:24" },
                new NetworkDevice { MacAddress = "3A:6F:F4:E1:C9:F7" }));
            Debug.Assert(!CouldBeSame(new NetworkDevice { MdnsName = "Pixel 3" }, new NetworkDevice { MdnsName = "Galaxy S24" }));
            Debug.Assert(!CouldBeSame(new NetworkDevice { Vendor = "Xiaomi" }, new NetworkDevice { Vendor = "Apple" }));
            Debug.Assert(!CouldBeSame(
                new NetworkDevice { MacAddress = "A4:BB:CC:00:00:01" },
                new NetworkDevice { MacAddress = "A4:BB:CC:00:00:02" }));
        }

        #endregion
    }
}
