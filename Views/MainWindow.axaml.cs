using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GymManagement.ViewModels;

namespace GymManagement.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        KeyDown += OnWindowKeyDown;
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        // Tự động mở toàn màn hình khi khởi động ứng dụng (giống nhấn F11).
        if (WindowState != WindowState.FullScreen)
            WindowState = WindowState.FullScreen;

        if (DataContext is not MainViewModel vm)
            return;

        vm.StartUpdateCheckTimer();
        await vm.CheckForUpdatesAsync();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F11)
            return;

        WindowState = WindowState == WindowState.FullScreen
            ? WindowState.Normal
            : WindowState.FullScreen;
        e.Handled = true;
    }

    private async void OnOpenUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
            return;

        if (Uri.TryCreate(vm.UpdateUrl, UriKind.Absolute, out var uri))
            await topLevel.Launcher.LaunchUriAsync(uri);
    }
}
