using System.ComponentModel;
using PingMyNetwork.Helper.Enums;
using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.ViewModels;

namespace PingMyNetwork.Controls
{
    /// <summary>
    /// Shows one device in full.
    /// </summary>
    public partial class DeviceDetailsView : ContentView
    {
        #region Variables

        private DeviceDetailsViewModel? _ViewModel;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the view.
        /// </summary>
        public DeviceDetailsView()
        {
            InitializeComponent();

            if (Application.Current is not null)
            {
                Application.Current.RequestedThemeChanged += (_, _) => Paint();
            }
        }

        #endregion

        #region Properties

        /// <summary>
        /// Shows the empty message when no device is selected.
        /// </summary>
        public bool ShowEmptyState { get; set; }

        #endregion

        #region Methods

        /// <summary>
        /// Follows the view model the view is given.
        /// </summary>
        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();

            if (_ViewModel is not null)
            {
                _ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _ViewModel = BindingContext as DeviceDetailsViewModel;

            if (_ViewModel is not null)
            {
                _ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            }

            Paint();
        }

        /// <summary>
        /// Repaints when the Known status or the selection changes.
        /// </summary>
        /// <param name="sender">The view model.</param>
        /// <param name="e">Which property changed.</param>
        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(DeviceDetailsViewModel.IsKnown) or nameof(DeviceDetailsViewModel.HasDevice))
            {
                Paint();
            }
        }

        /// <summary>
        /// Colours the Known line and sets the primary action for an unknown device.
        /// </summary>
        private void Paint()
        {
            bool isKnown = _ViewModel?.IsKnown == true;

            EmptyState.IsVisible = ShowEmptyState && (_ViewModel?.HasDevice != true);

            KnownIcon.Text = isKnown ? MaterialIcon.VERIFIED : MaterialIcon.HELP;
            KnownIcon.TextColor = StatusPalette.For(isKnown ? StatusLevel.Good : StatusLevel.Notice);
            ToggleKnownButton.Style = ResourceLookup.Get<Style?>(isKnown ? "QuietButton" : "PrimaryButton", null);
            ForgetButton.TextColor = StatusPalette.For(StatusLevel.Bad);
        }

        /// <summary>
        /// Pauses scan updates to the name field while it has focus.
        /// </summary>
        /// <param name="sender">The name field.</param>
        /// <param name="e">Unused.</param>
        private void OnNameFocused(object? sender, FocusEventArgs e)
        {
            if (_ViewModel is not null)
            {
                _ViewModel.IsEditingName = true;
            }
        }

        /// <summary>
        /// Saves the name on Enter or when the field loses focus.
        /// </summary>
        /// <param name="sender">The name field.</param>
        /// <param name="e">Unused.</param>
        private void OnNameCommitted(object? sender, EventArgs e)
        {
            _ViewModel?.SaveNameCommand.Execute(null);
        }

        #endregion
    }
}
