using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Checks and requests the location access needed to read the Wi-Fi name.
    /// </summary>
    /// <remarks>
    /// Android and iOS also need location services switched on, even with the permission granted.
    /// </remarks>
    public static class LocationAccess
    {
        #region Variables

        private static bool _IsWatching;

#if WINDOWS
        /// <summary>
        /// Whether Wi-Fi access was allowed at the last check.
        /// </summary>
        private static bool? _WasAllowed;
#endif

        #endregion

        #region Events

        /// <summary>
        /// Raised on any thread when location services or location access change.
        /// </summary>
        public static event EventHandler? Changed;

        #endregion

        #region Methods

        /// <summary>
        /// Starts listening for location changes.
        /// </summary>
        /// <remarks>
        /// Windows has no change event, so access is rechecked when the window is activated.
        /// </remarks>
        /// <param name="window">The app's window.</param>
        public static void Watch(Window window)
        {
            if (_IsWatching)
            {
                return;
            }

            _IsWatching = true;

#if ANDROID
            Android.Content.IntentFilter filter = new(Android.Locations.LocationManager.ModeChangedAction);
            ModeReceiver receiver = new();

            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                Platform.AppContext.RegisterReceiver(receiver, filter, Android.Content.ReceiverFlags.NotExported);
            }
            else
            {
                Platform.AppContext.RegisterReceiver(receiver, filter);
            }
#elif WINDOWS
            window.Activated += async (_, _) =>
            {
                bool isAllowed = await Windows.Devices.WiFi.WiFiAdapter.RequestAccessAsync() == Windows.Devices.WiFi.WiFiAccessStatus.Allowed;
                bool isChanged = (_WasAllowed is bool was) && (was != isAllowed);

                _WasAllowed = isAllowed;

                if (isChanged)
                {
                    Changed?.Invoke(null, EventArgs.Empty);
                }
            };
#endif
        }

        /// <summary>
        /// Returns what prevents reading the Wi-Fi name.
        /// </summary>
        /// <returns>The problem, or None.</returns>
        public static async Task<LocationProblem> CheckAsync()
        {
            if (!(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsWindows()))
            {
                return LocationProblem.None;
            }

            // Windows desktop apps have no runtime prompt.
            if (OperatingSystem.IsWindows())
            {
                return LocationProblem.PermissionMissing;
            }

            PermissionStatus status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

            if (status != PermissionStatus.Granted)
            {
                return LocationProblem.PermissionMissing;
            }

            return IsServiceOn() ? LocationProblem.None : LocationProblem.ServicesOff;
        }

        /// <summary>
        /// Whether device location services are switched on.
        /// </summary>
        /// <returns>True when on, or on platforms without such a switch.</returns>
        public static bool IsServiceOn()
        {
#if ANDROID
            if (Platform.AppContext.GetSystemService(Android.Content.Context.LocationService) is not Android.Locations.LocationManager manager)
            {
                return true;
            }

            return OperatingSystem.IsAndroidVersionAtLeast(28)
                ? manager.IsLocationEnabled
                : manager.IsProviderEnabled(Android.Locations.LocationManager.GpsProvider)
                    || manager.IsProviderEnabled(Android.Locations.LocationManager.NetworkProvider);
#elif IOS || MACCATALYST
            return CoreLocation.CLLocationManager.LocationServicesEnabled;
#else
            return true;
#endif
        }

        /// <summary>
        /// Opens the system page where location services are switched on.
        /// </summary>
        /// <returns>A task that completes once the page is opened.</returns>
        public static async Task OpenServiceSettingsAsync()
        {
#if ANDROID
            Android.Content.Intent intent = new(Android.Provider.Settings.ActionLocationSourceSettings);

            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Platform.AppContext.StartActivity(intent);
            await Task.CompletedTask;
#elif WINDOWS
            await Launcher.Default.OpenAsync(PlatformLinks.WindowsLocationSettings);
#else
            // iOS cannot open the Location Services page directly.
            AppInfo.Current.ShowSettingsUI();
            await Task.CompletedTask;
#endif
        }

        /// <summary>
        /// Requests location access, opening app settings when the prompt is blocked.
        /// </summary>
        /// <returns>True once granted.</returns>
        public static async Task<bool> RequestAsync()
        {
            if (OperatingSystem.IsWindows())
            {
                await Launcher.Default.OpenAsync(PlatformLinks.WindowsLocationSettings);
                return false;
            }

            PermissionStatus status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

            if (status == PermissionStatus.Granted)
            {
                return true;
            }

            if (!Permissions.ShouldShowRationale<Permissions.LocationWhenInUse>())
            {
                AppInfo.Current.ShowSettingsUI();
            }

            return false;
        }

        /// <summary>
        /// Requests background location access on Android 10+, after an explanation Google Play requires.
        /// </summary>
        /// <returns>True once granted, or where it is not needed.</returns>
        public static async Task<bool> RequestBackgroundAsync()
        {
#if ANDROID
            if (!OperatingSystem.IsAndroidVersionAtLeast(29)
                || (await Permissions.CheckStatusAsync<Permissions.LocationAlways>() == PermissionStatus.Granted))
            {
                return true;
            }

            if (!await Views.ConfirmDialog.ShowAsync(
                MaterialIcon.LOCATION,
                AppResources.BackgroundLocationTitle,
                AppResources.BackgroundLocationBody,
                AppResources.ActionContinue,
                AppResources.ActionNotNow))
            {
                return false;
            }

            return await Permissions.RequestAsync<Permissions.LocationAlways>() == PermissionStatus.Granted;
#else
            await Task.CompletedTask;
            return true;
#endif
        }

        #endregion

#if ANDROID
        /// <summary>
        /// Receives location mode changes.
        /// </summary>
        private sealed class ModeReceiver : Android.Content.BroadcastReceiver
        {
            /// <summary>
            /// Raises <see cref="Changed"/>.
            /// </summary>
            /// <param name="context">Unused.</param>
            /// <param name="intent">Unused.</param>
            public override void OnReceive(Android.Content.Context? context, Android.Content.Intent? intent)
            {
                Changed?.Invoke(null, EventArgs.Empty);
            }
        }
#endif
    }
}
