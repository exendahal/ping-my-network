using System.ComponentModel;
using PingMyNetwork.Controls;
using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.ViewModels;

namespace PingMyNetwork.Views
{
    /// <summary>
    /// The Devices screen.
    /// </summary>
    public partial class DevicesPage : ContentPage
    {
        #region Variables

        /// <summary>
        /// Placeholder rows shown while the first results arrive.
        /// </summary>
        private const int SKELETON_ROWS = 6;

        /// <summary>
        /// Height of a device row, shared by the real rows and their placeholders.
        /// </summary>
        private const double ROW_HEIGHT = 68;

        /// <summary>
        /// Bottom space on narrow windows for the floating tab bar.
        /// </summary>
        private const double TAB_BAR_CLEARANCE = 112;


        private readonly DevicesViewModel _ViewModel;
        private readonly DeviceDetailsViewModel _PaneViewModel;

        private bool _IsWide;
        private bool _IsShowing;
        private bool _IsOpening;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the page.
        /// </summary>
        /// <param name="viewModel">The Devices view model.</param>
        /// <param name="paneViewModel">Drives the details pane on wide windows.</param>
        public DevicesPage(DevicesViewModel viewModel, DeviceDetailsViewModel paneViewModel)
        {
            InitializeComponent();

            _ViewModel = viewModel;
            _PaneViewModel = paneViewModel;
            BindingContext = viewModel;
            PaneDetails.BindingContext = paneViewModel;

#if WINDOWS
            // Canvas.ZIndex only changes drawing order, so Tab still reaches the toolbar before the list.
            ToolbarHost.HandlerChanged += (_, _) =>
            {
                if (ToolbarHost.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement toolbar)
                {
                    Microsoft.UI.Xaml.Controls.Canvas.SetZIndex(toolbar, 1);
                }
            };
#endif

            for (var i = 0; i < SKELETON_ROWS; i++)
            {
                SkeletonRows.Children.Add(new SkeletonView { Blocks = SkeletonView.DEVICE_ROW, HeightRequest = ROW_HEIGHT });
            }

            AppShell.ApplyTransition(this);

            _PaneViewModel.Forgotten += (_, _) => _ViewModel.SelectedDevice = null;
            SizeChanged += (_, _) => ApplyLayout();
            Toolbar.SizeChanged += (_, _) => FitListToToolbar();

            PaintChips();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Shows remembered devices and starts the session's first scan.
        /// </summary>
        protected override async void OnAppearing()
        {
            base.OnAppearing();

            _IsShowing = true;

            // Subscribed here, not in the constructor, because the view model outlives the page.
            _ViewModel.DeviceOpened -= OnDeviceOpened;
            _ViewModel.DeviceOpened += OnDeviceOpened;
            _ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            PaintChips();

            if (_IsWide)
            {
                _PaneViewModel.Attach();
            }

            // Loading and scanning wait for the slide-in transition.
            await AppShell.WhenSettledAsync();

            if (_IsShowing)
            {
                // Async void, so catch here or a failed scan crashes the app.
                try
                {
                    await _ViewModel.AppearAsync();
                }
                catch (Exception exception)
                {
                    System.Diagnostics.Debug.WriteLine($"Devices page failed to start: {exception}");
                }

#if DEBUG
                // For store screenshots: PMN_SELECT opens a device by name.
                if (Environment.GetEnvironmentVariable("PMN_SELECT") is { Length: > 0 } name)
                {
                    _ViewModel.Devices.FirstOrDefault(device => device.Name == name)?.OpenCommand.Execute(null);
                }
#endif
            }
        }

        /// <summary>
        /// Stops the pane following changes while the page is hidden.
        /// </summary>
        protected override void OnDisappearing()
        {
            base.OnDisappearing();

            _IsShowing = false;
            _ViewModel.DeviceOpened -= OnDeviceOpened;
            _ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _PaneViewModel.Detach();
        }

        /// <summary>
        /// Shows an opened device in the pane, or pushes its page on narrow windows.
        /// </summary>
        /// <param name="sender">The view model.</param>
        /// <param name="item">The opened row.</param>
        private async void OnDeviceOpened(object? sender, DeviceItem item)
        {
            if (_IsWide)
            {
                _PaneViewModel.Show(item.Id);
                return;
            }

            // Ignore taps while the details page opens, or each would push another copy.
            if (_IsOpening)
            {
                return;
            }

            _IsOpening = true;

            try
            {
                await Shell.Current.GoToAsync($"{Routes.DEVICE_DETAILS}?id={item.Id}");
            }
            finally
            {
                _IsOpening = false;
            }
        }

        /// <summary>
        /// Moves the chip highlight when the filter changes.
        /// </summary>
        /// <param name="sender">The view model.</param>
        /// <param name="e">Which property changed.</param>
        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DevicesViewModel.Filter))
            {
                PaintChips();
            }

            // A shorter list may not scroll at all, which would leave no way to bring it back.
            if (e.PropertyName is nameof(DevicesViewModel.Filter) or nameof(DevicesViewModel.HasRows))
            {
                ShowToolbar();
            }
        }

        /// <summary>
        /// Moves the toolbar with the list as it scrolls.
        /// </summary>
        /// <remarks>
        /// Note: the toolbar can stop half shown when a scroll ends.
        /// </remarks>
        /// <param name="sender">The list.</param>
        /// <param name="e">The scroll position and step.</param>
        private void OnListScrolled(object? sender, ItemsViewScrolledEventArgs e)
        {
            // Height is -1 until the toolbar is measured, and the list scrolls before that.
            if (_IsWide || SearchEntry.IsFocused || (Toolbar.Height <= 0))
            {
                return;
            }

            double shift = Math.Clamp(Toolbar.TranslationY - e.VerticalDelta, -Toolbar.Height, 0);

            // Never move further up than the list has scrolled.
            Toolbar.TranslationY = Math.Max(shift, -Math.Max(e.VerticalOffset, 0));
        }

        /// <summary>
        /// Shows the toolbar fully.
        /// </summary>
        private void ShowToolbar()
        {
            Toolbar.TranslationY = 0;
        }

        /// <summary>
        /// Leaves room at the top of the list for the floating toolbar.
        /// </summary>
        private void FitListToToolbar()
        {
            double inset = Toolbar.Height;

            ListInset.HeightRequest = inset;
            SkeletonRows.Margin = new Thickness(0, inset, 0, 0);
            EmptyState.Margin = new Thickness(0, inset, 0, 0);
            NoMatchState.Margin = new Thickness(0, inset, 0, 0);
        }

        /// <summary>
        /// Fills the chip of the active filter.
        /// </summary>
        private void PaintChips()
        {
            Style? chip = ResourceLookup.Get<Style?>("Chip", null);
            Style? selected = ResourceLookup.Get<Style?>("ChipSelected", null);

            foreach (IView child in Chips.Children)
            {
                if ((child is Button button) && !string.IsNullOrEmpty(button.ClassId))
                {
                    button.Style = button.ClassId == _ViewModel.Filter.ToString() ? selected : chip;
                }
            }
        }

        /// <summary>
        /// Lays the page out for the window's width.
        /// </summary>
        private void ApplyLayout()
        {
            double windowWidth = Window?.Width ?? Width;
            bool isWide = LayoutWidthUtility.From(windowWidth) != LayoutWidth.Compact;
            Thickness padding = LayoutWidthUtility.PagePadding(windowWidth);

            // The footer leaves room for the tab bar.
            ListColumn.Padding = new Thickness(padding.Left, padding.Top, padding.Right, 0);
            // The last row already carries an 8-unit bottom margin.
            LimitsNote.Margin = new Thickness(4, 8, 4, LayoutWidthUtility.HasTabBar(windowWidth) ? TAB_BAR_CLEARANCE : padding.Bottom);

            if (isWide == _IsWide)
            {
                return;
            }

            _IsWide = isWide;
            _ViewModel.IsSelectionShown = isWide;
            ShowToolbar();

            Split.ColumnDefinitions = isWide
                ? [new ColumnDefinition(new GridLength(5, GridUnitType.Star)), new ColumnDefinition(new GridLength(6, GridUnitType.Star))]
                : [new ColumnDefinition(GridLength.Star)];
            Pane.IsVisible = isWide;

            if (isWide)
            {
                if (_IsShowing)
                {
                    _PaneViewModel.Attach();
                }

                _PaneViewModel.Show(_ViewModel.SelectedDevice?.Id);
                return;
            }

            _PaneViewModel.Detach();

            // A device open in the pane stays open, now as its own page.
            if (_IsShowing && (_ViewModel.SelectedDevice is DeviceItem open))
            {
                Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync($"{Routes.DEVICE_DETAILS}?id={open.Id}"));
            }
        }

        #endregion
    }
}
