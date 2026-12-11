namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Shell route names.
    /// </summary>
    public static class Routes
    {
        #region Variables

        public const string HOME = "home";
        public const string DEVICES = "devices";
        public const string WIFI = "wifi";
        public const string TOOLS = "tools";

        /// <summary>
        /// Pushed on top of Home.
        /// </summary>
        public const string NETWORK_DETAILS = "details";

        /// <summary>
        /// Device details page; takes the device id as "id".
        /// </summary>
        public const string DEVICE_DETAILS = "device";

        /// <summary>
        /// Pushed on top of Home.
        /// </summary>
        public const string SETTINGS = "settings";

        /// <summary>
        /// Pushed on top of Home.
        /// </summary>
        public const string PERMISSIONS = "permissions";

        /// <summary>
        /// Tool pages, pushed on top of Tools.
        /// </summary>
        public const string TOOL_PING = "ping";

        /// <summary>
        /// Ping, started on arrival.
        /// </summary>
        public const string TOOL_PING_START = TOOL_PING + "?start=true";
        public const string TOOL_TRACEROUTE = "traceroute";
        public const string TOOL_DNS = "dns";
        public const string TOOL_PORTS = "ports";
        public const string TOOL_SPEED = "speedtest";
        public const string TOOL_WAKE = "wake";
        public const string TOOL_SUBNET = "subnet";

        /// <summary>
        /// The top-level tabs in order.
        /// </summary>
        public static readonly IReadOnlyList<string> TABS = [HOME, DEVICES, WIFI, TOOLS];

        #endregion
    }
}
