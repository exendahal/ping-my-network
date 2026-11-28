using Microsoft.UI.Xaml;

namespace PingMyNetwork.WinUI
{
    /// <summary>
    /// The Windows application host.
    /// </summary>
    public partial class App : MauiWinUIApplication
    {
        /// <summary>
        /// Initializes the application.
        /// </summary>
        public App()
        {
            this.InitializeComponent();
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }

}
