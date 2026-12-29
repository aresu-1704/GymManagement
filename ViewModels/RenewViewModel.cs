using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Models;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class RenewViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly Action<string, bool> _notify;
    private readonly Action _onDataChanged;
    private readonly Action<string, Action> _requireSecondaryPassword;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial StudentItemViewModel? SelectedStudent { get; set; }

    [ObservableProperty]
    public partial bool HasSelectedStudent { get; set; }

    [ObservableProperty]
    public partial bool IsEmptyList { get; set; }

    // Mode: "1", "3", "6", "12", "custom", "date"
    [ObservableProperty]
    public partial string SelectedMode { get; set; } = "3";

    [ObservableProperty]
    public partial bool IsMode1 { get; set; }

    [ObservableProperty]
    public partial bool IsMode3 { get; set; } = true;

    [ObservableProperty]
    public partial bool IsMode6 { get; set; }

    [ObservableProperty]
    public partial bool IsMode12 { get; set; }

    [ObservableProperty]
    public partial bool IsModeCustom { get; set; }

    [ObservableProperty]
    public partial bool IsModeDate { get; set; }

    [ObservableProperty]
    public partial string CustomMonthsText { get; set; } = "2";

    [ObservableProperty]
    public partial DateTimeOffset? SpecificDate { get; set; } = DateTimeOffset.Now.AddMonths(1);

    [ObservableProperty]
    public partial string PreviewNewExpiredText { get; set; } = "—";

    [ObservableProperty]
    public partial string PreviewRegisterDateText { get; set; } = DateTime.Today.ToString("dd/MM/yyyy");

    [ObservableProperty]
    public partial string PreviewNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial bool CanConfirm { get; set; }

    public ObservableCollection<StudentItemViewModel> StudentChoices { get; } = new();

    public RenewViewModel(
        StudentService studentService,
        Action<string, bool> notify,
        Action onDataChanged,
        Action<string, Action>? requireSecondaryPassword = null)
    {
        _studentService = studentService;
        _notify = notify;
        _onDataChanged = onDataChanged;
        _requireSecondaryPassword = requireSecondaryPassword ?? ((_, action) => action());
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => LoadChoices(SelectedStudent?.Model);

    partial void OnSelectedStudentChanged(StudentItemViewModel? value)
    {
        HasSelectedStudent = value != null;
        if (value != null)
        {
            SpecificDate = new DateTimeOffset(value.Model.CalculateRenewedExpiredDay(1));
        }
        UpdatePreview();
    }

    partial void OnSelectedModeChanged(string value)
    {
        IsMode1 = value == "1";
        IsMode3 = value == "3";
        IsMode6 = value == "6";
        IsMode12 = value == "12";
        IsModeCustom = value == "custom";
        IsModeDate = value == "date";
        UpdatePreview();
    }

    partial void OnCustomMonthsTextChanged(string value) => UpdatePreview();
    partial void OnSpecificDateChanged(DateTimeOffset? value) => UpdatePreview();

    public void Refresh(Student? selectStudent = null)
    {
        LoadChoices(selectStudent ?? SelectedStudent?.Model);
        UpdatePreview();
    }

    public void SelectStudent(Student student)
    {
        SearchText = string.Empty;
        LoadChoices(student);
        UpdatePreview();
    }

    private void LoadChoices(Student? preferredStudent)
    {
        var today = DateTime.Today;
        var list = string.IsNullOrWhiteSpace(SearchText)
            ? _studentService.GetAll().ToList()
            : _studentService.FindByName(SearchText);

        StudentChoices.Clear();
        foreach (var s in list)
            StudentChoices.Add(new StudentItemViewModel(s, today));

        IsEmptyList = StudentChoices.Count == 0;

        if (preferredStudent != null)
        {
            SelectedStudent = StudentChoices.FirstOrDefault(s => ReferenceEquals(s.Model, preferredStudent))
                ?? StudentChoices.FirstOrDefault();
        }
        else if (SelectedStudent == null)
        {
            SelectedStudent = StudentChoices.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void SelectMode(string mode)
    {
        SelectedMode = mode;
    }

    private void UpdatePreview()
    {
        ClearError();
        PreviewRegisterDateText = DateTime.Today.ToString("dd/MM/yyyy");

        if (SelectedStudent == null)
        {
            PreviewNewExpiredText = "—";
            PreviewNote = "Vui lòng chọn một học viên để xem ngày hết hạn mới.";
            CanConfirm = false;
            return;
        }

        var student = SelectedStudent.Model;
        bool isOverdue = student.IsExpired(DateTime.Today);

        if (SelectedMode == "date")
        {
            if (SpecificDate == null)
            {
                PreviewNewExpiredText = "—";
                PreviewNote = "Vui lòng chọn ngày hết hạn cụ thể.";
                CanConfirm = false;
                return;
            }

            var target = SpecificDate.Value.DateTime.Date;
            PreviewNewExpiredText = target.ToString("dd/MM/yyyy");
            if (target < DateTime.Today)
            {
                ShowError("Ngày hết hạn mới không được trước ngày hôm nay.");
                PreviewNote = string.Empty;
                CanConfirm = false;
                return;
            }

            PreviewNote = $"Đặt ngày hết hạn cụ thể là {target:dd/MM/yyyy}.";
            CanConfirm = true;
            return;
        }

        int months;
        if (SelectedMode == "custom")
        {
            if (!int.TryParse(CustomMonthsText?.Trim(), out months) || months <= 0 || months > 120)
            {
                PreviewNewExpiredText = "—";
                ShowError("Vui lòng nhập số tháng hợp lệ (từ 1 đến 120).");
                PreviewNote = string.Empty;
                CanConfirm = false;
                return;
            }
        }
        else if (!int.TryParse(SelectedMode, out months))
        {
            months = 1;
        }

        int bonusMonths = Models.Student.GetBonusMonths(months);
        int totalMonths = Models.Student.GetTotalMonthsWithBonus(months);
        string packageText = bonusMonths > 0
            ? $"{months} tháng + tặng {bonusMonths} tháng = {totalMonths} tháng"
            : $"{totalMonths} tháng";
        var renewalStartDate = student.CalculateRenewalStartDate();
        var newDate = student.CalculateRenewedExpiredDay(months);
        PreviewNewExpiredText = newDate.ToString("dd/MM/yyyy");
        PreviewNote = isOverdue
            ? $"Học viên đã quá hạn {SelectedStudent.OverdueDays} ngày nên tính {packageText} từ hôm nay ({DateTime.Today:dd/MM/yyyy})."
            : $"Bắt đầu từ {renewalStartDate:dd/MM/yyyy} (sau ngày hết hạn {student.ExpiredDay:dd/MM/yyyy}), gia hạn {packageText}.";
        CanConfirm = true;
    }

    [RelayCommand]
    private void ConfirmRenew()
    {
        ClearError();

        if (SelectedStudent == null)
        {
            ShowError("Vui lòng chọn học viên cần gia hạn.");
            return;
        }

        var student = SelectedStudent.Model;
        var name = SelectedStudent.FullName;
        bool isDateMode = SelectedMode == "date";
        int months = 0;
        DateTime targetDate = default;

        if (isDateMode)
        {
            if (SpecificDate == null)
            {
                ShowError("Vui lòng chọn ngày hết hạn cụ thể.");
                return;
            }

            targetDate = SpecificDate.Value.DateTime.Date;
            if (targetDate < DateTime.Today)
            {
                ShowError("Ngày hết hạn mới không được trước ngày hôm nay.");
                return;
            }
        }
        else
        {
            if (SelectedMode == "custom")
            {
                if (!int.TryParse(CustomMonthsText?.Trim(), out months) || months <= 0 || months > 120)
                {
                    ShowError("Vui lòng nhập số tháng hợp lệ (từ 1 đến 120).");
                    return;
                }
            }
            else if (!int.TryParse(SelectedMode, out months) || months <= 0)
            {
                ShowError("Gói gia hạn không hợp lệ.");
                return;
            }
        }

        _requireSecondaryPassword("gia hạn học viên", () =>
            ExecuteRenew(student, name, isDateMode, months, targetDate));
    }

    private void ExecuteRenew(Student student, string name, bool isDateMode, int months, DateTime targetDate)
    {
        try
        {
            Student updated = isDateMode
                ? _studentService.RenewStudentToDate(student, targetDate)
                : _studentService.RenewStudent(student, months);

            _onDataChanged();
            SelectStudent(updated);
            _notify($"Đã gia hạn thành công cho {name}. Hạn mới: {updated.ExpiredDay:dd/MM/yyyy}.", false);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasError = true;
    }

    private void ClearError()
    {
        ErrorMessage = string.Empty;
        HasError = false;
    }
}
