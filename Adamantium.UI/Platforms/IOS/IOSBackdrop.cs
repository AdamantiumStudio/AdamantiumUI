using System;
using Adamantium.IOS.UIKit;
using Adamantium.Mathematics;
using Adamantium.UI.Controls;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Platforms.IOS;

/// <summary>Carries the color of a window's caption on under the status bar, where the window draws nothing; the status
/// bar and the keyboard are light or dark along with it. Main thread.</summary>
internal sealed class IOSBackdrop
{
    private readonly WindowBase _window;
    private readonly IntPtr _view;

    /// <param name="window">The window whose title bar it continues.</param>
    /// <param name="view">The view that shows behind what the window draws.</param>
    internal IOSBackdrop(WindowBase window, IntPtr view)
    {
        _window = window;
        _view = view;
        window.PropertyChanged += OnWindowPropertyChanged;
        Fill();
    }

    internal void Detach() => _window.PropertyChanged -= OnWindowPropertyChanged;

    private void OnWindowPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        if (e.Property == WindowBase.TitleBarBackgroundProperty ||
            e.Property == WindowBase.InactiveTitleBarBackgroundProperty || e.Property == WindowBase.IsActiveProperty)
        {
            Fill();
        }
    }

    private void Fill()
    {
        var brush = _window.IsActive ? _window.TitleBarBackground : _window.InactiveTitleBarBackground;
        if (brush is not SolidColorBrush { Color: var color })
        {
            return;
        }

        UIView.SetBackgroundColor(_view, UIColor.Create(color.R / 255.0, color.G / 255.0, color.B / 255.0, 1));
        UIView.SetDark(UIView.WindowOf(_view), IsDark(color));
    }

    // By how bright the eye finds the color (ITU-R BT.601).
    private static bool IsDark(Color color) => 0.299 * color.R + 0.587 * color.G + 0.114 * color.B < 128;
}
