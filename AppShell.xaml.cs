using Microsoft.Maui.Platform;
using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.Views;
using SimpleToolkit.SimpleShell;
using SimpleToolkit.SimpleShell.Extensions;
using SimpleToolkit.SimpleShell.Transitions;

namespace PingMyNetwork
{
    /// <summary>
    /// The app shell with the top-level routes and the navigation chrome.
    /// </summary>
    public partial class AppShell : SimpleShell
    {
        #region Variables

        /// <summary>
        /// Slide length for a tab switch.
        /// </summary>
        private const uint SWITCH_MS = 180;

        /// <summary>
        /// Slide length for pushing a screen onto the stack.
        /// </summary>
        private const uint PUSH_MS = 260;

        /// <summary>
        /// Name of the chrome show/hide animation.
        /// </summary>
        private const string CHROME_ANIMATION = "ChromeSlide";

        /// <summary>
        /// Extra travel so the chrome's shadow clears the edge too.
        /// </summary>
        private const double CHROME_CLEARANCE = 24;

        /// <summary>
        /// Bar height before it is measured.
        /// </summary>
        private const double BAR_FALLBACK_HEIGHT = 86;

        /// <summary>
        /// Rail width before it is measured.
        /// </summary>
        private const double RAIL_FALLBACK_WIDTH = 86;

        /// <summary>
        /// Whether the window is wide enough for the rail; static for the static transitions.
        /// </summary>
        private static bool _IsWide =
            (DeviceInfo.Idiom != DeviceIdiom.Phone) && (DeviceInfo.Idiom != DeviceIdiom.Watch);

        private bool _ChromeShown = true;

        /// <summary>
        /// Maximum wait for a switch to settle.
        /// </summary>
        private const int SETTLE_TIMEOUT_MS = 600;

        /// <summary>
        /// Idle delay before warming up each other tab.
        /// </summary>
        private const int WARM_UP_GAP_MS = 1200;

        /// <summary>
        /// Completes when the current tab switch has finished.
        /// </summary>
        private static TaskCompletionSource _Settled = Completed();

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the shell.
        /// </summary>
        public AppShell()
        {
            InitializeComponent();

            Routing.RegisterRoute(Routes.NETWORK_DETAILS, typeof(NetworkDetailsPage));
            Routing.RegisterRoute(Routes.DEVICE_DETAILS, typeof(DeviceDetailsPage));
            Routing.RegisterRoute(Routes.TOOL_PING, typeof(PingPage));
            Routing.RegisterRoute(Routes.TOOL_TRACEROUTE, typeof(TraceroutePage));
            Routing.RegisterRoute(Routes.TOOL_DNS, typeof(DnsLookupPage));
            Routing.RegisterRoute(Routes.TOOL_PORTS, typeof(PortCheckPage));
            Routing.RegisterRoute(Routes.TOOL_SPEED, typeof(SpeedTestPage));
            Routing.RegisterRoute(Routes.TOOL_WAKE, typeof(WakeOnLanPage));
            Routing.RegisterRoute(Routes.TOOL_SUBNET, typeof(SubnetPage));
            Routing.RegisterRoute(Routes.SETTINGS, typeof(SettingsPage));
            Routing.RegisterRoute(Routes.PERMISSIONS, typeof(PermissionsPage));

            TabBar.RouteRequested += OnRouteRequested;
            Rail.RouteRequested += OnRouteRequested;
            Navigated += OnNavigated;

            SystemAccent.Changed += (_, _) => ApplyAccent();

            ApplyAccent();
            ApplyLayout();

            Loaded += (_, _) => WarmUpTabs();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Applies the layout for the window width.
        /// </summary>
        /// <param name="width">The window's width in device-independent units.</param>
        internal void ApplyWindowWidth(double width)
        {
            bool wide = !LayoutWidthUtility.HasTabBar(width);

            if ((width <= 0) || (wide == _IsWide))
            {
                return;
            }

            _IsWide = wide;

            ApplyLayout();
        }

        /// <summary>
        /// Sets a page's switch, push and pop transitions.
        /// </summary>
        /// <param name="page">The page to animate.</param>
        public static void ApplyTransition(Page page)
        {
            page.SetTransition(
                callback: static args =>
                {
                    switch (args.TransitionType)
                    {
                        case SimpleShellTransitionType.Switching:
                        {
                            int direction = DirectionBetween(args.OriginPage, args.DestinationPage);

                            if (_IsWide)
                            {
                                double height = TravelDistance(args.DestinationPage.Height, args.OriginPage.Height, vertical: true);

                                args.DestinationPage.TranslationY = (1 - args.Progress) * direction * height;
                                args.OriginPage.TranslationY = -args.Progress * direction * height;
                            }
                            else
                            {
                                double width = TravelDistance(args.DestinationPage.Width, args.OriginPage.Width, vertical: false);

                                args.DestinationPage.TranslationX = (1 - args.Progress) * direction * width;
                                args.OriginPage.TranslationX = -args.Progress * direction * width;
                            }

                            break;
                        }

                        case SimpleShellTransitionType.Pushing:
                            args.DestinationPage.TranslationX = (1 - args.Progress) * PushDistance(args);
                            break;

                        // Moving the destination instead left the popped page on screen.
                        case SimpleShellTransitionType.Popping:
                            args.OriginPage.TranslationX = args.Progress * args.OriginPage.Width;
                            break;
                    }
                },
                starting: static args =>
                {
                    Rest(args.OriginPage);
                    Rest(args.DestinationPage);

                    // Starting at zero flickered for a frame before the slide.
                    if (args.TransitionType == SimpleShellTransitionType.Pushing)
                    {
                        args.DestinationPage.TranslationX = PushDistance(args);
                    }
                },
                finished: static args =>
                {
                    _Settled.TrySetResult();

                    // Reset both axes so a reused page has no stale offset.
                    Rest(args.OriginPage);
                    Rest(args.DestinationPage);
                },
                // Note: durations ignore reduce-motion; zero length is untested with SimpleShell.
                duration: static args =>
                    args.TransitionType == SimpleShellTransitionType.Switching ? SWITCH_MS : PUSH_MS,

                destinationPageInFront: static args => args.TransitionType != SimpleShellTransitionType.Popping,
                easing: static args => Easing.CubicOut);
        }

        /// <summary>
        /// Waits for the current tab switch to finish.
        /// </summary>
        /// <returns>A task that completes when the switch has settled.</returns>
        public static async Task WhenSettledAsync()
        {
            Task settled = _Settled.Task;

            if (!settled.IsCompleted)
            {
                await Task.WhenAny(settled, Task.Delay(SETTLE_TIMEOUT_MS));
            }
        }

        /// <summary>
        /// Switches to the tab the chrome requested.
        /// </summary>
        /// <param name="sender">The tab bar or rail.</param>
        /// <param name="route">The destination's route.</param>
        private async void OnRouteRequested(object? sender, string route)
        {
            string[] segments = (CurrentState?.Location?.OriginalString ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);

            if ((segments.Length == 1) && (segments[0] == route))
            {
                return;
            }

            TabBar.ActiveRoute = route;
            Rail.ActiveRoute = route;
            _Settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            await GoToAsync($"//{route}", animate: false);
        }

        /// <summary>
        /// Builds the other tab pages while idle so their first visit does not stutter.
        /// </summary>
        private async void WarmUpTabs()
        {
            IMauiContext? context = Handler?.MauiContext;

            if (context is null)
            {
                return;
            }

            foreach (Type type in new[] { typeof(DevicesPage), typeof(WifiPage), typeof(ToolsPage) })
            {
                await Task.Delay(WARM_UP_GAP_MS);

                if (context.Services.GetService(type) is Page { Handler: null } page)
                {
                    _ = page.ToPlatform(context);
                }
            }
        }

        /// <summary>
        /// A source that has already completed.
        /// </summary>
        /// <returns>The source.</returns>
        private static TaskCompletionSource Completed()
        {
            TaskCompletionSource source = new();

            source.SetResult();

            return source;
        }

        /// <summary>
        /// Applies the chrome layout for the current width.
        /// </summary>
        private void ApplyLayout()
        {
            // The rail stays on pushed screens, as a desktop navigation pane does.
            Reset(Rail, _IsWide);
            Reset(TabBar, !_IsWide && _ChromeShown);

            SyncActiveRoute();
        }

        /// <summary>
        /// The travel distance, with a fallback for unmeasured pages.
        /// </summary>
        /// <param name="destination">The incoming page's size along the axis.</param>
        /// <param name="origin">The outgoing page's size along the axis.</param>
        /// <param name="vertical">Whether the travel is up and down rather than side to side.</param>
        /// <returns>A usable distance.</returns>
        private static double TravelDistance(double destination, double origin, bool vertical)
        {
            if (destination > 0)
            {
                return destination;
            }

            if (origin > 0)
            {
                return origin;
            }

            DisplayInfo display = DeviceDisplay.Current.MainDisplayInfo;
            double density = display.Density > 0 ? display.Density : 1;

            return (vertical ? display.Height : display.Width) / density;
        }

        /// <summary>
        /// How far a pushed screen travels.
        /// </summary>
        /// <param name="args">The transition in progress.</param>
        /// <returns>A usable distance.</returns>
        private static double PushDistance(SimpleShellTransitionArgs args)
        {
            return TravelDistance(args.DestinationPage.Width, args.OriginPage.Width, vertical: false);
        }

        /// <summary>
        /// Puts a page back to its resting position on both axes.
        /// </summary>
        /// <param name="page">The page to reset.</param>
        private static void Rest(VisualElement page)
        {
            page.Opacity = 1;
            page.TranslationX = 0;
            page.TranslationY = 0;
        }

        /// <summary>
        /// The switch direction: 1 forward along the tabs, -1 back.
        /// </summary>
        /// <param name="origin">The screen being left.</param>
        /// <param name="destination">The screen being opened.</param>
        /// <returns>1 or -1.</returns>
        private static int DirectionBetween(VisualElement origin, VisualElement destination)
        {
            return OrderOf(destination) >= OrderOf(origin) ? 1 : -1;
        }

        /// <summary>
        /// A page's position in the tab order, from its ClassId.
        /// </summary>
        /// <param name="page">The page to place.</param>
        /// <returns>Its index along the tabs.</returns>
        private static int OrderOf(VisualElement page)
        {
            int index = -1;

            for (var i = 0; i < Routes.TABS.Count; i++)
            {
                if (Routes.TABS[i] == page.ClassId)
                {
                    index = i;
                    break;
                }
            }

            return Math.Max(index, 0);
        }

        /// <summary>
        /// Syncs the chrome after navigation.
        /// </summary>
        /// <param name="sender">The shell.</param>
        /// <param name="e">The navigation that happened.</param>
        private void OnNavigated(object? sender, ShellNavigatedEventArgs e)
        {
            SyncActiveRoute();
        }

        /// <summary>
        /// Marks the active route and hides the chrome on pushed screens.
        /// </summary>
        private void SyncActiveRoute()
        {
            string location = CurrentState?.Location?.OriginalString ?? string.Empty;
            string[] segments = location.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string route = segments.Length > 0 ? segments[0] : Routes.HOME;

            SetChromeShown(segments.Length <= 1);

            TabBar.ActiveRoute = route;
            Rail.ActiveRoute = route;
        }

        /// <summary>
        /// Slides the chrome in or out.
        /// </summary>
        /// <param name="shown">Whether the chrome should end up visible.</param>
        private void SetChromeShown(bool shown)
        {
            if (_ChromeShown == shown)
            {
                return;
            }

            _ChromeShown = shown;

            if (_IsWide)
            {
                return;
            }

            View chrome = _IsWide ? Rail : TabBar;
            double distance = _IsWide
                ? (chrome.Width > 0 ? chrome.Width : RAIL_FALLBACK_WIDTH)
                : (chrome.Height > 0 ? chrome.Height : BAR_FALLBACK_HEIGHT);
            double hidden = distance + CHROME_CLEARANCE;

            if (shown)
            {
                chrome.IsVisible = true;
            }

            if (MotionSettings.PrefersReducedMotion)
            {
                Reset(chrome, shown);
                return;
            }

            chrome.AbortAnimation(CHROME_ANIMATION);

            double from = _IsWide ? chrome.TranslationX : chrome.TranslationY;
            double to = shown ? 0 : (_IsWide ? -hidden : hidden);

            Animation slide = new(
                offset =>
                {
                    if (_IsWide)
                    {
                        chrome.TranslationX = offset;
                    }
                    else
                    {
                        chrome.TranslationY = offset;
                    }

                    chrome.Opacity = 1 - (Math.Abs(offset) / Math.Max(1, hidden));
                },
                from,
                to,
                Easing.CubicOut);

            slide.Commit(
                chrome,
                CHROME_ANIMATION,
                rate: 16,
                length: PUSH_MS,
                finished: (_, _) => Reset(chrome, shown));
        }

        /// <summary>
        /// Puts the chrome in its final resting state.
        /// </summary>
        /// <param name="chrome">The bar or rail.</param>
        /// <param name="shown">Whether it should be visible.</param>
        private static void Reset(View chrome, bool shown)
        {
            if (shown)
            {
                chrome.TranslationX = 0;
                chrome.TranslationY = 0;
                chrome.Opacity = 1;
            }

            chrome.IsVisible = shown;
        }

        /// <summary>
        /// Applies the brand accent to the chrome.
        /// </summary>
        private void ApplyAccent()
        {
            TabBar.AccentColor = StatusPalette.Accent;
            TabBar.InactiveColor = StatusPalette.Neutral;
            Rail.AccentColor = StatusPalette.Accent;
        }

        #endregion
    }
}
