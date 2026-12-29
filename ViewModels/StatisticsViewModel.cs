using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Models;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public class MonthOption
{
    public int Value { get; }
    public string Label { get; }

    public MonthOption(int value)
    {
        Value = value;
        Label = $"Tháng {value:00}";
    }

    public override string ToString() => Label;
}

public class MonthlyBarItem
{
    public string MonthLabel { get; set; } = string.Empty;
    public int Count { get; set; }
    public double BarHeight { get; set; }
    public bool IsSelected { get; set; }
    public string FillColor => IsSelected ? "#EF4444" : "#3F1F24";
    public string TextColor => IsSelected ? "#FCA5A5" : "#94A3B8";
}

public partial class StatisticsViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly Action<Student> _openRenew;

    [ObservableProperty]
    public partial MonthOption? SelectedMonth { get; set; }

    [ObservableProperty]
    public partial int SelectedYear { get; set; }

    [ObservableProperty]
    public partial int MonthlyCount { get; set; }

    [ObservableProperty]
    public partial string SelectedPeriodLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMonthlyStudents { get; set; }

    [ObservableProperty]
    public partial int OverdueCount { get; set; }

    [ObservableProperty]
    public partial bool HasOverdueStudents { get; set; }

    public ObservableCollection<MonthOption> Months { get; } = new();
    public ObservableCollection<int> Years { get; } = new();
    public ObservableCollection<StudentItemViewModel> MonthlyStudents { get; } = new();
    public ObservableCollection<StudentItemViewModel> OverdueStudents { get; } = new();
    public ObservableCollection<MonthlyBarItem> YearlyBars { get; } = new();

    private bool _initializing;

    public StatisticsViewModel(StudentService studentService, Action<Student> openRenew)
    {
        _studentService = studentService;
        _openRenew = openRenew;

        _initializing = true;
        for (int m = 1; m <= 12; m++)
            Months.Add(new MonthOption(m));

        SelectedYear = DateTime.Today.Year;
        SelectedMonth = Months.First(m => m.Value == DateTime.Today.Month);
        _initializing = false;

        Refresh();
    }

    partial void OnSelectedMonthChanged(MonthOption? value)
    {
        if (!_initializing)
            RefreshMonthly();
    }

    partial void OnSelectedYearChanged(int value)
    {
        if (!_initializing)
            RefreshMonthly();
    }

    public void Refresh()
    {
        _initializing = true;
        int prevYear = SelectedYear;
        Years.Clear();
        foreach (var y in _studentService.GetAvailableYears())
            Years.Add(y);
        SelectedYear = Years.Contains(prevYear) ? prevYear : DateTime.Today.Year;
        SelectedMonth ??= Months.First(m => m.Value == DateTime.Today.Month);
        _initializing = false;

        RefreshMonthly();
        RefreshOverdue();
    }

    private void RefreshMonthly()
    {
        int month = SelectedMonth?.Value ?? DateTime.Today.Month;
        int year = SelectedYear == 0 ? DateTime.Today.Year : SelectedYear;
        var today = DateTime.Today;

        SelectedPeriodLabel = $"Tháng {month:00}/{year}";

        var list = _studentService.GetRegisteredOrRenewedInMonth(month, year);
        MonthlyStudents.Clear();
        foreach (var s in list)
            MonthlyStudents.Add(new StudentItemViewModel(s, today));

        MonthlyCount = MonthlyStudents.Count;
        HasMonthlyStudents = MonthlyStudents.Count > 0;

        // Build 12-month bar overview for selected year
        var counts = Enumerable.Range(1, 12)
            .Select(m => _studentService.GetRegisteredOrRenewedInMonth(m, year).Count)
            .ToArray();
        int maxCount = Math.Max(1, counts.Max());

        YearlyBars.Clear();
        for (int m = 1; m <= 12; m++)
        {
            int c = counts[m - 1];
            YearlyBars.Add(new MonthlyBarItem
            {
                MonthLabel = $"T{m}",
                Count = c,
                BarHeight = c == 0 ? 4 : Math.Max(12, (double)c / maxCount * 76),
                IsSelected = m == month
            });
        }
    }

    private void RefreshOverdue()
    {
        var today = DateTime.Today;
        var overdue = _studentService.GetOverdueStudents(today);

        OverdueStudents.Clear();
        foreach (var s in overdue)
            OverdueStudents.Add(new StudentItemViewModel(s, today));

        OverdueCount = OverdueStudents.Count;
        HasOverdueStudents = OverdueStudents.Count > 0;
    }

    [RelayCommand]
    private void ResetToCurrentMonth()
    {
        _initializing = true;
        SelectedYear = DateTime.Today.Year;
        SelectedMonth = Months.First(m => m.Value == DateTime.Today.Month);
        _initializing = false;
        RefreshMonthly();
    }

    [RelayCommand]
    private void RenewNow(StudentItemViewModel? item)
    {
        if (item != null)
            _openRenew(item.Model);
    }
}
