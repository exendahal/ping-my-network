using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace PingMyNetwork.WinUI
{
    /// <summary>
    /// Makes views with a tap gesture reachable by Tab and opened by Enter or Space.
    /// </summary>
    internal static class KeyboardTap
    {
        #region Variables

        /// <summary>
        /// MAUI has no public way to raise a tap, so this calls its internal SendTapped.
        /// </summary>
        private static readonly MethodInfo? _SendTapped =
            typeof(TapGestureRecognizer).GetMethod("SendTapped", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The MAUI view behind each native view; weak so recycled views can be collected.
        /// </summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, View> _Views = [];

        #endregion

        #region Methods

        /// <summary>
        /// Adds the keyboard behaviour to every view handler.
        /// </summary>
        internal static void Register()
        {
            Microsoft.Maui.Handlers.ViewHandler.ViewMapper.AppendToMapping("KeyboardTap", static (handler, view) =>
            {
                if ((view is not View element) || (handler.PlatformView is not FrameworkElement native)
                    || !element.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
                {
                    return;
                }

                _Views.AddOrUpdate(native, element);
                native.IsTabStop = true;
                native.UseSystemFocusVisuals = true;
                native.KeyDown -= OnKeyDown;
                native.KeyDown += OnKeyDown;
            });
        }

        /// <summary>
        /// Raises the view's tap when Enter or Space is pressed on it.
        /// </summary>
        /// <param name="sender">The native view.</param>
        /// <param name="e">The key event.</param>
        private static void OnKeyDown(object sender, KeyRoutedEventArgs e)
        {
            // Keys from a focused child, such as a text box, belong to that child.
            if (!ReferenceEquals(e.OriginalSource, sender) || ((e.Key != VirtualKey.Enter) && (e.Key != VirtualKey.Space)))
            {
                return;
            }

            if (!_Views.TryGetValue((FrameworkElement)sender, out View? view)
                || (view.GestureRecognizers.OfType<TapGestureRecognizer>().FirstOrDefault() is not { } tap))
            {
                return;
            }

            e.Handled = true;
            Raise(tap, view);
        }

        /// <summary>
        /// Raises a tap, falling back to its command if SendTapped is unavailable.
        /// </summary>
        /// <param name="tap">The recognizer.</param>
        /// <param name="view">The tapped view.</param>
        private static void Raise(TapGestureRecognizer tap, View view)
        {
            if (_SendTapped is not null)
            {
                object?[] args = new object?[_SendTapped.GetParameters().Length];
                args[0] = view;
                _SendTapped.Invoke(tap, args);
                return;
            }

            if (tap.Command?.CanExecute(tap.CommandParameter) == true)
            {
                tap.Command.Execute(tap.CommandParameter);
            }
        }

        #endregion
    }
}
