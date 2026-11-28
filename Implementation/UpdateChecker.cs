using System.Net.Http.Json;
using System.Text.Json.Serialization;
using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Checks the app's store for a newer version and opens its store page.
    /// </summary>
    public sealed class UpdateChecker
    {
        #region Variables

        private const string DISMISSED_KEY = "update.dismissed";
        private const string APP_ID = "com.exendahal.pingmynetwork";

        private Uri? _StorePage;
        private Task<bool>? _Check;

        #endregion

        #region Properties

        /// <summary>
        /// The newer version's number, or an empty string when the store does not give one.
        /// </summary>
        public string Version { get; private set; } = string.Empty;

        /// <summary>
        /// The store's name, for the banner.
        /// </summary>
        public static string StoreName =>
            OperatingSystem.IsAndroid() ? AppResources.StoreGooglePlay
            : OperatingSystem.IsWindows() ? AppResources.StoreMicrosoft
            : AppResources.StoreApple;

        #endregion

        #region Methods

        /// <summary>
        /// Checks once per session whether an update the user has not dismissed is available.
        /// </summary>
        /// <returns>True when the banner should show.</returns>
        public Task<bool> CheckAsync()
        {
            return _Check ??= CheckCoreAsync();
        }

        /// <summary>
        /// Opens the app's page in the store.
        /// </summary>
        /// <returns>A task that completes once handed over.</returns>
        public async Task OpenStoreAsync()
        {
            if (_StorePage is not null)
            {
                await Launcher.Default.OpenAsync(_StorePage);
            }
        }

        /// <summary>
        /// Hides the banner until a later version than this one comes out.
        /// </summary>
        public void Dismiss()
        {
            Preferences.Default.Set(DISMISSED_KEY, Version);
        }

        /// <summary>
        /// Runs the store query and drops a version the user already dismissed.
        /// </summary>
        /// <returns>True when an update should be offered.</returns>
        private async Task<bool> CheckCoreAsync()
        {
            try
            {
                string? version = await QueryStoreAsync();

                if ((version is null) || (Preferences.Default.Get(DISMISSED_KEY, (string?)null) == version))
                {
                    return false;
                }

                Version = version;

                return true;
            }
            catch (Exception exception)
            {
                // Offline, or not installed from a store: no banner.
                System.Diagnostics.Debug.WriteLine($"Update check failed: {exception.Message}");

                return false;
            }
        }

#if ANDROID
        /// <summary>
        /// Asks Google Play for an update.
        /// </summary>
        /// <returns>The available version code, or null when there is no update.</returns>
        private async Task<string?> QueryStoreAsync()
        {
            Xamarin.Google.Android.Play.Core.AppUpdate.IAppUpdateManager manager =
                Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateManagerFactory.Create(Platform.AppContext);
            Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateInfo info =
                await Android.Gms.Extensions.TasksExtensions.AsAsync<Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateInfo>(manager.GetAppUpdateInfo());

            _StorePage = new Uri($"market://details?id={APP_ID}");

            return info.UpdateAvailability() == Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.UpdateAvailability.UpdateAvailable
                ? info.AvailableVersionCode().ToString()
                : null;
        }
#elif WINDOWS
        /// <summary>
        /// Asks the Microsoft Store for an update. Only the packaged Store build has an identity to ask with.
        /// </summary>
        /// <returns>The available package version, or null when there is no update.</returns>
        private async Task<string?> QueryStoreAsync()
        {
            Windows.ApplicationModel.Package package;

            try
            {
                package = Windows.ApplicationModel.Package.Current;
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            IReadOnlyList<Windows.Services.Store.StorePackageUpdate> updates =
                await Windows.Services.Store.StoreContext.GetDefault().GetAppAndOptionalStorePackageUpdatesAsync();

            if (updates.Count == 0)
            {
                return null;
            }

            Windows.ApplicationModel.PackageVersion version = updates[0].Package.Id.Version;

            _StorePage = new Uri($"ms-windows-store://pdp/?PFN={package.Id.FamilyName}");

            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
#else
        /// <summary>
        /// Asks the App Store for the latest version and compares it with this one.
        /// </summary>
        /// <returns>The newer version, or null when this one is current or the app is not listed.</returns>
        private async Task<string?> QueryStoreAsync()
        {
            using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) };
            LookupResponse? response = await client.GetFromJsonAsync(
                $"https://itunes.apple.com/lookup?bundleId={APP_ID}",
                UpdateJsonContext.Default.LookupResponse);
            LookupResult? latest = response?.Results.FirstOrDefault();

            if ((latest is null)
                || !System.Version.TryParse(latest.Version, out Version? store)
                || !System.Version.TryParse(AppInfo.Current.VersionString, out Version? current)
                || (store <= current))
            {
                return null;
            }

            _StorePage = new Uri(latest.TrackViewUrl);

            return latest.Version;
        }
#endif

        #endregion
    }

    /// <summary>
    /// The App Store lookup API's answer.
    /// </summary>
    /// <param name="Results">The matching apps.</param>
    internal sealed record LookupResponse([property: JsonPropertyName("results")] List<LookupResult> Results);

    /// <summary>
    /// One app in the App Store lookup answer.
    /// </summary>
    /// <param name="Version">Its latest version.</param>
    /// <param name="TrackViewUrl">Its store page.</param>
    internal sealed record LookupResult(
        [property: JsonPropertyName("version")] string Version,
        [property: JsonPropertyName("trackViewUrl")] string TrackViewUrl);

    /// <summary>
    /// Source-generated JSON metadata for the lookup answer, so it works with trimming.
    /// </summary>
    [JsonSerializable(typeof(LookupResponse))]
    internal sealed partial class UpdateJsonContext : JsonSerializerContext
    {
    }
}
