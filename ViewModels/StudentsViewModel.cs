using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Models;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class StudentsViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly Action<Student> _openRenew;
    private readonly Action<string, bool> _notify;
    private readonly Action _onDataChanged;
    private readonly Action<string, Action> _requireSecondaryPassword;

    private Student? _editingStudent;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedFilter { get; set; } = "all";

    [ObservableProperty]
    public partial int TotalCount { get; set; }

    [ObservableProperty]
    public partial int FilteredCount { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool IsFilterAll { get; set; } = true;

    [ObservableProperty]
    public partial bool IsFilterActive { get; set; }

    [ObservableProperty]
    public partial bool IsFilterToday { get; set; }

    [ObservableProperty]
    public partial bool IsFilterExpired { get; set; }

    // Add / Edit modal state
    [ObservableProperty]
    public partial bool IsFormOpen { get; set; }

    [ObservableProperty]
    public partial bool IsEditMode { get; set; }

    // Chỉ tài khoản admin mới được sửa / xóa học viên; ToanGym chỉ được xem, thêm và gia hạn.
    [ObservableProperty]
    public partial bool CanManageStudents { get; set; }

    public bool IsAddMode => !IsEditMode;

    // Gói tập chọn nhanh khi thêm học viên (1, 3, 6, 12 tháng)
    [ObservableProperty]
    public partial int SelectedPackageMonths { get; set; } = 1;

    [ObservableProperty]
    public partial bool IsPackage1 { get; set; } = true;

    [ObservableProperty]
    public partial bool IsPackage3 { get; set; }

    [ObservableProperty]
    public partial bool IsPackage6 { get; set; }

    [ObservableProperty]
    public partial bool IsPackage12 { get; set; }

    public string FormExpiredDayText => FormExpiredDay?.ToString("dd/MM/yyyy") ?? "—";

    [ObservableProperty]
    public partial string FormTitle { get; set; } = "Thêm học viên mới";

    [ObservableProperty]
    public partial string FormLastName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FormFirstName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FormPhoneNumber { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTimeOffset? FormExpiredDay { get; set; } = DateTimeOffset.Now.AddMonths(1);

    [ObservableProperty]
    public partial DateTimeOffset? FormLastRegisterDate { get; set; } = DateTimeOffset.Now;

    [ObservableProperty]
    public partial string FormError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasFormError { get; set; }

    // Delete confirmation modal state
    [ObservableProperty]
    public partial bool IsDeleteDialogOpen { get; set; }

    [ObservableProperty]
    public partial StudentItemViewModel? StudentToDelete { get; set; }

    public ObservableCollection<StudentItemViewModel> Students { get; } = new();

    public StudentsViewModel(
        StudentService studentService,
        Action<Student> openRenew,
        Action<string, bool> notify,
        Action onDataChanged,
        Action<string, Action>? requireSecondaryPassword = null)
    {
        _studentService = studentService;
        _openRenew = openRenew;
        _notify = notify;
        _onDataChanged = onDataChanged;
        _requireSecondaryPassword = requireSecondaryPassword ?? ((_, action) => action());
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnIsEditModeChanged(bool value) => OnPropertyChanged(nameof(IsAddMode));

    partial void OnFormExpiredDayChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(FormExpiredDayText));

    partial void OnFormLastRegisterDateChanged(DateTimeOffset? value)
    {
        // Ở chế độ thêm mới, ngày kết thúc luôn tự tính từ ngày bắt đầu + gói tập.
        if (!IsEditMode)
            RecalculateExpiredFromPackage();
    }

    partial void OnSelectedPackageMonthsChanged(int value)
    {
        UpdatePackageHighlights();
        if (!IsEditMode)
            RecalculateExpiredFromPackage();
    }

    private void UpdatePackageHighlights()
    {
        IsPackage1 = SelectedPackageMonths == 1;
        IsPackage3 = SelectedPackageMonths == 3;
        IsPackage6 = SelectedPackageMonths == 6;
        IsPackage12 = SelectedPackageMonths == 12;
    }

    private void RecalculateExpiredFromPackage()
    {
        if (FormLastRegisterDate == null)
        {
            FormExpiredDay = null;
            return;
        }

        var startDate = FormLastRegisterDate.Value.Date;
        FormExpiredDay = new DateTimeOffset(
            startDate.AddMonths(Student.GetTotalMonthsWithBonus(SelectedPackageMonths)));
    }

    [RelayCommand]
    private void SelectPackage(string monthsText)
    {
        if (!int.TryParse(monthsText, out var months) || months <= 0)
            return;

        SelectedPackageMonths = months;
    }

    partial void OnSelectedFilterChanged(string value)
    {
        IsFilterAll = value == "all";
        IsFilterActive = value == "active";
        IsFilterToday = value == "today";
        IsFilterExpired = value == "expired";
        ApplyFilter();
    }

    public void Refresh()
    {
        TotalCount = _studentService.GetAll().Count;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var today = DateTime.Today;
        var source = string.IsNullOrWhiteSpace(SearchText)
            ? _studentService.GetAll().ToList()
            : _studentService.FindByName(SearchText);

        var filtered = SelectedFilter switch
        {
            "active" => source.Where(s => s.IsActive(today)),
            "today" => source.Where(s => s.IsExpiringToday(today)),
            "expired" => source.Where(s => s.IsExpired(today)),
            _ => source
        };

        Students.Clear();
        foreach (var student in filtered)
            Students.Add(new StudentItemViewModel(student, today));

        FilteredCount = Students.Count;
        IsEmpty = Students.Count == 0;
    }

    [RelayCommand]
    private void SetFilter(string filter)
    {
        SelectedFilter = filter;
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    [RelayCommand]
    public void OpenAddForm()
    {
        _editingStudent = null;
        IsEditMode = false;
        FormTitle = "Thêm học viên mới";
        FormLastName = string.Empty;
        FormFirstName = string.Empty;
        FormPhoneNumber = string.Empty;
        SelectedPackageMonths = 1;
        UpdatePackageHighlights();
        FormLastRegisterDate = new DateTimeOffset(DateTime.Today);
        RecalculateExpiredFromPackage();
        ClearFormError();
        IsFormOpen = true;
    }

    [RelayCommand]
    private void OpenEditForm(StudentItemViewModel? item)
    {
        if (!CanManageStudents)
        {
            _notify("Chỉ tài khoản admin mới có quyền sửa thông tin học viên.", true);
            return;
        }

        if (item == null) return;

        _editingStudent = item.Model;
        IsEditMode = true;
        FormTitle = "Chỉnh sửa thông tin học viên";
        FormLastName = item.LastName;
        FormFirstName = item.FirstName;
        FormPhoneNumber = item.PhoneNumber;
        FormLastRegisterDate = new DateTimeOffset(item.LastRegisterDate.Date);
        FormExpiredDay = new DateTimeOffset(item.ExpiredDay.Date);
        ClearFormError();
        IsFormOpen = true;
    }

    [RelayCommand]
    private void CloseForm()
    {
        IsFormOpen = false;
        ClearFormError();
    }

    [RelayCommand]
    private void SaveForm()
    {
        ClearFormError();

        if (IsEditMode && !CanManageStudents)
        {
            ShowFormError("Chỉ tài khoản admin mới có quyền chỉnh sửa học viên.");
            return;
        }

        if (string.IsNullOrWhiteSpace(FormFirstName))
        {
            ShowFormError("Vui lòng nhập tên học viên.");
            return;
        }

        if (FormExpiredDay == null)
        {
            ShowFormError("Vui lòng chọn ngày hết hạn.");
            return;
        }

        if (FormLastRegisterDate == null)
        {
            ShowFormError("Vui lòng chọn ngày đăng ký/gia hạn.");
            return;
        }

        Student studentToSave;
        bool isEdit = IsEditMode && _editingStudent != null;

        try
        {
            var expired = FormExpiredDay.Value.DateTime.Date;
            var registered = FormLastRegisterDate.Value.DateTime.Date;

            studentToSave = new Student(
                FormLastName,
                FormFirstName,
                FormPhoneNumber,
                expired,
                registered);
        }
        catch (Exception ex)
        {
            ShowFormError(ex.Message);
            return;
        }

        string actionDescription = isEdit
            ? "cập nhật thông tin học viên"
            : "thêm học viên mới";

        var editingStudent = isEdit ? _editingStudent : null;
        _requireSecondaryPassword(actionDescription, () => ExecuteSaveStudent(studentToSave, editingStudent));
    }

    private void ExecuteSaveStudent(Student studentToSave, Student? editingStudent)
    {
        try
        {
            if (editingStudent != null)
            {
                _studentService.UpdateStudent(
                    editingStudent,
                    studentToSave.LastName,
                    studentToSave.FirstName,
                    studentToSave.PhoneNumber,
                    studentToSave.ExpiredDay,
                    studentToSave.LastRegisterDate);
                IsFormOpen = false;
                _onDataChanged();
                _notify($"Đã cập nhật thông tin học viên {studentToSave.FullName}.", false);
            }
            else
            {
                _studentService.AddStudent(studentToSave);
                IsFormOpen = false;
                _onDataChanged();
                _notify($"Đã thêm học viên {studentToSave.FullName} thành công.", false);
            }
        }
        catch (Exception ex)
        {
            ShowFormError(ex.Message);
        }
    }

    [RelayCommand]
    private void RequestDelete(StudentItemViewModel? item)
    {
        if (!CanManageStudents)
        {
            _notify("Chỉ tài khoản admin mới có quyền xóa học viên.", true);
            return;
        }

        if (item == null) return;
        StudentToDelete = item;
        IsDeleteDialogOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteDialogOpen = false;
        StudentToDelete = null;
    }

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (!CanManageStudents)
        {
            IsDeleteDialogOpen = false;
            StudentToDelete = null;
            _notify("Chỉ tài khoản admin mới có quyền xóa học viên.", true);
            return;
        }

        if (StudentToDelete == null) return;

        var target = StudentToDelete;
        _requireSecondaryPassword("xóa học viên", () => ExecuteDeleteStudent(target));
    }

    private void ExecuteDeleteStudent(StudentItemViewModel target)
    {
        var name = target.FullName;

        try
        {
            if (_studentService.DeleteStudent(target.Model))
            {
                IsDeleteDialogOpen = false;
                StudentToDelete = null;
                _onDataChanged();
                _notify($"Đã xóa học viên {name}.", false);
            }
            else
            {
                IsDeleteDialogOpen = false;
                StudentToDelete = null;
                _notify("Không tìm thấy học viên để xóa.", true);
            }
        }
        catch (Exception ex)
        {
            IsDeleteDialogOpen = false;
            StudentToDelete = null;
            _notify($"Lỗi khi xóa: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void RenewStudent(StudentItemViewModel? item)
    {
        if (item != null)
            _openRenew(item.Model);
    }

    private void ShowFormError(string message)
    {
        FormError = message;
        HasFormError = true;
    }

    private void ClearFormError()
    {
        FormError = string.Empty;
        HasFormError = false;
    }
}
