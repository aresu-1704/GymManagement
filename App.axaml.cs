using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GymManagement.Services;
using GymManagement.ViewModels;
using GymManagement.Views;

namespace GymManagement;

public partial class App : Application
{
    private AuthApiService? _apiService;
    private RelayService? _relayService;
    private MainWindow? _mainWindow;
    private bool _isExiting;

    public AuthApiService? ApiService => _apiService;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Ứng dụng không tự thoát khi đóng cửa sổ: chỉ ẩn xuống khay hệ thống
            // để API và toàn bộ ứng dụng tiếp tục chạy ngầm.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // Relay USB dùng chung giữa API xác minh, phím F10 và trạng thái trên sidebar.
            var relayService = new RelayService();
            _relayService = relayService;

            var apiService = new AuthApiService(relayService);
            _apiService = apiService;

            // Khởi động API trên luồng nền để không chặn giao diện khởi động.
            try
            {
                Task.Run(() => apiService.StartAsync()).GetAwaiter().GetResult();
            }
            catch
            {
                // API lỗi không được làm ứng dụng không mở được
            }

            var mainWindow = new MainWindow
            {
                DataContext = new MainViewModel(apiService, relayService),
            };

            _mainWindow = mainWindow;
            desktop.MainWindow = mainWindow;
            desktop.ShutdownRequested += (_, _) =>
            {
                // Yêu cầu thoát thật sự từ hệ điều hành / Cmd+Q: không ẩn cửa sổ mà cho phép đóng.
                _isExiting = true;
                _mainWindow?.AllowClose();
                DisposeApiService();
            };
            desktop.Exit += (_, _) =>
            {
                _mainWindow?.AllowClose();
                DisposeApiService();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnTrayIconClicked(object? sender, EventArgs e)
    {
        ShowMainWindow();
    }

    private void OnTrayOpenClick(object? sender, EventArgs e)
    {
        ShowMainWindow();
    }

    private void OnTrayExitClick(object? sender, EventArgs e)
    {
        ExitApplication();
    }

    private void ShowMainWindow()
    {
        _mainWindow?.ShowFromBackground();
    }

    /// <summary>
    /// Thoát ứng dụng thực sự (dùng từ menu khay hệ thống): dừng API, cho phép đóng cửa sổ
    /// và kết thúc tiến trình.
    /// </summary>
    public void ExitApplication()
    {
        if (_isExiting)
            return;

        _isExiting = true;
        _mainWindow?.AllowClose();
        DisposeApiService();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    private void DisposeApiService()
    {
        var apiService = _apiService;
        _apiService = null;

        if (apiService != null)
        {
            try
            {
                apiService.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch
            {
                // Bỏ qua lỗi khi dừng API lúc thoát
            }
        }

        var relayService = _relayService;
        _relayService = null;

        if (relayService != null)
        {
            try
            {
                relayService.Dispose();
            }
            catch
            {
                // Bỏ qua lỗi khi đóng relay lúc thoát
            }
        }
    }
}
