namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Start-aligns a width-capped column on Windows; other platforms keep it centred.
    /// </summary>
    /// <remarks>
    /// A Windows scroll view measures with unlimited width, so the column gets an explicit width from its parent.
    /// </remarks>
    public static class ContentColumn
    {
        #region Variables

        /// <summary>
        /// Set to true on a view with a MaximumWidthRequest.
        /// </summary>
        public static readonly BindableProperty IsStartAlignedProperty = BindableProperty.CreateAttached(
            "IsStartAligned",
            typeof(bool),
            typeof(ContentColumn),
            false,
            propertyChanged: OnIsStartAlignedChanged);

        #endregion

        #region Methods

        /// <summary>
        /// Reads the property.
        /// </summary>
        /// <param name="view">The column.</param>
        /// <returns>Whether it is start-aligned.</returns>
        public static bool GetIsStartAligned(BindableObject view)
        {
            return (bool)view.GetValue(IsStartAlignedProperty);
        }

        /// <summary>
        /// Sets the property.
        /// </summary>
        /// <param name="view">The column.</param>
        /// <param name="value">Whether it is start-aligned.</param>
        public static void SetIsStartAligned(BindableObject view, bool value)
        {
            view.SetValue(IsStartAlignedProperty, value);
        }

        /// <summary>
        /// Makes the column follow its parent's width on Windows.
        /// </summary>
        /// <param name="bindable">The column.</param>
        /// <param name="oldValue">Unused.</param>
        /// <param name="newValue">Whether it is start-aligned.</param>
        private static void OnIsStartAlignedChanged(BindableObject bindable, object oldValue, object newValue)
        {
            if ((DeviceInfo.Platform != DevicePlatform.WinUI) || (bindable is not View column) || !(bool)newValue)
            {
                return;
            }

            column.HorizontalOptions = LayoutOptions.Start;
            column.ParentChanged += (_, _) =>
            {
                if (column.Parent is VisualElement parent)
                {
                    parent.SizeChanged += (_, _) => Fit(column, parent);
                    Fit(column, parent);
                }
            };
        }

        /// <summary>
        /// Gives the column the parent's width, up to its maximum.
        /// </summary>
        /// <param name="column">The column.</param>
        /// <param name="parent">Its parent.</param>
        private static void Fit(View column, VisualElement parent)
        {
            Thickness padding = parent is Layout layout ? layout.Padding : default;
            double available = parent.Width - padding.HorizontalThickness - column.Margin.HorizontalThickness;

            if (available > 0)
            {
                column.WidthRequest = Math.Min(available, column.MaximumWidthRequest);
            }
        }

        #endregion
    }
}
