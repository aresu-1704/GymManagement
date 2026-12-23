using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly Action _goToStudentsAdd;
    private readonly Action<Guid?> _goToRenew;
    private readonly Action _goToStatistics;

    [ObservableProperty]
    public partial int TotalStudents { get; set; }

    [ObservableProperty]
    public partial int ActiveStudents { get; set; }

    [ObservableProperty]
    public partial int ExpiredStudents { get; set; }

    [ObservableProperty]
    public partial int ExpiringTodayStudents { get; set; }

    [ObservableProperty]
    public partial int RegisteredThisMonth { get; set; }

    [ObservableProperty]
    public partial string CurrentMonthLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TodayLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasExpiringOrOverdue { get; set; }

    [ObservableProperty]
    public partial bool HasRecentActivity { get; set; }

    [ObservableProperty]
    public partial string DataFilePath { get; set; } = string.Empty;

    public ObservableCollection<StudentItemViewModel> AttentionStudents { get; } = new();
    public ObservableCollection<StudentItemViewModel> RecentStudents { get; } = new();

    public DashboardViewModel(
        StudentService studentService,
        Action goToStudentsAdd,
        Action<Guid?> goToRenew,
        Action goToStatistics)
    {
        _studentService = studentService;
        _goToStudentsAdd = goToStudentsAdd;
        _goToRenew = goToRenew;
        _goToStatistics = goToStatistics;
        Refresh();
    }

    public void Refresh()
    {
        var today = DateTime.Today;
        var stats = _studentService.GetDashboardStats(today);

        TotalStudents = stats.TotalStudents;
        ActiveStudents = stats.ActiveStudents;
        ExpiredStudents = stats.ExpiredStudents;
        ExpiringTodayStudents = stats.ExpiringTodayStudents;
        RegisteredThisMonth = stats.RegisteredOrRenewedThisMonth;
        CurrentMonthLabel = $"Tháng {today.Month:00}/{today.Year}";
        TodayLabel = $"Hôm nay, {today:dd/MM/yyyy}";
        DataFilePath = _studentService.DataFilePath;

        AttentionStudents.Clear();
        var attention = _studentService.GetExpiringTodayStudents(today)
            .Concat(_studentService.GetOverdueStudents(today))
            .Take(6)
            .Select(s => new StudentItemViewModel(s, today));
        foreach (var item in attention)
            AttentionStudents.Add(item);
        HasExpiringOrOverdue = AttentionStudents.Count > 0;

        RecentStudents.Clear();
        var recent = _studentService.GetAll()
            .OrderByDescending(s => s.LastRegisterDate)
            .ThenBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .Take(6)
            .Select(s => new StudentItemViewModel(s, today));
        foreach (var item in recent)
            RecentStudents.Add(item);
        HasRecentActivity = RecentStudents.Count > 0;
    }

    [RelayCommand]
    private void QuickAddStudent() => _goToStudentsAdd();

    [RelayCommand]
    private void QuickRenew() => _goToRenew(null);

    [RelayCommand]
    private void RenewStudent(StudentItemViewModel? item)
    {
        if (item != null)
            _goToRenew(item.Id);
    }

    [RelayCommand]
    private void OpenStatistics() => _goToStatistics();
}
