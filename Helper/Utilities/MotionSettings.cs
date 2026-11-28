namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Whether the operating system has asked for reduced motion.
    /// </summary>
    /// <remarks>
    /// .NET MAUI 10 has no cross-platform API for this, so each platform setting is read directly.
    /// </remarks>
    public static class MotionSettings
    {
        #region Properties

        /// <summary>
        /// Reads the current operating system setting.
        /// </summary>
        public static bool PrefersReducedMotion
        {
            get
            {
#if ANDROID
                // Android reports reduced motion as an animator duration scale of zero.
                Android.Content.Context? context = Android.App.Application.Context;

                if (context?.ContentResolver is not { } resolver)
                {
                    return false;
                }

                float scale = Android.Provider.Settings.Global.GetFloat(
                    resolver,
                    Android.Provider.Settings.Global.AnimatorDurationScale,
                    1f);

                return scale == 0f;
#elif IOS || MACCATALYST
                return UIKit.UIAccessibility.IsReduceMotionEnabled;
#elif WINDOWS
                return !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
#else
                return false;
#endif
            }
        }

        #endregion
    }
}
