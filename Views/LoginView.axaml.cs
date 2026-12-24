using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GymManagement.Views;

public partial class LoginView : UserControl
{
    // Blur radius (px) tại kích thước cửa sổ tham chiếu 1280x780 (cạnh ngắn 780).
    private const double BaseMinDimension = 780;
    private const double BaseBlurRadius = 24;
    private const double MinBlurRadius = 12;
    private const double MaxBlurRadius = 48;

    public LoginView()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        UpdateBackgroundBlur(e.NewSize);
    }

    private void UpdateBackgroundBlur(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0) return;
        if (BackgroundImage.Effect is not BlurEffect blur) return;

        // Tỷ lệ theo cạnh ngắn của cửa sổ để độ mờ luôn cân đối khi resize.
        var minDimension = Math.Min(size.Width, size.Height);
        var radius = minDimension / BaseMinDimension * BaseBlurRadius;
        blur.Radius = Math.Clamp(radius, MinBlurRadius, MaxBlurRadius);
    }
}
