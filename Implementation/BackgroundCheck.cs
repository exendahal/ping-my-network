namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Checks the network for new devices while the app is closed.
    /// </summary>
    /// <remarks>
    /// Android only, every 15 minutes on unmetered Wi-Fi.
    /// </remarks>
    public static class BackgroundCheck
    {
        #region Variables

        /// <summary>
        /// The scheduled job's id.
        /// </summary>
        private const int JOB_ID = 4201;

        #endregion

        #region Methods

        /// <summary>
        /// Starts or cancels the periodic check.
        /// </summary>
        /// <param name="isOn">Whether alerts are on.</param>
        public static void Schedule(bool isOn)
        {
#if ANDROID
            Android.Content.Context context = Platform.AppContext;

            if (context.GetSystemService(Android.Content.Context.JobSchedulerService) is not Android.App.Job.JobScheduler scheduler)
            {
                return;
            }

            if (!isOn)
            {
                scheduler.Cancel(JOB_ID);
                return;
            }

            Android.App.Job.JobInfo job = new Android.App.Job.JobInfo.Builder(
                    JOB_ID,
                    new Android.Content.ComponentName(context, Java.Lang.Class.FromType(typeof(DeviceCheckJob))))
                .SetRequiredNetworkType(Android.App.Job.NetworkType.Unmetered)!
                .SetPeriodic((long)TimeSpan.FromMinutes(15).TotalMilliseconds)!
                .SetPersisted(false)!
                .Build()!;

            scheduler.Schedule(job);
#endif
        }

        #endregion
    }

#if ANDROID
    /// <summary>
    /// Runs one background device scan.
    /// </summary>
    /// <remarks>
    /// Not persisted across reboots; the app reschedules it on launch.
    /// </remarks>
    [Android.App.Service(Name = "com.pingmynetwork.DeviceCheckJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = true)]
    public sealed class DeviceCheckJob : Android.App.Job.JobService
    {
        #region Variables

        /// <summary>
        /// Longest a background scan may take.
        /// </summary>
        private static readonly TimeSpan TIME_LIMIT = TimeSpan.FromSeconds(30);

        #endregion

        #region Methods

        /// <summary>
        /// Starts the check off the main thread.
        /// </summary>
        /// <param name="params">The job's parameters.</param>
        /// <returns>True, as the work continues in the background.</returns>
        public override bool OnStartJob(Android.App.Job.JobParameters? @params)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await CheckAsync();
                }
                catch (Exception ex)
                {
                    Android.Util.Log.Error("PingMyNetwork", $"Background check failed: {ex}");
                }
                finally
                {
                    JobFinished(@params, false);
                }
            });

            return true;
        }

        /// <summary>
        /// Handles the system stopping the job early.
        /// </summary>
        /// <param name="params">The job's parameters.</param>
        /// <returns>False, as the job is periodic.</returns>
        public override bool OnStopJob(Android.App.Job.JobParameters? @params)
        {
            return false;
        }

        /// <summary>
        /// Reads the connection and scans it, within the time limit.
        /// </summary>
        /// <returns>A task that completes when done or timed out.</returns>
        private static async Task CheckAsync()
        {
            IServiceProvider? services = IPlatformApplication.Current?.Services;

            // Workaround: the Wi-Fi library gets no context without an activity; remove once WifiManager.Maui PR #144 ships.
            if (Platform.CurrentActivity is null)
            {
                MauiWifiManager.WifiNetworkService.Init(Platform.AppContext);
            }

            // Resolving DeviceAlerts subscribes it to new-device reports.
            if ((services?.GetService(typeof(NetworkMonitor)) is not NetworkMonitor monitor)
                || (services.GetService(typeof(DeviceManager)) is not DeviceManager manager)
                || (services.GetService(typeof(DeviceAlerts)) is null))
            {
                return;
            }

            await monitor.RefreshNowAsync();

            // Without the SSID the network can't be matched to a saved one.
            if (!monitor.Current.IsConnected || (monitor.Current.Ssid is null))
            {
                return;
            }

            await manager.LoadCurrentNetworkAsync();

            Task scan = manager.ScanAsync();

            if (await Task.WhenAny(scan, Task.Delay(TIME_LIMIT)) != scan)
            {
                manager.CancelScan();
            }
        }

        #endregion
    }
#endif
}
