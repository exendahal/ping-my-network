using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.Implementation;
using PingMyNetwork.Resources.Strings;

namespace PingMyNetwork
{
    /// <summary>
    /// The application.
    /// </summary>
    public partial class App : Application
    {
        #region Variables

        /// <summary>
        /// Minimum window width.
        /// </summary>
        private const double MIN_WINDOW_WIDTH = 360;

        /// <summary>
        /// Minimum window height.
        /// </summary>
        private const double MIN_WINDOW_HEIGHT = 560;

        private const string WINDOW_X_KEY = "window.x";
        private const string WINDOW_Y_KEY = "window.y";
        private const string WINDOW_WIDTH_KEY = "window.width";
        private const string WINDOW_HEIGHT_KEY = "window.height";
        private const string WINDOW_MAXIMIZED_KEY = "window.maximized";

        private readonly NetworkMonitor _Monitor;
        private readonly DeviceAlerts _Alerts;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the application.
        /// </summary>
        /// <param name="monitor">The connection monitor.</param>
        /// <param name="alerts">The new-device alerts.</param>
        public App(NetworkMonitor monitor, DeviceAlerts alerts)
        {
            InitializeComponent();

            _Monitor = monitor;
            _Alerts = alerts;

            AppSettings.ApplyTheme(this);

            SystemAccent.Apply(this);
            RequestedThemeChanged += (_, _) =>
            {
                SystemAccent.Apply(this);
                ApplySystemBars();
            };

            Resources.MergedDictionaries.Add(new Resources.Styles.AppStyles());

#if DEBUG
            // Debug override: PMN_THEME=Light or Dark.
            if (Enum.TryParse(Environment.GetEnvironmentVariable("PMN_THEME"), out AppTheme theme))
            {
                UserAppTheme = theme;
            }
#endif
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates the main window and restores its bounds on desktop.
        /// </summary>
        /// <param name="activationState">Platform activation details.</param>
        /// <returns>The window.</returns>
        protected override Window CreateWindow(IActivationState? activationState)
        {
            AppShell shell = new();
            Window window = new(shell)
            {
                MinimumWidth = MIN_WINDOW_WIDTH,
                MinimumHeight = MIN_WINDOW_HEIGHT,
            };

            if (DeviceInfo.Idiom == DeviceIdiom.Desktop)
            {
#if WINDOWS
                window.Created += (_, _) => RestoreNativeBounds(window);
#else
                RestoreBounds(window);
                window.Destroying += (_, _) => SaveBounds(window);
#endif
                window.TitleBar = BuildTitleBar();
            }

            // The window reports width changes on every platform, including rotation.
            window.SizeChanged += (_, _) => shell.ApplyWindowWidth(window.Width);

            LocationAccess.Watch(window);

            window.Stopped += (_, _) =>
            {
                _Monitor.Stop();

                // Windows raises Stopped on minimize; keep checking there so alerts still arrive.
                if (!OperatingSystem.IsWindows())
                {
                    _Alerts.Stop();
                }
            };
            window.Resumed += (_, _) =>
            {
                _Monitor.Start();
                _Alerts.Start();
            };
            window.Created += (_, _) =>
            {
                _Alerts.Start();
                ApplySystemBars();
            };

            if (!AppSettings.IsOnboarded)
            {
                async void ShowPermissions(object? sender, EventArgs e)
                {
                    shell.Loaded -= ShowPermissions;
                    await shell.GoToAsync(Routes.PERMISSIONS, animate: false);
                }

                shell.Loaded += ShowPermissions;
            }

#if DEBUG
            // Debug override: PMN_ROUTE=//tools/ping opens a route at launch.
            if (Environment.GetEnvironmentVariable("PMN_ROUTE") is { Length: > 0 } route)
            {
                window.Created += (_, _) => shell.Dispatcher.DispatchDelayed(
                    TimeSpan.FromSeconds(1), async () => await shell.GoToAsync(route, animate: false));
            }
#endif

            return window;
        }

        /// <summary>
        /// Sets Android system bar icon colours to match the app theme, not the system theme.
        /// </summary>
        private void ApplySystemBars()
        {
#if ANDROID
            if (Platform.CurrentActivity?.Window is not Android.Views.Window window)
            {
                return;
            }

            if (AndroidX.Core.View.WindowCompat.GetInsetsController(window, window.DecorView) is not AndroidX.Core.View.WindowInsetsControllerCompat bars)
            {
                return;
            }

            bool isLight = RequestedTheme != AppTheme.Dark;

            bars.AppearanceLightStatusBars = isLight;
            bars.AppearanceLightNavigationBars = isLight;

            // Before Android 15 the bars are opaque and default to the template purple.
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                Android.Graphics.Color background = Microsoft.Maui.Platform.ColorExtensions.ToPlatform(StatusPalette.PageBackground);
                window.SetStatusBarColor(background);
                window.SetNavigationBarColor(background);
            }
#endif
        }

        /// <summary>
        /// Builds the title bar in the app's colours.
        /// </summary>
        /// <returns>The title bar.</returns>
        private static TitleBar BuildTitleBar()
        {
            Label mark = new()
            {
                Text = MaterialIcon.LAN,
                FontFamily = MaterialIcon.FONT_FAMILY,
                FontSize = ResourceLookup.Get("IconM", 18d),
                Margin = new Thickness(16, 0, 0, 0),
                VerticalOptions = LayoutOptions.Center,
            };

            mark.SetDynamicResource(Label.TextColorProperty, "Accent");

            TitleBar titleBar = new()
            {
                Title = AppResources.AppName,
                LeadingContent = mark,
                HeightRequest = 40,
            };

            titleBar.SetAppThemeColor(
                VisualElement.BackgroundColorProperty,
                ResourceLookup.Get("SurfaceLight", Colors.White),
                ResourceLookup.Get("SurfaceDark", Colors.Black));
            titleBar.SetAppThemeColor(
                TitleBar.ForegroundColorProperty,
                ResourceLookup.Get("OnSurfaceLight", Colors.Black),
                ResourceLookup.Get("OnSurfaceDark", Colors.White));

            return titleBar;
        }

        /// <summary>
        /// Restores the window's saved bounds.
        /// </summary>
        /// <param name="window">The window to place.</param>
        private static void RestoreBounds(Window window)
        {
            double width = Preferences.Default.Get(WINDOW_WIDTH_KEY, 0d);
            double height = Preferences.Default.Get(WINDOW_HEIGHT_KEY, 0d);

            if ((width < MIN_WINDOW_WIDTH) || (height < MIN_WINDOW_HEIGHT))
            {
                return;
            }

            window.Width = width;
            window.Height = height;
            window.X = Preferences.Default.Get(WINDOW_X_KEY, window.X);
            window.Y = Preferences.Default.Get(WINDOW_Y_KEY, window.Y);
        }

#if WINDOWS
        /// <summary>
        /// Restores the window in physical pixels, clamped to the display's work area.
        /// </summary>
        /// <param name="window">The window just created.</param>
        private static void RestoreNativeBounds(Window window)
        {
            if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native)
            {
                return;
            }

            Microsoft.UI.Windowing.AppWindow app = native.AppWindow;

            // Window.Destroying is not raised on Windows when the window closes.
            app.Closing += (_, _) => SaveNativeBounds(app);

            int width = Preferences.Default.Get(WINDOW_WIDTH_KEY + ".px", app.Size.Width);
            int height = Preferences.Default.Get(WINDOW_HEIGHT_KEY + ".px", app.Size.Height);
            Windows.Graphics.PointInt32 position = new(
                Preferences.Default.Get(WINDOW_X_KEY + ".px", app.Position.X),
                Preferences.Default.Get(WINDOW_Y_KEY + ".px", app.Position.Y));
            Windows.Graphics.RectInt32 work = Microsoft.UI.Windowing.DisplayArea
                .GetFromPoint(position, Microsoft.UI.Windowing.DisplayAreaFallback.Nearest).WorkArea;

            width = Math.Min(width, work.Width);
            height = Math.Min(height, work.Height);

            Windows.Graphics.RectInt32 bounds = new(
                Math.Clamp(position.X, work.X, work.X + work.Width - width),
                Math.Clamp(position.Y, work.Y, work.Y + work.Height - height),
                width,
                height);

            // Move before resizing, since a display with another scale rescales the window.
            app.Move(new Windows.Graphics.PointInt32(bounds.X, bounds.Y));
            app.MoveAndResize(bounds);

            if (Preferences.Default.Get(WINDOW_MAXIMIZED_KEY, false) && (app.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter))
            {
                presenter.Maximize();
            }
        }

        /// <summary>
        /// Saves the window's bounds in physical pixels.
        /// </summary>
        /// <param name="app">The window being closed.</param>
        private static void SaveNativeBounds(Microsoft.UI.Windowing.AppWindow app)
        {
            bool isMaximized = app.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Maximized };

            Preferences.Default.Set(WINDOW_MAXIMIZED_KEY, isMaximized);

            if (isMaximized || (app.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized }))
            {
                return;
            }

            Preferences.Default.Set(WINDOW_X_KEY + ".px", app.Position.X);
            Preferences.Default.Set(WINDOW_Y_KEY + ".px", app.Position.Y);
            Preferences.Default.Set(WINDOW_WIDTH_KEY + ".px", app.Size.Width);
            Preferences.Default.Set(WINDOW_HEIGHT_KEY + ".px", app.Size.Height);
        }
#endif

        /// <summary>
        /// Saves the window's size and position.
        /// </summary>
        /// <param name="window">The window being closed.</param>
        private static void SaveBounds(Window window)
        {
            Preferences.Default.Set(WINDOW_X_KEY, window.X);
            Preferences.Default.Set(WINDOW_Y_KEY, window.Y);
            Preferences.Default.Set(WINDOW_WIDTH_KEY, window.Width);
            Preferences.Default.Set(WINDOW_HEIGHT_KEY, window.Height);
        }

        #endregion
    }
}
