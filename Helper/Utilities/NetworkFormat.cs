using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using MauiWifiManager.Abstractions;
using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Formats network values for display.
    /// </summary>
    public static partial class NetworkFormat
    {
        #region Variables

        /// <summary>
        /// Signal at or above this is Excellent.
        /// </summary>
        private const int EXCELLENT_PERCENT = 80;

        /// <summary>
        /// Signal at or above this is Good. Roughly -70 dBm.
        /// </summary>
        private const int GOOD_PERCENT = 60;

        /// <summary>
        /// Signal at or above this is Fair. Roughly -80 dBm.
        /// </summary>
        private const int FAIR_PERCENT = 40;

        /// <summary>
        /// Router latency at or under this is Good.
        /// </summary>
        private const double GOOD_LATENCY_MS = 20;

        /// <summary>
        /// Router latency at or under this is Fair.
        /// </summary>
        private const double FAIR_LATENCY_MS = 60;

        #endregion

        #region Methods

        /// <summary>
        /// Formats a packed IPv4 address with the first octet in the lowest byte.
        /// </summary>
        /// <param name="address">The packed address.</param>
        /// <returns>Dotted notation, or null for 0.</returns>
        public static string? Ipv4(int address)
        {
            if (address == 0)
            {
                return null;
            }

            return new IPAddress(BitConverter.GetBytes(address)).ToString();
        }

        /// <summary>
        /// Returns the BSSID only when it is a real MAC address.
        /// </summary>
        /// <remarks>
        /// Windows reports the adapter id in this field.
        /// </remarks>
        /// <param name="bssid">The reported BSSID.</param>
        /// <returns>The MAC address in upper case, or null.</returns>
        public static string? Bssid(object? bssid)
        {
            string? text = bssid?.ToString();

            // Android returns a placeholder without location access.
            if (string.IsNullOrWhiteSpace(text) || !MacPattern().IsMatch(text) || (text == "02:00:00:00:00:00"))
            {
                return null;
            }

            return text.ToUpperInvariant();
        }

        /// <summary>
        /// Returns signal quality as a percentage.
        /// </summary>
        /// <param name="rssiDbm">Raw strength, when known.</param>
        /// <param name="signalBars">Signal bars from 0 to 5, as reported on Windows.</param>
        /// <returns>0 to 100, or null when neither is known.</returns>
        public static int? SignalPercent(int? rssiDbm, object? signalBars)
        {
            if (rssiDbm is int rssi && rssi < 0)
            {
                return WifiSignal.GetSignalPercentage(rssi);
            }

            if (signalBars is not null
                && int.TryParse(signalBars.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int bars))
            {
                return Math.Clamp(bars * 20, 0, 100);
            }

            return null;
        }

        /// <summary>
        /// Returns the status level for a signal percentage.
        /// </summary>
        /// <param name="percent">Signal from 0 to 100.</param>
        /// <returns>Good, Fair, Poor or Bad.</returns>
        public static StatusLevel SignalLevel(int percent)
        {
            if (percent >= GOOD_PERCENT)
            {
                return StatusLevel.Good;
            }

            if (percent >= FAIR_PERCENT)
            {
                return StatusLevel.Fair;
            }

            return percent >= FAIR_PERCENT / 2 ? StatusLevel.Poor : StatusLevel.Bad;
        }

        /// <summary>
        /// Returns a word describing a signal percentage.
        /// </summary>
        /// <param name="percent">Signal from 0 to 100.</param>
        /// <returns>Excellent, Good, Fair or Weak.</returns>
        public static string SignalWord(int percent)
        {
            if (percent >= EXCELLENT_PERCENT)
            {
                return AppResources.SignalExcellent;
            }

            if (percent >= GOOD_PERCENT)
            {
                return AppResources.SignalGood;
            }

            return percent >= FAIR_PERCENT ? AppResources.SignalFair : AppResources.SignalWeak;
        }

        /// <summary>
        /// Returns the status level for a router round trip.
        /// </summary>
        /// <param name="milliseconds">Average round trip.</param>
        /// <returns>Good, Fair or Poor.</returns>
        public static StatusLevel LatencyLevel(double milliseconds)
        {
            if (milliseconds <= GOOD_LATENCY_MS)
            {
                return StatusLevel.Good;
            }

            return milliseconds <= FAIR_LATENCY_MS ? StatusLevel.Fair : StatusLevel.Poor;
        }

        /// <summary>
        /// Formats a round trip time.
        /// </summary>
        /// <param name="milliseconds">The round trip.</param>
        /// <returns>For example "12 ms", or "&lt; 1 ms".</returns>
        public static string Latency(double milliseconds)
        {
            // Ping reports whole milliseconds, so a LAN reply reads 0.
            return milliseconds < 1 ? AppResources.LatencyUnderOne : Text(AppResources.LatencyFormat, milliseconds);
        }

        /// <summary>
        /// Returns the name of a radio band.
        /// </summary>
        /// <param name="band">The band.</param>
        /// <returns>For example "5 GHz", or null when unknown.</returns>
        public static string? Band(WifiFrequencyBand band)
        {
            return band switch
            {
                WifiFrequencyBand.Band2_4GHz => AppResources.Band24,
                WifiFrequencyBand.Band5GHz => AppResources.Band5,
                WifiFrequencyBand.Band6GHz => AppResources.Band6,
                _ => null,
            };
        }

        /// <summary>
        /// Returns the marketing name of a Wi-Fi standard.
        /// </summary>
        /// <param name="standard">The standard.</param>
        /// <returns>For example "Wi-Fi 6 (802.11ax)", or null when unknown.</returns>
        public static string? Standard(WifiStandard standard)
        {
            return standard switch
            {
                WifiStandard.Legacy => AppResources.StandardLegacy,
                WifiStandard.Ieee80211n => AppResources.Standard4,
                WifiStandard.Ieee80211ac => AppResources.Standard5,
                WifiStandard.Ieee80211ax => AppResources.Standard6,
                WifiStandard.Ieee80211ad => AppResources.StandardAd,
                WifiStandard.Ieee80211be => AppResources.Standard7,
                _ => null,
            };
        }

        /// <summary>
        /// Returns the short name of a Wi-Fi standard.
        /// </summary>
        /// <param name="standard">The standard.</param>
        /// <returns>For example "Wi-Fi 6", or null when unknown.</returns>
        public static string? StandardShort(WifiStandard standard)
        {
            return standard switch
            {
                WifiStandard.Legacy => AppResources.StandardShortLegacy,
                WifiStandard.Ieee80211n => Text(AppResources.StandardShortFormat, 4),
                WifiStandard.Ieee80211ac => Text(AppResources.StandardShortFormat, 5),
                WifiStandard.Ieee80211ax => Text(AppResources.StandardShortFormat, 6),
                WifiStandard.Ieee80211be => Text(AppResources.StandardShortFormat, 7),
                WifiStandard.Ieee80211ad => AppResources.StandardAd,
                _ => null,
            };
        }

        /// <summary>
        /// Returns the name of a connection type.
        /// </summary>
        /// <param name="type">The transport.</param>
        /// <returns>Wi-Fi, Ethernet, Mobile data or Unknown.</returns>
        public static string ConnectionType(NetworkConnectionType type)
        {
            return type switch
            {
                NetworkConnectionType.WiFi => AppResources.ConnectionWifi,
                NetworkConnectionType.Ethernet => AppResources.ConnectionEthernet,
                NetworkConnectionType.Cellular => AppResources.ConnectionCellular,
                _ => AppResources.ConnectionUnknown,
            };
        }

        /// <summary>
        /// Formats a resource pattern with the current culture.
        /// </summary>
        /// <param name="format">The pattern from AppResources.</param>
        /// <param name="args">Values for its placeholders.</param>
        /// <returns>The formatted text.</returns>
        public static string Text(string format, params object?[] args)
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }

        /// <summary>
        /// Formats a count of overlapping networks.
        /// </summary>
        /// <param name="count">How many.</param>
        /// <returns>The phrase.</returns>
        public static string Overlapping(int count)
        {
            return count switch
            {
                0 => AppResources.OverlapNone,
                1 => AppResources.OverlapOne,
                _ => Text(AppResources.OverlapManyFormat, count),
            };
        }

        /// <summary>
        /// Removes legal suffixes from a provider's company name.
        /// </summary>
        /// <param name="organization">The name from the address registry.</param>
        /// <returns>The short name, or null.</returns>
        public static string? Provider(string? organization)
        {
            if (string.IsNullOrWhiteSpace(organization))
            {
                return null;
            }

            string name = CompanySuffix().Replace(organization.Trim(), string.Empty).Trim().TrimEnd(',', '.').Trim();

            return name.Length > 0 ? name : organization.Trim();
        }

        /// <summary>
        /// Lowercases a label's first letter for use mid-sentence, leaving acronyms such as IP alone.
        /// </summary>
        /// <param name="label">The label, e.g. "Network name".</param>
        /// <returns>The label as it reads inside a sentence.</returns>
        public static string InSentence(string label)
        {
            if ((label.Length == 0) || ((label.Length > 1) && char.IsUpper(label[1])))
            {
                return label;
            }

            return char.ToLower(label[0], CultureInfo.CurrentCulture) + label[1..];
        }

        /// <summary>
        /// Checks the formatting rules against known cases in Debug builds.
        /// </summary>
        [Conditional("DEBUG")]
        public static void SelfCheck()
        {
            Debug.Assert(InSentence("IP address") == "IP address");
            Debug.Assert(InSentence("Network name") == "network name");
            Debug.Assert(InSentence("Access point (BSSID)") == "access point (BSSID)");
            Debug.Assert(InSentence(string.Empty) == string.Empty);

            Debug.Assert(Provider("WorldLink Communications Pvt. Ltd.") == "WorldLink Communications");
            Debug.Assert(Provider("Comcast Cable Communications, LLC") == "Comcast Cable Communications");
            Debug.Assert(Provider("Deutsche Telekom AG") == "Deutsche Telekom");
            Debug.Assert(Provider("Google LLC") == "Google");
            Debug.Assert(Provider("Ltd") == "Ltd");
            Debug.Assert(Provider(" ") is null);
        }

        /// <summary>
        /// Matches legal suffixes of company names.
        /// </summary>
        /// <returns>The compiled pattern.</returns>
        [GeneratedRegex(@"[,\s]+(pvt\.?\s*ltd\.?|private limited|pty\.?\s*ltd\.?|ltd\.?|limited|llc|inc\.?|corp\.?|corporation|gmbh|ag|s\.?a\.?|b\.?v\.?|plc)$", RegexOptions.IgnoreCase)]
        private static partial Regex CompanySuffix();

        /// <summary>
        /// Matches a MAC address written with colons or dashes.
        /// </summary>
        /// <returns>The compiled pattern.</returns>
        [GeneratedRegex("^([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}$")]
        private static partial Regex MacPattern();

        #endregion
    }
}
