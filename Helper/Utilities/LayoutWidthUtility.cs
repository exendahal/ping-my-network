using PingMyNetwork.Helper.Enums;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Maps a width in device-independent units to its width class.
    /// </summary>
    public static class LayoutWidthUtility
    {
        #region Variables

        /// <summary>
        /// Minimum width for Medium; below this is Compact.
        /// </summary>
        public const double MEDIUM_MIN = 600;

        /// <summary>
        /// Minimum width for Expanded.
        /// </summary>
        public const double EXPANDED_MIN = 1024;

        /// <summary>
        /// Minimum width for Large.
        /// </summary>
        public const double LARGE_MIN = 1440;

        #endregion

        #region Methods

        /// <summary>
        /// Returns the width class for a width.
        /// </summary>
        /// <param name="width">Width in device-independent units.</param>
        /// <returns>The width class.</returns>
        public static LayoutWidth From(double width)
        {
            if (width >= LARGE_MIN)
            {
                return LayoutWidth.Large;
            }

            if (width >= EXPANDED_MIN)
            {
                return LayoutWidth.Expanded;
            }

            return width >= MEDIUM_MIN ? LayoutWidth.Medium : LayoutWidth.Compact;
        }

        /// <summary>
        /// Whether the bottom tab bar shows at a width; desktop keeps the rail at every width.
        /// </summary>
        /// <param name="width">The window width.</param>
        /// <returns>True when the tab bar is shown instead of the rail.</returns>
        public static bool HasTabBar(double width)
        {
            return (DeviceInfo.Idiom != DeviceIdiom.Desktop) && (From(width) == LayoutWidth.Compact);
        }

        /// <summary>
        /// Returns the page padding for a width.
        /// </summary>
        /// <param name="width">The window width.</param>
        /// <returns>The padding token from Styles.xaml.</returns>
        public static Thickness PagePadding(double width)
        {
            string key = HasTabBar(width) ? "PagePaddingCompact" : "PagePaddingWide";

            return ResourceLookup.Get(key, new Thickness(16));
        }

        #endregion
    }
}
