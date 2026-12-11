using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Posts local notifications using each platform's API.
    /// </summary>
    public static class Notifier
    {
        #region Variables

        /// <summary>
        /// Android channel for new-device alerts.
        /// </summary>
        private const string CHANNEL_ID = "new-devices";

#if WINDOWS
        private static bool _IsRegistered;
#endif

        #endregion

        #region Properties

        /// <summary>
        /// Whether this platform can show the app's notifications.
        /// </summary>
        public static bool IsSupported =>
            OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsWindows();

        #endregion

        #region Methods

        /// <summary>
        /// Whether the app may post notifications.
        /// </summary>
        /// <returns>True when allowed.</returns>
        public static async Task<bool> IsAllowedAsync()
        {
#if ANDROID
            return !OperatingSystem.IsAndroidVersionAtLeast(33)
                || (await Permissions.CheckStatusAsync<Permissions.PostNotifications>() == PermissionStatus.Granted);
#elif IOS || MACCATALYST
            UserNotifications.UNNotificationSettings settings = await UserNotifications.UNUserNotificationCenter.Current.GetNotificationSettingsAsync();

            return settings.AuthorizationStatus is UserNotifications.UNAuthorizationStatus.Authorized
                or UserNotifications.UNAuthorizationStatus.Provisional;
#elif WINDOWS
            await Task.CompletedTask;
            return Register() && (Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Setting
                == Microsoft.Windows.AppNotifications.AppNotificationSetting.Enabled);
#else
            await Task.CompletedTask;
            return false;
#endif
        }

        /// <summary>
        /// Requests notification permission, or opens app settings if the system won't ask.
        /// </summary>
        /// <returns>True once allowed.</returns>
        public static async Task<bool> RequestPermissionAsync()
        {
#if ANDROID
            if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                return true;
            }

            if (await Permissions.RequestAsync<Permissions.PostNotifications>() == PermissionStatus.Granted)
            {
                return true;
            }

            if (!Permissions.ShouldShowRationale<Permissions.PostNotifications>())
            {
                AppInfo.Current.ShowSettingsUI();
            }

            return false;
#elif IOS || MACCATALYST
            (bool granted, _) = await UserNotifications.UNUserNotificationCenter.Current.RequestAuthorizationAsync(
                UserNotifications.UNAuthorizationOptions.Alert | UserNotifications.UNAuthorizationOptions.Sound);

            return granted;
#elif WINDOWS
            // Windows never prompts; notifications are on unless turned off in Settings.
            if (await IsAllowedAsync())
            {
                return true;
            }

            await Launcher.Default.OpenAsync("ms-settings:notifications");
            return false;
#else
            await Task.CompletedTask;
            return false;
#endif
        }

        /// <summary>
        /// Shows a notification that opens the app when tapped.
        /// </summary>
        /// <param name="id">The notification id; reusing it replaces the earlier one.</param>
        /// <param name="title">The heading.</param>
        /// <param name="body">The text.</param>
        public static void Show(int id, string title, string body)
        {
#if ANDROID
            Android.Content.Context context = Platform.AppContext;

            if (context.GetSystemService(Android.Content.Context.NotificationService) is not Android.App.NotificationManager manager)
            {
                return;
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                manager.CreateNotificationChannel(new Android.App.NotificationChannel(
                    CHANNEL_ID, AppResources.AlertChannelName, Android.App.NotificationImportance.Default));
            }

            Android.Content.Intent? launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
            Android.App.PendingIntent? open = launch is null ? null : Android.App.PendingIntent.GetActivity(
                context,
                0,
                launch,
                (OperatingSystem.IsAndroidVersionAtLeast(23) ? Android.App.PendingIntentFlags.Immutable : 0) | Android.App.PendingIntentFlags.UpdateCurrent);

            AndroidX.Core.App.NotificationCompat.Builder builder = new(context, CHANNEL_ID);

            builder.SetSmallIcon(Resource.Drawable.ic_stat_devices);
            builder.SetContentTitle(title);
            builder.SetContentText(body);
            builder.SetStyle(new AndroidX.Core.App.NotificationCompat.BigTextStyle().BigText(body));
            builder.SetAutoCancel(true);
            builder.SetContentIntent(open);

            manager.Notify(id, builder.Build());
#elif IOS || MACCATALYST
            UserNotifications.UNUserNotificationCenter center = UserNotifications.UNUserNotificationCenter.Current;

            // Without a delegate, iOS drops notifications posted while the app is in front.
            center.Delegate ??= new ForegroundPresenter();

            UserNotifications.UNMutableNotificationContent content = new()
            {
                Title = title,
                Body = body,
                Sound = UserNotifications.UNNotificationSound.Default,
            };

            center.AddNotificationRequest(
                UserNotifications.UNNotificationRequest.FromIdentifier(id.ToString(), content, null),
                null);
#elif WINDOWS
            if (!Register())
            {
                return;
            }

            Microsoft.Windows.AppNotifications.AppNotification notification = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                .AddText(title)
                .AddText(body)
                .BuildNotification();

            notification.Tag = id.ToString();
            Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(notification);
#endif
        }

#if WINDOWS
        /// <summary>
        /// Registers the app with Windows notifications once, bringing the window forward when one is clicked.
        /// </summary>
        /// <returns>False when this Windows can't show app notifications.</returns>
        private static bool Register()
        {
            if (_IsRegistered)
            {
                return true;
            }

            if (!Microsoft.Windows.AppNotifications.AppNotificationManager.IsSupported())
            {
                return false;
            }

            Microsoft.Windows.AppNotifications.AppNotificationManager manager = Microsoft.Windows.AppNotifications.AppNotificationManager.Default;

            manager.NotificationInvoked += (_, _) => MainThread.BeginInvokeOnMainThread(BringToFront);

            // Packaged builds take the name and icon from the package; unpackaged ones would show the exe name.
            if (AppInfo.Current.PackagingModel == AppPackagingModel.Packaged)
            {
                manager.Register();
            }
            else
            {
                manager.Register(AppInfo.Current.Name, new Uri(Path.Combine(AppContext.BaseDirectory, "appiconLogo.targetsize-48.png")));
            }

            _IsRegistered = true;

            return true;
        }

        /// <summary>
        /// Restores and focuses the main window.
        /// </summary>
        private static void BringToFront()
        {
            if (Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window window)
            {
                return;
            }

            if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
            {
                presenter.Restore();
            }

            window.Activate();
        }
#endif

        #endregion

#if IOS || MACCATALYST
        #region Classes

        /// <summary>
        /// Shows notifications as banners even while the app is open.
        /// </summary>
        private sealed class ForegroundPresenter : UserNotifications.UNUserNotificationCenterDelegate
        {
            /// <summary>
            /// Presents the notification as a banner with sound.
            /// </summary>
            /// <param name="center">The notification centre.</param>
            /// <param name="notification">The notification.</param>
            /// <param name="completionHandler">Called with how to present it.</param>
            public override void WillPresentNotification(
                UserNotifications.UNUserNotificationCenter center,
                UserNotifications.UNNotification notification,
                Action<UserNotifications.UNNotificationPresentationOptions> completionHandler)
            {
                completionHandler(UserNotifications.UNNotificationPresentationOptions.Banner
                    | UserNotifications.UNNotificationPresentationOptions.Sound);
            }
        }

        #endregion
#endif
    }
}
