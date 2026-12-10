using PingMyNetwork.Helper.Utilities;

namespace PingMyNetwork.Views
{
    /// <summary>
    /// A yes-or-no question drawn as the app's own card, in place of the system alert.
    /// </summary>
    public sealed class ConfirmDialog : ContentPage
    {
        #region Variables

        private readonly TaskCompletionSource<bool> _Result = new();

        #endregion

        #region Constructor

        /// <summary>
        /// Builds the dialog.
        /// </summary>
        /// <param name="icon">Icon glyph shown beside the title.</param>
        /// <param name="title">The question.</param>
        /// <param name="body">What happens either way.</param>
        /// <param name="accept">The button that answers yes.</param>
        /// <param name="cancel">The button that answers no.</param>
        private ConfirmDialog(string icon, string title, string body, string accept, string cancel)
        {
            Shell.SetNavBarIsVisible(this, false);
            this.SetAppThemeColor(
                BackgroundColorProperty,
                ResourceLookup.Get("PopupScrimLight", Colors.Black),
                ResourceLookup.Get("PopupScrimDark", Colors.Black));

#if ANDROID
            Loaded += (_, _) => DimSystemBars();
#endif

            Button acceptButton = new() { Text = accept, Style = ResourceLookup.Get<Style>("PrimaryButton", null!) };
            Button cancelButton = new() { Text = cancel, Style = ResourceLookup.Get<Style>("QuietButton", null!) };

            acceptButton.Clicked += (_, _) => _Result.TrySetResult(true);
            cancelButton.Clicked += (_, _) => _Result.TrySetResult(false);

            Label iconLabel = new()
            {
                Text = icon,
                Style = ResourceLookup.Get<Style>("Icon", null!),
                FontSize = ResourceLookup.Get("IconL", 22d),
                HorizontalOptions = LayoutOptions.Center,
            };

            iconLabel.SetDynamicResource(Label.TextColorProperty, "Accent");

            Border iconTile = new()
            {
                Content = iconLabel,
                WidthRequest = 40,
                HeightRequest = 40,
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                HorizontalOptions = LayoutOptions.Start,
            };

            iconTile.SetDynamicResource(VisualElement.BackgroundColorProperty, "AccentTint");

            Label titleLabel = new() { Text = title, Style = ResourceLookup.Get<Style>("TextHeadline", null!) };

            SemanticProperties.SetHeadingLevel(titleLabel, SemanticHeadingLevel.Level1);

            Content = new Border
            {
                Style = ResourceLookup.Get<Style>("Card", null!),
                Margin = new Thickness(24),
                Padding = new Thickness(20),
                MaximumWidthRequest = 440,
                VerticalOptions = LayoutOptions.Center,
                Content = new VerticalStackLayout
                {
                    Spacing = ResourceLookup.Get("SpaceM", 12d),
                    Children =
                    {
                        iconTile,
                        titleLabel,
                        new Label { Text = body, Style = ResourceLookup.Get<Style>("TextBody", null!) },
                        new HorizontalStackLayout
                        {
                            HorizontalOptions = LayoutOptions.End,
                            Spacing = 8,
                            Children = { cancelButton, acceptButton },
                        },
                    },
                },
            };
        }

        #endregion

        #region Methods

        /// <summary>
        /// Shows the dialog over the current page and waits for an answer.
        /// </summary>
        /// <param name="icon">Icon glyph shown beside the title.</param>
        /// <param name="title">The question.</param>
        /// <param name="body">What happens either way.</param>
        /// <param name="accept">The button that answers yes.</param>
        /// <param name="cancel">The button that answers no.</param>
        /// <returns>True when accepted; false when declined or dismissed with Back.</returns>
        public static async Task<bool> ShowAsync(string icon, string title, string body, string accept, string cancel)
        {
            if (Shell.Current is not Shell shell)
            {
                return false;
            }

            ConfirmDialog dialog = new(icon, title, body, accept, cancel);

            await shell.Navigation.PushModalAsync(dialog, animated: false);

            bool result = await dialog._Result.Task;

            await shell.Navigation.PopModalAsync(animated: false);

            return result;
        }

#if ANDROID
        /// <summary>
        /// Dims the status and navigation bars with the page, which the modal's own window colours with the theme's green.
        /// </summary>
        private void DimSystemBars()
        {
            // Android 15+ draws edge to edge, so the scrim already covers the bars.
            if (OperatingSystem.IsAndroidVersionAtLeast(35) || (Handler?.PlatformView is not Android.Views.View view))
            {
                return;
            }

            // The page sits in MAUI's inner fragment; the modal's DialogFragment is above it.
            AndroidX.Fragment.App.Fragment? fragment = AndroidX.Fragment.App.FragmentManager.FindFragment(view) as AndroidX.Fragment.App.Fragment;

            while ((fragment is not null) && (fragment is not AndroidX.Fragment.App.DialogFragment))
            {
                fragment = fragment.ParentFragment;
            }

            if (fragment is not AndroidX.Fragment.App.DialogFragment { Dialog.Window: Android.Views.Window window })
            {
                return;
            }

            Color dimmed = StatusPalette.Lerp(StatusPalette.PageBackground, BackgroundColor.WithAlpha(1), BackgroundColor.Alpha);
            Android.Graphics.Color bars = Microsoft.Maui.Platform.ColorExtensions.ToPlatform(dimmed);

            window.SetStatusBarColor(bars);
            window.SetNavigationBarColor(bars);
        }
#endif

        /// <summary>
        /// Treats Back as "no".
        /// </summary>
        /// <returns>True, so the page is closed by <see cref="ShowAsync"/> only.</returns>
        protected override bool OnBackButtonPressed()
        {
            _Result.TrySetResult(false);
            return true;
        }

        #endregion
    }
}
