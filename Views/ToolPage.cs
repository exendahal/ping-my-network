using PingMyNetwork.ViewModels;

namespace PingMyNetwork.Views
{
    /// <summary>
    /// Base page for a tool screen.
    /// </summary>
    public abstract class ToolPage : ContentPage
    {
        #region Variables

        private readonly ToolViewModel? _Tool;

        #endregion

        #region Constructor

        /// <summary>
        /// Binds the page to its view model and gives it the push transition.
        /// </summary>
        /// <param name="viewModel">The tool's view model.</param>
        protected ToolPage(object viewModel)
        {
            BindingContext = viewModel;
            _Tool = viewModel as ToolViewModel;

            AppShell.ApplyTransition(this);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Stops any ping, trace or check still running.
        /// </summary>
        protected override void OnDisappearing()
        {
            base.OnDisappearing();

            _Tool?.Stop();

            // A focused field keeps the Android keyboard open after the page leaves.
            foreach (InputView field in this.GetVisualTreeDescendants().OfType<InputView>().Where(view => view.IsFocused))
            {
                _ = field.HideSoftInputAsync(CancellationToken.None);
                field.Unfocus();
            }
        }

        #endregion
    }
}
