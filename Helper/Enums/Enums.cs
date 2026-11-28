namespace PingMyNetwork.Helper.Enums
{
    /// <summary>
    /// How good a reading is, in the same order as the StatusPalette colours.
    /// </summary>
    public enum StatusLevel
    {
        Good = 0,
        Fair = 1,
        Poor = 2,
        Bad = 3,
        Notice = 4,
    }

    /// <summary>
    /// Whether this device can reach the internet.
    /// </summary>
    public enum ConnectionStatus
    {
        Checking,
        Online,
        CaptivePortal,
        NoInternet,
        Offline,
        WifiOff,
    }

    /// <summary>
    /// Window width classes for responsive layout.
    /// </summary>
    public enum LayoutWidth
    {
        Compact,
        Medium,
        Expanded,
        Large,
    }

    /// <summary>
    /// The kind of a device on the network.
    /// </summary>
    public enum DeviceKind
    {
        Unknown = 0,
        Router,
        Computer,
        Phone,
        Tablet,
        Tv,
        Speaker,
        Printer,
        Camera,
        Storage,
        GameConsole,
        SmartHome,
    }

    /// <summary>
    /// Which devices the list shows.
    /// </summary>
    public enum DeviceFilter
    {
        All,
        Online,
        Unknown,
        New,
    }

    /// <summary>
    /// The sections of the Wi-Fi analyzer.
    /// </summary>
    public enum WifiSection
    {
        Insights,
        SignalWalk,
        Channels,
        Networks,
    }

    /// <summary>
    /// How well a Wi-Fi network is protected, weakest first.
    /// </summary>
    public enum SecurityLevel
    {
        Unknown,
        Open,
        Wep,
        Wpa,
        Wpa2,
        Wpa3,
    }

    /// <summary>
    /// What an insight's action button does.
    /// </summary>
    public enum InsightAction
    {
        None,
        OpenChannels,
        OpenSignalWalk,
        OpenWifiSettings,
    }

    /// <summary>
    /// How the device list is ordered.
    /// </summary>
    public enum DeviceSort
    {
        Address,
        Name,
        LastSeen,
    }

    /// <summary>
    /// What keeps the app from reading the Wi-Fi name.
    /// </summary>
    public enum LocationProblem
    {
        None,
        PermissionMissing,
        ServicesOff,
    }

    /// <summary>
    /// The app's colour scheme, as picked in Settings.
    /// </summary>
    public enum ThemeChoice
    {
        System,
        Light,
        Dark,
    }
}
