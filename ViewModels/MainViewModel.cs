using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly RelayService _relayService;
    private readonly UpdateService _updateService = new();
    private CancellationTokenSource? _notificationCts;
    private DispatcherTimer? _updateTimer;
    private string? _dismissedUpdateTag;
    private string? _latestUpdateTag;
    private bool _isCheckingUpdate;
    private bool _isTogglingDoor;

    public LoginViewModel LoginVM { get; }
    public DashboardViewModel DashboardVM { get; }
    public StudentsViewModel StudentsVM { get; }
    public RenewViewModel RenewVM { get; }
    public StatisticsViewModel StatisticsVM { get; }
    public SettingsViewModel SettingsVM { get; }

    [ObservableProperty]
    public partial bool IsLoggedIn { get; set; }

    // Trạng thái cửa theo relay USB (đèn đỏ: đang đóng, đèn xanh: đang mở)
    [ObservableProperty]
    public partial bool IsDoorOpen { get; set; }

    public bool IsDoorClosed => !IsDoorOpen;

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; }

    [ObservableProperty]
    public partial string CurrentPageKey { get; set; } = "dashboard";

    [ObservableProperty]
    public partial string PageTitle { get; set; } = "Tổng quan";

    [ObservableProperty]
    public partial string PageSubtitle { get; set; } = "Theo dõi tình trạng hội viên phòng gym";

    [ObservableProperty]
    public partial bool IsNavDashboard { get; set; } = true;

    [ObservableProperty]
    public partial bool IsNavStudents { get; set; }

    [ObservableProperty]
    public partial bool IsNavRenew { get; set; }

    [ObservableProperty]
    public partial bool IsNavStatistics { get; set; }

    [ObservableProperty]
    public partial bool IsNavSettings { get; set; }

    // Phân quyền tài khoản đăng nhập
    [ObservableProperty]
    public partial bool IsAdmin { get; set; }

    [ObservableProperty]
    public partial string CurrentUsername { get; set; } = "admin";

    [ObservableProperty]
    public partial string UserRoleLabel { get; set; } = "Quản trị viên";

    [ObservableProperty]
    public partial string UserInitials { get; set; } = "AD";

    // Xác thực mật khẩu cấp 2 trước khi thêm / sửa / xóa / gia hạn học viên
    private Action? _pendingProtectedAction;

    [ObservableProperty]
    public partial bool IsSecondaryPasswordOpen { get; set; }

    [ObservableProperty]
    public partial string SecondaryPasswordTitle { get; set; } = "Xác thực thao tác";

    [ObservableProperty]
    public partial string SecondaryPasswordMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SecondaryPasswordError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSecondaryPasswordError { get; set; }

    // Inline notification banner
    [ObservableProperty]
    public partial bool HasNotification { get; set; }

    [ObservableProperty]
    public partial string NotificationMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsErrorNotification { get; set; }

    public string NotificationBackground => IsErrorNotification ? "#301014" : "#0D2818";
    public string NotificationBorder => IsErrorNotification ? "#991B1B" : "#166534";
    public string NotificationForeground => IsErrorNotification ? "#FCA5A5" : "#86EFAC";

    // Auto update notification
    [ObservableProperty]
    public partial bool HasUpdateAvailable { get; set; }

    [ObservableProperty]
    public partial string UpdateMessage { get; set; } = string.Empty;

    public string UpdateUrl { get; private set; } = UpdateService.ReleasesUrl;

    public string VersionText => $"Phiên bản {UpdateService.CurrentVersionText}";

    public MainViewModel(AuthApiService? authApiService = null, RelayService? relayService = null)
    {
        _relayService = relayService ?? new RelayService();
        _relayService.StateChanged += OnRelayStateChanged;

        SqliteDatabaseService database;
        try
        {
            database = new SqliteDatabaseService(DatabaseStorageSettings.GetDatabaseFilePath());
        }
        catch
        {
            // Nếu thư mục cấu hình không truy cập được, quay về thư mục mặc định
            database = new SqliteDatabaseService(
                Path.Combine(DatabaseStorageSettings.DefaultFolder, DatabaseStorageSettings.DatabaseFileName));
        }

        _studentService = new StudentService(database);

        // Lần đầu chuyển từ Excel sang SQLite: tự nhập dữ liệu từ file Excel cũ nếu có
        if (database.WasNewlyCreated)
            TryMigrateLegacyExcel();

        LoginVM = new LoginViewModel(OnLoginSucceeded);
        DashboardVM = new DashboardViewModel(
            _studentService,
            goToStudentsAdd: () =>
            {
                Navigate("students");
                StudentsVM!.OpenAddForm();
            },
            goToRenew: OpenRenewForStudent,
            goToStatistics: () => Navigate("statistics"));

        StudentsVM = new StudentsViewModel(
            _studentService,
            openRenew: id => OpenRenewForStudent(id),
            notify: ShowNotification,
            onDataChanged: RefreshAllPages,
            requireSecondaryPassword: RequestSecondaryPassword);

        RenewVM = new RenewViewModel(
            _studentService,
            notify: ShowNotification,
            onDataChanged: RefreshAllPages,
            requireSecondaryPassword: RequestSecondaryPassword);

        StatisticsVM = new StatisticsViewModel(
            _studentService,
            openRenew: id => OpenRenewForStudent(id));

        SettingsVM = new SettingsViewModel(
            _studentService,
            isAdmin: () => IsAdmin,
            onDataChanged: RefreshAllPages,
            notify: ShowNotification,
            apiService: authApiService,
            relayService: _relayService);

        IsDoorOpen = _relayService.IsOpen;
        CurrentPage = DashboardVM;
    }

    partial void OnIsDoorOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsDoorClosed));
    }

    private void OnRelayStateChanged(object? sender, EventArgs e)
    {
        // Sự kiện relay có thể phát từ luồng nền (API/hẹn giờ); cập nhật giao diện trên luồng UI.
        Dispatcher.UIThread.Post(RefreshRelayState);
    }

    private void RefreshRelayState()
    {
        IsDoorOpen = _relayService.IsOpen;
    }

    /// <summary>
    /// Đóng / mở cửa chủ động bằng phím F10.
    /// </summary>
    public async Task ToggleDoorAsync()
    {
        if (!IsLoggedIn || _isTogglingDoor)
            return;

        _isTogglingDoor = true;
        try
        {
            await _relayService.ToggleAsync();
            Dispatcher.UIThread.Post(RefreshRelayState);

            string error = _relayService.LastError;
            if (!string.IsNullOrWhiteSpace(error))
            {
                string message = $"Không thể điều khiển cửa: {error}";
                Dispatcher.UIThread.Post(() => ShowNotification(message, true));
            }
        }
        finally
        {
            _isTogglingDoor = false;
        }
    }

    private void TryMigrateLegacyExcel()
    {
        var candidates = new List<string>();

        try
        {
            string settingPath = DatabaseStorageSettings.LegacyExcelPathSetting;
            if (File.Exists(settingPath))
            {
                string savedPath = File.ReadAllText(settingPath).Trim();
                if (!string.IsNullOrWhiteSpace(savedPath))
                    candidates.Add(savedPath);
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc cấu hình Excel cũ
        }

        candidates.Add(Path.Combine(DatabaseStorageSettings.DefaultFolder, "DSHV.xlsx"));

        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
                continue;

            try
            {
                var imported = ExcelTransferService.ReadStudents(path);
                if (imported.Count > 0)
                {
                    _studentService.ReplaceAllStudents(imported);
                    break;
                }
            }
            catch
            {
                // File Excel cũ lỗi hoặc không đúng định dạng: bỏ qua để app vẫn khởi động
            }
        }
    }

    partial void OnIsErrorNotificationChanged(bool value)
    {
        OnPropertyChanged(nameof(NotificationBackground));
        OnPropertyChanged(nameof(NotificationBorder));
        OnPropertyChanged(nameof(NotificationForeground));
    }

    private void OnLoginSucceeded(UserRole role, string username)
    {
        bool isAdmin = role == UserRole.Admin;

        CurrentUsername = username;
        IsAdmin = isAdmin;
        UserRoleLabel = isAdmin ? "Quản trị viên" : "Nhân viên";
        UserInitials = BuildInitials(username);
        StudentsVM.CanManageStudents = isAdmin;

        _studentService.Reload();
        RefreshAllPages();
        IsLoggedIn = true;
        Navigate("dashboard");
        DismissNotification();
    }

    private static string BuildInitials(string username)
    {
        var trimmed = username?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return "US";

        return (trimmed.Length >= 2 ? trimmed[..2] : trimmed).ToUpperInvariant();
    }

    private void RefreshAllPages()
    {
        DashboardVM.Refresh();
        StudentsVM.Refresh();
        RenewVM.Refresh();
        StatisticsVM.Refresh();
        SettingsVM.Refresh();
    }

    private void OpenRenewForStudent(Guid? studentId)
    {
        Navigate("renew");
        if (studentId.HasValue)
            RenewVM.SelectStudentById(studentId.Value);
        else
            RenewVM.Refresh();
    }

    [RelayCommand]
    private void Navigate(string pageKey)
    {
        // Chỉ admin mới được vào trang cấu hình / dữ liệu
        if (pageKey == "settings" && !IsAdmin)
            pageKey = "dashboard";

        CurrentPageKey = pageKey;
        IsNavDashboard = pageKey == "dashboard";
        IsNavStudents = pageKey == "students";
        IsNavRenew = pageKey == "renew";
        IsNavStatistics = pageKey == "statistics";
        IsNavSettings = pageKey == "settings";

        switch (pageKey)
        {
            case "students":
                PageTitle = "Quản lý học viên";
                PageSubtitle = IsAdmin
                    ? "Thêm, sửa, xóa, tìm kiếm và theo dõi hạn tập"
                    : "Xem danh sách, thêm học viên mới và theo dõi hạn tập";
                StudentsVM.Refresh();
                CurrentPage = StudentsVM;
                break;
            case "renew":
                PageTitle = "Gia hạn học viên";
                PageSubtitle = "Cộng thêm tháng hoặc nhập ngày hết hạn mới";
                RenewVM.Refresh();
                CurrentPage = RenewVM;
                break;
            case "statistics":
                PageTitle = "Thống kê & Học viên quá hạn";
                PageSubtitle = "Lọc theo tháng/năm và xử lý nhanh hội viên quá hạn";
                StatisticsVM.Refresh();
                CurrentPage = StatisticsVM;
                break;
            case "settings":
                PageTitle = "Cấu hình & Dữ liệu";
                PageSubtitle = "CSDL SQLite, Excel, khởi động cùng Windows và API xác minh";
                SettingsVM.Refresh();
                CurrentPage = SettingsVM;
                break;
            default:
                PageTitle = "Tổng quan";
                PageSubtitle = "Theo dõi tình trạng hội viên phòng gym hôm nay";
                DashboardVM.Refresh();
                CurrentPage = DashboardVM;
                break;
        }
    }

    /// <summary>
    /// Kiểm tra phiên bản mới trên GitHub Releases (repo công khai) và hiện thông báo yêu cầu cập nhật.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        if (_isCheckingUpdate)
            return;

        _isCheckingUpdate = true;
        try
        {
            var info = await _updateService.GetLatestReleaseAsync();
            if (info == null)
                return;

            if (!UpdateService.IsNewerVersion(info.TagName, UpdateService.CurrentVersion))
                return;

            if (string.Equals(_dismissedUpdateTag, info.TagName, StringComparison.OrdinalIgnoreCase))
                return;

            _latestUpdateTag = info.TagName;
            UpdateUrl = info.ReleaseUrl;
            UpdateMessage =
                $"Đã có phiên bản {info.Version} mới trên Git (bạn đang dùng bản {UpdateService.CurrentVersionText}). " +
                "Vui lòng cập nhật để sử dụng phiên bản mới nhất.";
            HasUpdateAvailable = true;
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    public void StartUpdateCheckTimer()
    {
        if (_updateTimer != null)
            return;

        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync();
        _updateTimer.Start();
    }

    [RelayCommand]
    private void DismissUpdate()
    {
        _dismissedUpdateTag = _latestUpdateTag;
        HasUpdateAvailable = false;
    }

    [RelayCommand]
    private void Logout()
    {
        CancelSecondaryPassword();
        IsLoggedIn = false;
        IsAdmin = false;
        StudentsVM.CanManageStudents = false;
        LoginVM.Reset();
        DismissNotification();
    }

    /// <summary>
    /// Yêu cầu nhập mật khẩu cấp 2 trước khi thực hiện một hành động nhạy cảm.
    /// Hành động chỉ được chạy sau khi mật khẩu 4 chữ số được xác thực đúng.
    /// </summary>
    public void RequestSecondaryPassword(string actionDescription, Action action)
    {
        _pendingProtectedAction = action;
        SecondaryPasswordTitle = "Xác thực mật khẩu cấp 2";
        SecondaryPasswordMessage = $"Nhập mật khẩu cấp 2 để {actionDescription}.";
        SecondaryPasswordError = string.Empty;
        HasSecondaryPasswordError = false;
        IsSecondaryPasswordOpen = true;
    }

    public bool VerifySecondaryPassword(string? code)
    {
        if (!IsSecondaryPasswordOpen || _pendingProtectedAction == null)
            return false;

        if (!AuthService.ValidateSecondaryPassword(code))
        {
            SetSecondaryPasswordError("Mật khẩu cấp 2 không đúng. Vui lòng nhập lại.");
            return false;
        }

        IsSecondaryPasswordOpen = false;
        SecondaryPasswordError = string.Empty;
        HasSecondaryPasswordError = false;

        var action = _pendingProtectedAction;
        _pendingProtectedAction = null;
        action?.Invoke();
        return true;
    }

    public void SetSecondaryPasswordError(string message)
    {
        SecondaryPasswordError = message;
        HasSecondaryPasswordError = true;
    }

    public void ClearSecondaryPasswordError()
    {
        if (!HasSecondaryPasswordError && string.IsNullOrEmpty(SecondaryPasswordError))
            return;

        SecondaryPasswordError = string.Empty;
        HasSecondaryPasswordError = false;
    }

    public void CancelSecondaryPassword()
    {
        _pendingProtectedAction = null;
        IsSecondaryPasswordOpen = false;
        SecondaryPasswordError = string.Empty;
        HasSecondaryPasswordError = false;
    }

    [RelayCommand]
    private void DismissNotification()
    {
        _notificationCts?.Cancel();
        _notificationCts?.Dispose();
        _notificationCts = null;
        HasNotification = false;
        NotificationMessage = string.Empty;
    }

    public async void ShowNotification(string message, bool isError)
    {
        _notificationCts?.Cancel();
        _notificationCts?.Dispose();
        var cts = new CancellationTokenSource();
        _notificationCts = cts;

        NotificationMessage = message;
        IsErrorNotification = isError;
        HasNotification = true;

        try
        {
            await Task.Delay(2000, cts.Token);
            if (!cts.IsCancellationRequested && _notificationCts == cts)
            {
                HasNotification = false;
                NotificationMessage = string.Empty;
            }
        }
        catch (TaskCanceledException)
        {
            // Có thông báo mới thay thế trước khi hết 2 giây
        }
    }
}
