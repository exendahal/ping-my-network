namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// External links the app opens.
    /// </summary>
    public static class PlatformLinks
    {
        #region Properties

        /// <summary>
        /// The platform's plain-HTTP captive portal probe, which triggers the portal sign-in page.
        /// </summary>
        public static Uri SignInProbe =>
            OperatingSystem.IsWindows() ? new Uri("http://www.msftconnecttest.com/redirect")
            : OperatingSystem.IsAndroid() ? new Uri("http://connectivitycheck.gstatic.com/generate_204")
            : new Uri("http://captive.apple.com");

        /// <summary>
        /// The Windows location privacy settings page.
        /// </summary>
        public static Uri WindowsLocationSettings { get; } = new("ms-settings:privacy-location");

        /// <summary>
        /// The GitHub new issue page.
        /// </summary>
        public const string NEW_ISSUE_URL = "https://github.com/exendahal/ping-my-network/issues/new";

        /// <summary>
        /// Builds a prefilled new GitHub issue link.
        /// </summary>
        /// <param name="label">The issue label.</param>
        /// <param name="body">The text to start the issue with.</param>
        /// <returns>The page that opens the issue.</returns>
        public static Uri NewIssue(string label, string body)
        {
            return new Uri($"{NEW_ISSUE_URL}?labels={Uri.EscapeDataString(label)}&body={Uri.EscapeDataString(body)}");
        }

        #endregion
    }
}
