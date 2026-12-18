using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MotionControl.Core.Contracts;
using MotionControl.Windows;

namespace MotionControl.App.Views;

/// <summary>
/// Tri-mode click-through overlay: Crisp Ruby Laser Dot, Cinema Spotlight Cutout, and 200ms Click Ripple (Per-Monitor DPI V2).
/// Never steals focus, never triggers PowerPoint mouse toolbars, and hides immediately when inactive.
/// </summary>
public partial class LaserPointerOverlayWindow : Window
{
    private const double DefaultSpotlightRadiusDip = 118.0;
    private readonly DispatcherTimer _rippleHideTimer;

    public LaserPointerOverlayWindow()
    {
        InitializeComponent();
        _rippleHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(210) };
        _rippleHideTimer.Tick += (_, _) =>
        {
            _rippleHideTimer.Stop();
            if (ClickRippleRoot.Visibility == Visibility.Visible)
            {
                ClickRippleRoot.Visibility = Visibility.Collapsed;
                if (LaserDotRoot.Visibility != Visibility.Visible && SpotlightCanvas.Visibility != Visibility.Visible && IsVisible)
                {
                    Hide();
                }
            }
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32SystemBridge.MakeWindowNonActivatingOverlay(hwnd, clickThrough: true);
        };
        Closed += (_, _) => _rippleHideTimer.Stop();
    }

    public void UpdateLaser(LaserOverlayUpdate update)
    {
        if (!update.IsVisible)
        {
            if (_rippleHideTimer.IsEnabled)
                return;
            if (IsVisible)
                Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        double dipX = update.Position.X;
        double dipY = update.Position.Y;

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            var transformed = source.CompositionTarget.TransformFromDevice.Transform(
                new Point(update.Position.X, update.Position.Y));
            dipX = transformed.X;
            dipY = transformed.Y;
        }

        if (update.IsClickRipple)
        {
            SpotlightCanvas.Visibility = Visibility.Collapsed;
            LaserDotRoot.Visibility = Visibility.Collapsed;
            ClickRippleRoot.Visibility = Visibility.Visible;
            Width = 42;
            Height = 42;
            Left = dipX - 21.0;
            Top = dipY - 21.0;
            _rippleHideTimer.Stop();
            _rippleHideTimer.Start();
            return;
        }

        _rippleHideTimer.Stop();
        ClickRippleRoot.Visibility = Visibility.Collapsed;

        if (!update.IsSpotlightMode)
        {
            SpotlightCanvas.Visibility = Visibility.Collapsed;
            LaserDotRoot.Visibility = Visibility.Visible;
            Width = 36;
            Height = 36;
            Left = dipX - 18.0;
            Top = dipY - 18.0;
            return;
        }

        // Cinema Spotlight mode across virtual/primary screen bounds
        LaserDotRoot.Visibility = Visibility.Collapsed;
        SpotlightCanvas.Visibility = Visibility.Visible;

        var vLeft = SystemParameters.VirtualScreenLeft;
        var vTop = SystemParameters.VirtualScreenTop;
        var vWidth = Math.Max(800, SystemParameters.VirtualScreenWidth);
        var vHeight = Math.Max(600, SystemParameters.VirtualScreenHeight);

        Left = vLeft;
        Top = vTop;
        Width = vWidth;
        Height = vHeight;

        var localX = dipX - vLeft;
        var localY = dipY - vTop;

        var radius = Math.Clamp(
            update.SpotlightRadiusDip > 0 ? update.SpotlightRadiusDip : DefaultSpotlightRadiusDip,
            80.0,
            200.0);

        var screenRect = new RectangleGeometry(new Rect(0, 0, vWidth, vHeight));
        var hole = new EllipseGeometry(new Point(localX, localY), radius, radius);
        SpotlightVeilPath.Data = new CombinedGeometry(GeometryCombineMode.Exclude, screenRect, hole);

        SpotlightRim.Width = radius * 2.0;
        SpotlightRim.Height = radius * 2.0;
        Canvas.SetLeft(SpotlightRim, localX - radius);
        Canvas.SetTop(SpotlightRim, localY - radius);
    }
}
