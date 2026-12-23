using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private CancellationTokenSource? _notificationCts;

    public LoginViewModel LoginVM { get; }
    public DashboardViewModel DashboardVM { get; }
    public StudentsViewModel StudentsVM { get; }
    public RenewViewModel RenewVM { get; }
    public StatisticsViewModel StatisticsVM { get; }

    [ObservableProperty]
    public partial bool IsLoggedIn { get; set; }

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

    public string DataFilePath => _studentService.DataFilePath;

    public MainViewModel()
    {
        _studentService = new StudentService(new ExcelService());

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
            onDataChanged: RefreshAllPages);

        RenewVM = new RenewViewModel(
            _studentService,
            notify: ShowNotification,
            onDataChanged: RefreshAllPages);

        StatisticsVM = new StatisticsViewModel(
            _studentService,
            openRenew: id => OpenRenewForStudent(id));

        CurrentPage = DashboardVM;
    }

    partial void OnIsErrorNotificationChanged(bool value)
    {
        OnPropertyChanged(nameof(NotificationBackground));
        OnPropertyChanged(nameof(NotificationBorder));
        OnPropertyChanged(nameof(NotificationForeground));
    }

    private void OnLoginSucceeded()
    {
        _studentService.Reload();
        RefreshAllPages();
        IsLoggedIn = true;
        Navigate("dashboard");
        DismissNotification();
    }

    private void RefreshAllPages()
    {
        DashboardVM.Refresh();
        StudentsVM.Refresh();
        RenewVM.Refresh();
        StatisticsVM.Refresh();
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
        CurrentPageKey = pageKey;
        IsNavDashboard = pageKey == "dashboard";
        IsNavStudents = pageKey == "students";
        IsNavRenew = pageKey == "renew";
        IsNavStatistics = pageKey == "statistics";

        switch (pageKey)
        {
            case "students":
                PageTitle = "Quản lý học viên";
                PageSubtitle = "Thêm, sửa, xóa, tìm kiếm và theo dõi hạn tập";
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
            default:
                PageTitle = "Tổng quan";
                PageSubtitle = "Theo dõi tình trạng hội viên phòng gym hôm nay";
                DashboardVM.Refresh();
                CurrentPage = DashboardVM;
                break;
        }
    }

    [RelayCommand]
    private void RefreshData()
    {
        _studentService.Reload();
        RefreshAllPages();
        ShowNotification("Đã tải lại dữ liệu từ file Excel.", false);
    }

    [RelayCommand]
    private void Logout()
    {
        IsLoggedIn = false;
        LoginVM.Reset();
        DismissNotification();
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
