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
    private readonly Action<Guid> _openRenew;
    private readonly Action<string, bool> _notify;
    private readonly Action _onDataChanged;

    private Guid? _editingStudentId;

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
        Action<Guid> openRenew,
        Action<string, bool> notify,
        Action onDataChanged)
    {
        _studentService = studentService;
        _openRenew = openRenew;
        _notify = notify;
        _onDataChanged = onDataChanged;
        Refresh();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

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
        _editingStudentId = null;
        IsEditMode = false;
        FormTitle = "Thêm học viên mới";
        FormLastName = string.Empty;
        FormFirstName = string.Empty;
        FormPhoneNumber = string.Empty;
        FormLastRegisterDate = new DateTimeOffset(DateTime.Today);
        FormExpiredDay = new DateTimeOffset(DateTime.Today.AddMonths(1));
        ClearFormError();
        IsFormOpen = true;
    }

    [RelayCommand]
    private void OpenEditForm(StudentItemViewModel? item)
    {
        if (item == null) return;

        _editingStudentId = item.Id;
        IsEditMode = true;
        FormTitle = "Chỉnh sửa thông tin học viên";
        FormLastName = item.LastName;
        FormFirstName = item.FirstName;
        FormPhoneNumber = item.PhoneNumber;
        FormExpiredDay = new DateTimeOffset(item.ExpiredDay.Date);
        FormLastRegisterDate = new DateTimeOffset(item.LastRegisterDate.Date);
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

        try
        {
            var expired = FormExpiredDay.Value.DateTime.Date;
            var registered = FormLastRegisterDate.Value.DateTime.Date;

            if (IsEditMode && _editingStudentId.HasValue)
            {
                var updated = new Student(
                    _editingStudentId.Value,
                    FormLastName,
                    FormFirstName,
                    FormPhoneNumber,
                    expired,
                    registered);

                _studentService.UpdateStudent(updated);
                IsFormOpen = false;
                _onDataChanged();
                _notify($"Đã cập nhật thông tin học viên {updated.FullName}.", false);
            }
            else
            {
                var created = new Student(
                    FormLastName,
                    FormFirstName,
                    FormPhoneNumber,
                    expired,
                    registered);

                _studentService.AddStudent(created);
                IsFormOpen = false;
                _onDataChanged();
                _notify($"Đã thêm học viên {created.FullName} thành công.", false);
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
        if (StudentToDelete == null) return;

        var name = StudentToDelete.FullName;
        var id = StudentToDelete.Id;

        try
        {
            if (_studentService.DeleteStudent(id))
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
            _openRenew(item.Id);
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
