using PingMyNetwork.Helper.Utilities;
using PingMyNetwork.ViewModels;

namespace PingMyNetwork.Views
{
    /// <summary>
    /// Lists the permissions the app uses and why.
    /// </summary>
    public partial class PermissionsPage : ContentPage
    {
        #region Variables

        private readonly PermissionsViewModel _ViewModel;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the page.
        /// </summary>
        /// <param name="viewModel">The permissions view model.</param>
        public PermissionsPage(PermissionsViewModel viewModel)
        {
            InitializeComponent();

            _ViewModel = viewModel;
            BindingContext = viewModel;

            AppShell.ApplyTransition(this);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks every item, and again when the app resumes.
        /// </summary>
        protected override void OnAppearing()
        {
            base.OnAppearing();

            _ = _ViewModel.RefreshAsync();

            if (Window is not null)
            {
                Window.Resumed += OnResumed;
            }
        }

        /// <summary>
        /// Stops listening and marks the screen as seen.
        /// </summary>
        protected override void OnDisappearing()
        {
            base.OnDisappearing();

            AppSettings.IsOnboarded = true;

            if (Window is not null)
            {
                Window.Resumed -= OnResumed;
            }
        }

        /// <summary>
        /// Checks again after a trip to system settings.
        /// </summary>
        /// <param name="sender">The window.</param>
        /// <param name="e">The event data.</param>
        private void OnResumed(object? sender, EventArgs e)
        {
            _ = _ViewModel.RefreshAsync();
        }

        #endregion
    }
}
