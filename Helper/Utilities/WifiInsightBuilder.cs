using MauiWifiManager.Abstractions;
using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Models;
using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Builds Wi-Fi insights from a scan and the current connection.
    /// </summary>
    public static class WifiInsightBuilder
    {
        #region Variables

        /// <summary>
        /// Signal percentage below which the signal is weak.
        /// </summary>
        private const int WEAK_SIGNAL_PERCENT = 40;

        /// <summary>
        /// Minimum strength for a 5 or 6 GHz access point to be suggested.
        /// </summary>
        private const int USABLE_RSSI = -70;

        /// <summary>
        /// How much stronger another access point must be to be suggested.
        /// </summary>
        private const int STRONGER_AP_MARGIN_DB = 10;

        /// <summary>
        /// Minimum channel score to count as crowded.
        /// </summary>
        private const double CROWDED_SCORE = 2.0;

        /// <summary>
        /// Minimum score margin over the suggested channel to count as crowded.
        /// </summary>
        private const double CROWDED_MARGIN = 1.5;

        #endregion

        #region Methods

        /// <summary>
        /// Builds all applicable insights, most serious first.
        /// </summary>
        /// <param name="connection">The current connection.</param>
        /// <param name="networks">The latest scan.</param>
        /// <returns>The findings; empty when nothing needs attention.</returns>
        public static List<WifiInsight> Build(NetworkSnapshot connection, IReadOnlyList<NetworkData> networks)
        {
            List<WifiInsight> insights = [];

            if ((connection.ConnectionType != NetworkConnectionType.WiFi) || (connection.Ssid is not string ssid))
            {
                return insights;
            }

            IReadOnlyCollection<string> family = ChannelPlanner.OwnFamilies(ssid, connection.Bssid, networks);
            SecurityLevel security = WifiSecurity.Classify(connection.Security);

            AddWeakSecurity(insights, ssid, security, connection.Security);
            AddLegacyWpa(insights, ssid, connection.Security);
            AddWps(insights, ssid, connection.Security);
            AddLookAlike(insights, ssid, security, networks);
            AddCrowded(insights, connection, networks, family);
            AddOtherBand(insights, connection, networks, family);
            AddStrongerAccessPoint(insights, connection, networks, ssid);
            AddWeakSignal(insights, connection);
            AddOldStandard(insights, connection);

            return insights.OrderByDescending(insight => Severity(insight.Level)).ToList();
        }

        /// <summary>
        /// Adds an insight when the network is open, WEP or WPA.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="ssid">The connected network name.</param>
        /// <param name="security">Its protection.</param>
        /// <param name="securityText">The platform's security text.</param>
        private static void AddWeakSecurity(List<WifiInsight> insights, string ssid, SecurityLevel security, string? securityText)
        {
            if (!WifiSecurity.IsWeak(security))
            {
                return;
            }

            insights.Add(new WifiInsight(
                StatusLevel.Bad,
                MaterialIcon.LOCK,
                AppResources.InsightWeakSecurityTitle,
                NetworkFormat.Text(AppResources.InsightWeakSecurityBody, ssid, WifiSecurity.Describe(securityText))));
        }

        /// <summary>
        /// Adds an insight when WPA2 or WPA3 still allows WPA or TKIP.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="ssid">The connected network name.</param>
        /// <param name="securityText">The platform's security text.</param>
        private static void AddLegacyWpa(List<WifiInsight> insights, string ssid, string? securityText)
        {
            if (WifiSecurity.AllowsLegacyWpa(securityText))
            {
                insights.Add(new WifiInsight(
                    StatusLevel.Fair,
                    MaterialIcon.LOCK,
                    AppResources.InsightLegacyWpaTitle,
                    NetworkFormat.Text(AppResources.InsightLegacyWpaBody, ssid)));
            }
        }

        /// <summary>
        /// Adds an insight when WPS is enabled.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="ssid">The connected network name.</param>
        /// <param name="securityText">The platform's security text.</param>
        private static void AddWps(List<WifiInsight> insights, string ssid, string? securityText)
        {
            if (WifiSecurity.HasWps(securityText))
            {
                insights.Add(new WifiInsight(
                    StatusLevel.Fair,
                    MaterialIcon.WARNING,
                    AppResources.InsightWpsTitle,
                    NetworkFormat.Text(AppResources.InsightWpsBody, ssid)));
            }
        }

        /// <summary>
        /// Adds an insight when a network with the same name has weaker security.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="ssid">The connected network name.</param>
        /// <param name="security">Its protection.</param>
        /// <param name="networks">The latest scan.</param>
        private static void AddLookAlike(List<WifiInsight> insights, string ssid, SecurityLevel security, IReadOnlyList<NetworkData> networks)
        {
            if (security == SecurityLevel.Unknown)
            {
                return;
            }

            bool hasLookAlike = networks.Any(network =>
                string.Equals(network.Ssid, ssid, StringComparison.Ordinal)
                && (WifiSecurity.Classify(network.SecurityType?.ToString()) is SecurityLevel other)
                && (other != SecurityLevel.Unknown)
                && (other < security));

            if (hasLookAlike)
            {
                insights.Add(new WifiInsight(
                    StatusLevel.Bad,
                    MaterialIcon.WARNING,
                    AppResources.InsightLookAlikeTitle,
                    NetworkFormat.Text(AppResources.InsightLookAlikeBody, ssid)));
            }
        }

        /// <summary>
        /// Adds an insight when the current channel is much more crowded than the quietest one.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="connection">The current connection.</param>
        /// <param name="networks">The latest scan.</param>
        /// <param name="family">Own network families.</param>
        private static void AddCrowded(List<WifiInsight> insights, NetworkSnapshot connection, IReadOnlyList<NetworkData> networks, IReadOnlyCollection<string> family)
        {
            if (connection.Channel is not int channel)
            {
                return;
            }

            ChannelScore own = ChannelPlanner.Score(networks, connection.Band, channel, family);
            ChannelScore? quietest = ChannelPlanner.Quietest(networks, connection.Band, family);

            if ((quietest is null)
                || (quietest.Channel == channel)
                || (own.Score < CROWDED_SCORE)
                || (own.Score < quietest.Score + CROWDED_MARGIN))
            {
                return;
            }

            insights.Add(new WifiInsight(
                StatusLevel.Poor,
                MaterialIcon.ROUTER,
                NetworkFormat.Text(AppResources.InsightCrowdedTitle, channel),
                NetworkFormat.Text(AppResources.InsightCrowdedBody, own.Overlapping, quietest.Channel, quietest.Overlapping),
                InsightAction.OpenChannels,
                AppResources.ActionSeeChannels));
        }

        /// <summary>
        /// Adds an insight when on 2.4 GHz and a usable 5 or 6 GHz network is available.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="connection">The current connection.</param>
        /// <param name="networks">The latest scan.</param>
        /// <param name="family">Own network families.</param>
        private static void AddOtherBand(List<WifiInsight> insights, NetworkSnapshot connection, IReadOnlyList<NetworkData> networks, IReadOnlyCollection<string> family)
        {
            if (connection.Band != WifiFrequencyBand.Band2_4GHz)
            {
                return;
            }

            NetworkData? faster = networks
                .Where(network => (network.FrequencyBand is WifiFrequencyBand.Band5GHz or WifiFrequencyBand.Band6GHz)
                    && ChannelPlanner.IsOwn(network, family)
                    && (network.RssiDbm >= USABLE_RSSI))
                .OrderByDescending(network => network.RssiDbm)
                .FirstOrDefault();

            if (faster is null)
            {
                return;
            }

            insights.Add(new WifiInsight(
                StatusLevel.Fair,
                MaterialIcon.WIFI,
                NetworkFormat.Text(AppResources.InsightOtherBandTitle, NetworkFormat.Band(faster.FrequencyBand)),
                NetworkFormat.Text(AppResources.InsightOtherBandBody, faster.Ssid, NetworkFormat.Band(faster.FrequencyBand)),
                InsightAction.OpenWifiSettings,
                AppResources.ActionOpenWifiSettings));
        }

        /// <summary>
        /// Adds an insight when another access point of the network is much stronger.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="connection">The current connection.</param>
        /// <param name="networks">The latest scan.</param>
        /// <param name="ssid">The connected network name.</param>
        private static void AddStrongerAccessPoint(List<WifiInsight> insights, NetworkSnapshot connection, IReadOnlyList<NetworkData> networks, string ssid)
        {
            if (connection.Bssid is not string bssid)
            {
                return;
            }

            List<NetworkData> mine = networks.Where(network => string.Equals(network.Ssid, ssid, StringComparison.Ordinal)).ToList();
            int? current = mine
                .FirstOrDefault(network => string.Equals(NetworkFormat.Bssid(network.Bssid), bssid, StringComparison.OrdinalIgnoreCase))?
                .RssiDbm;
            int? strongest = mine
                .Where(network => !string.Equals(NetworkFormat.Bssid(network.Bssid), bssid, StringComparison.OrdinalIgnoreCase))
                .Max(network => network.RssiDbm);

            if ((current is int now) && (strongest is int best) && (best - now >= STRONGER_AP_MARGIN_DB))
            {
                insights.Add(new WifiInsight(
                    StatusLevel.Fair,
                    MaterialIcon.ROUTER,
                    AppResources.InsightStrongerApTitle,
                    NetworkFormat.Text(AppResources.InsightStrongerApBody, best - now),
                    InsightAction.OpenWifiSettings,
                    AppResources.ActionOpenWifiSettings));
            }
        }

        /// <summary>
        /// Adds an insight when the signal is weak.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="connection">The current connection.</param>
        private static void AddWeakSignal(List<WifiInsight> insights, NetworkSnapshot connection)
        {
            if (connection.SignalPercent is not int percent || percent >= WEAK_SIGNAL_PERCENT)
            {
                return;
            }

            insights.Add(new WifiInsight(
                StatusLevel.Poor,
                MaterialIcon.WIFI,
                AppResources.InsightWeakSignalTitle,
                NetworkFormat.Text(AppResources.InsightWeakSignalBody, percent),
                InsightAction.OpenSignalWalk,
                AppResources.ActionStartSignalWalk));
        }

        /// <summary>
        /// Adds an insight when the router is Wi-Fi 4 or older.
        /// </summary>
        /// <param name="insights">The findings so far.</param>
        /// <param name="connection">The current connection.</param>
        private static void AddOldStandard(List<WifiInsight> insights, NetworkSnapshot connection)
        {
            if (connection.Standard is not (WifiStandard.Legacy or WifiStandard.Ieee80211n))
            {
                return;
            }

            insights.Add(new WifiInsight(
                StatusLevel.Fair,
                MaterialIcon.SPEED,
                AppResources.InsightOldStandardTitle,
                NetworkFormat.Text(AppResources.InsightOldStandardBody, NetworkFormat.Standard(connection.Standard))));
        }

        /// <summary>
        /// Returns a severity rank for a status level.
        /// </summary>
        /// <param name="level">The level.</param>
        /// <returns>A number; higher is more serious.</returns>
        private static int Severity(StatusLevel level)
        {
            return level switch
            {
                StatusLevel.Bad => 3,
                StatusLevel.Poor => 2,
                StatusLevel.Fair => 1,
                _ => 0,
            };
        }

        #endregion
    }
}
