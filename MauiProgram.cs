using MauiWifiManager;
using MauiWifiManager.Abstractions;
using Microsoft.Extensions.Logging;
using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.Implementation;
using PingMyNetwork.ViewModels;
using PingMyNetwork.Views;
using WifiManager.MacVendors;
using SimpleToolkit.SimpleShell;

namespace PingMyNetwork
{
    /// <summary>
    /// Builds the app: fonts, navigation and the services each screen is given.
    /// </summary>
    public static class MauiProgram
    {
        #region Methods

        /// <summary>
        /// Builds the application.
        /// </summary>
        /// <returns>The configured app.</returns>
        public static MauiApp CreateMauiApp()
        {
            MauiAppBuilder builder = MauiApp.CreateBuilder();

            FlattenFields();
#if WINDOWS
            WinUI.KeyboardTap.Register();
#endif

            builder
                .UseMauiApp<App>()
                .UseMauiWifiManager()

                // The shell drives its own transitions.
                .UseSimpleShell(usePlatformTransitions: false)
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                    fonts.AddFont("MaterialIcons-Regular.ttf", MaterialIcon.FONT_FAMILY);
                });

            MacVendor.SetLookup(MacVendorRegistry.Lookup);

    #if DEBUG
        builder.Services.AddSingleton<IWifiNetworkService>(_ => DemoWifiService.IsOn ? DemoWifiService.Wrap(CrossWifiManager.Current) : CrossWifiManager.Current);
#else
        builder.Services.AddSingleton<IWifiNetworkService>(_ => CrossWifiManager.Current);
#endif
            builder.Services.AddSingleton<NetworkMonitor>();
            builder.Services.AddSingleton<DeviceStore>();
            builder.Services.AddSingleton<DeviceManager>();
            builder.Services.AddSingleton<WifiScanner>();
            builder.Services.AddSingleton<DeviceAlerts>();
            builder.Services.AddSingleton<UpdateChecker>();

            // Singletons so a tab keeps its state.
            builder.Services.AddSingleton<HomeViewModel>();
            builder.Services.AddSingleton<DevicesViewModel>();
            builder.Services.AddSingleton<WifiViewModel>();
            builder.Services.AddTransient<NetworkDetailsViewModel>();
            builder.Services.AddTransient<DeviceDetailsViewModel>();
            builder.Services.AddTransient<SettingsViewModel>();
            builder.Services.AddTransient<PermissionsViewModel>();

            builder.Services.AddTransient<PingViewModel>();
            builder.Services.AddTransient<TracerouteViewModel>();
            builder.Services.AddTransient<DnsLookupViewModel>();
            builder.Services.AddTransient<PortCheckViewModel>();
            builder.Services.AddTransient<SpeedTestViewModel>();
            builder.Services.AddTransient<WakeOnLanViewModel>();
            builder.Services.AddTransient<SubnetViewModel>();

            // Tab pages are singletons to avoid re-parsing XAML on every tab switch.
            builder.Services.AddSingleton<HomePage>();
            builder.Services.AddTransient<NetworkDetailsPage>();
            builder.Services.AddSingleton<DevicesPage>();
            builder.Services.AddTransient<DeviceDetailsPage>();
            builder.Services.AddSingleton<WifiPage>();
            builder.Services.AddSingleton<ToolsPage>();
            builder.Services.AddTransient<PingPage>();
            builder.Services.AddTransient<TraceroutePage>();
            builder.Services.AddTransient<DnsLookupPage>();
            builder.Services.AddTransient<PortCheckPage>();
            builder.Services.AddTransient<SpeedTestPage>();
            builder.Services.AddTransient<WakeOnLanPage>();
            builder.Services.AddTransient<SubnetPage>();
            builder.Services.AddTransient<SettingsPage>();
            builder.Services.AddTransient<PermissionsPage>();

#if DEBUG
            builder.Logging.AddDebug();
            DeviceIdentity.SelfCheck();
            DeviceDescriber.SelfCheck();
            WifiSecurity.SelfCheck();
            ChannelPlanner.SelfCheck();
            SubnetCalculator.SelfCheck();
            PortList.SelfCheck();
            SpeedScale.SelfCheck();
            NetworkFormat.SelfCheck();
#endif

            return builder.Build();
        }

        /// <summary>
        /// Removes the platform border from text fields and pickers.
        /// </summary>
        private static void FlattenFields()
        {
#if WINDOWS
            Microsoft.UI.Xaml.Media.SolidColorBrush clear = new(Microsoft.UI.Colors.Transparent);
            string[] textBoxKeys =
            [
                "TextControlBackground",
                "TextControlBackgroundPointerOver",
                "TextControlBackgroundFocused",
                "TextControlBorderBrush",
                "TextControlBorderBrushPointerOver",
                "TextControlBorderBrushFocused",
            ];
            string[] comboBoxKeys =
            [
                "ComboBoxBackground",
                "ComboBoxBackgroundPointerOver",
                "ComboBoxBackgroundPressed",
                "ComboBoxBackgroundFocused",
                "ComboBoxBorderBrush",
                "ComboBoxBorderBrushPointerOver",
                "ComboBoxBorderBrushPressed",
                "ComboBoxBorderBrushFocused",
            ];

            Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("Flat", (handler, _) =>
            {
                foreach (string key in textBoxKeys)
                {
                    handler.PlatformView.Resources[key] = clear;
                }

                handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            });

            Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("Flat", (handler, _) =>
            {
                foreach (string key in comboBoxKeys)
                {
                    handler.PlatformView.Resources[key] = clear;
                }

                handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            });

            // Drops the On/Off text column so the switch aligns right.
            Microsoft.Maui.Handlers.SwitchHandler.Mapper.AppendToMapping("Compact", (handler, _) =>
            {
                handler.PlatformView.OnContent = null;
                handler.PlatformView.OffContent = null;
                handler.PlatformView.MinWidth = 0;
            });
#elif ANDROID
            Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("Flat", static (handler, _) =>
            {
                handler.PlatformView.BackgroundTintList =
                    Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
            });

            Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("Flat", static (handler, _) =>
            {
                handler.PlatformView.BackgroundTintList =
                    Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
            });
#endif
        }

        #endregion
    }
}
