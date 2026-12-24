using System;
using System.Collections.Generic;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Models;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly StudentService _studentService;
    private readonly Func<bool> _isAdmin;
    private readonly Action _onDataChanged;
    private readonly Action<string, bool> _notify;
    private readonly AuthApiService? _apiService;

    private List<Student> _pendingImportStudents = new();
    private bool _suppressStartupToggle;

    [ObservableProperty]
    public partial string DatabaseFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DatabaseFilePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DefaultDatabaseFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FolderInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int StudentCount { get; set; }

    [ObservableProperty]
    public partial bool IsImportConfirmOpen { get; set; }

    [ObservableProperty]
    public partial string PendingImportFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PendingImportPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int PendingImportCount { get; set; }

    // Khởi động cùng Windows
    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool IsStartupSupported { get; set; }

    [ObservableProperty]
    public partial string StartupStatusText { get; set; } = string.Empty;

    // Thông tin API xác minh học viên
    [ObservableProperty]
    public partial bool IsApiRunning { get; set; }

    [ObservableProperty]
    public partial string ApiStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ApiVerifyUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ApiRequestExample { get; set; } = string.Empty;

    public SettingsViewModel(
        StudentService studentService,
        Func<bool> isAdmin,
        Action onDataChanged,
        Action<string, bool> notify,
        AuthApiService? apiService = null)
    {
        _studentService = studentService;
        _isAdmin = isAdmin;
        _onDataChanged = onDataChanged;
        _notify = notify;
        _apiService = apiService;
        Refresh();
    }

    public void Refresh()
    {
        DatabaseFilePath = _studentService.DatabaseFilePath;
        DatabaseFolder = Path.GetDirectoryName(DatabaseFilePath) ?? string.Empty;
        FolderInput = DatabaseFolder;
        DefaultDatabaseFolder = DatabaseStorageSettings.DefaultFolder;
        StudentCount = _studentService.GetAll().Count;
        CancelImport();
        RefreshStartupState();
        RefreshApiState();
    }

    public void RefreshApiState()
    {
        if (_apiService is { IsRunning: true })
        {
            IsApiRunning = true;
            ApiStatusText = $"Đang chạy tại cổng {_apiService.Port}";
            ApiVerifyUrl = _apiService.VerifyUrl;
        }
        else
        {
            IsApiRunning = false;
            string error = _apiService?.LastError ?? string.Empty;
            ApiStatusText = string.IsNullOrWhiteSpace(error)
                ? "Chưa khởi động"
                : $"Không chạy: {error}";
            ApiVerifyUrl = AuthApiService.BuildVerifyUrl(AuthApiService.DefaultPort);
        }

        ApiRequestExample = "{\n  \"name\": \"Nguyễn Văn An\",\n  \"phone_number\": \"0901234567\"\n}";
    }

    public void RefreshStartupState()
    {
        IsStartupSupported = StartupService.IsSupported;

        _suppressStartupToggle = true;
        try
        {
            StartWithWindows = StartupService.IsEnabled;
        }
        finally
        {
            _suppressStartupToggle = false;
        }

        UpdateStartupStatusText();
    }

    private void UpdateStartupStatusText()
    {
        if (!IsStartupSupported)
        {
            StartupStatusText = "Tính năng khởi động cùng Windows chỉ hỗ trợ trên hệ điều hành Windows.";
            return;
        }

        StartupStatusText = StartWithWindows
            ? "Đang bật: ứng dụng sẽ tự khởi động cùng Windows."
            : "Đang tắt: ứng dụng không tự khởi động cùng Windows.";
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_suppressStartupToggle)
            return;

        if (!_isAdmin())
        {
            RevertStartupToggle();
            _notify("Chỉ tài khoản admin mới có quyền đổi cấu hình khởi động cùng Windows.", true);
            return;
        }

        try
        {
            StartupService.SetEnabled(value);
            UpdateStartupStatusText();
            _notify(value
                ? "Đã bật khởi động ứng dụng cùng Windows."
                : "Đã tắt khởi động ứng dụng cùng Windows.", false);
        }
        catch (Exception ex)
        {
            RevertStartupToggle();
            _notify($"Không thể cập nhật khởi động cùng Windows: {ex.Message}", true);
        }
    }

    private void RevertStartupToggle()
    {
        _suppressStartupToggle = true;
        try
        {
            StartWithWindows = StartupService.IsEnabled;
        }
        finally
        {
            _suppressStartupToggle = false;
        }

        UpdateStartupStatusText();
    }

    public void NotifyApiUrlCopied()
    {
        _notify("Đã sao chép địa chỉ API vào bộ nhớ tạm.", false);
    }

    [RelayCommand]
    private void ApplyFolderFromInput()
    {
        ApplyDatabaseFolder(FolderInput);
    }

    /// <summary>
    /// Đổi thư mục lưu CSDL và chuyển toàn bộ dữ liệu hiện tại sang CSDL mới.
    /// </summary>
    public void ApplyDatabaseFolder(string folderPath)
    {
        if (!_isAdmin())
        {
            _notify("Chỉ tài khoản admin mới có quyền cấu hình nơi lưu dữ liệu.", true);
            return;
        }

        if (string.IsNullOrWhiteSpace(folderPath))
        {
            _notify("Vui lòng nhập đường dẫn thư mục lưu dữ liệu.", true);
            return;
        }

        try
        {
            string normalizedFolder = Path.GetFullPath(folderPath.Trim());
            Directory.CreateDirectory(normalizedFolder);

            string targetPath = Path.Combine(normalizedFolder, DatabaseStorageSettings.DatabaseFileName);
            if (string.Equals(
                    Path.GetFullPath(_studentService.DatabaseFilePath),
                    Path.GetFullPath(targetPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                DatabaseStorageSettings.SaveFolder(normalizedFolder);
                Refresh();
                _notify("Đang sử dụng CSDL tại thư mục này.", false);
                return;
            }

            var newDatabase = new SqliteDatabaseService(targetPath);
            _studentService.SwitchDatabase(newDatabase, migrateCurrentData: true);
            DatabaseStorageSettings.SaveFolder(normalizedFolder);

            Refresh();
            _onDataChanged();
            _notify($"Đã chuyển nơi lưu CSDL đến {normalizedFolder} và mang theo toàn bộ dữ liệu.", false);
        }
        catch (Exception ex)
        {
            _notify($"Không thể đổi thư mục lưu CSDL: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void ResetDatabaseFolder()
    {
        if (!_isAdmin())
        {
            _notify("Chỉ tài khoản admin mới có quyền cấu hình nơi lưu dữ liệu.", true);
            return;
        }

        try
        {
            string defaultFolder = DatabaseStorageSettings.DefaultFolder;
            Directory.CreateDirectory(defaultFolder);
            string targetPath = Path.Combine(defaultFolder, DatabaseStorageSettings.DatabaseFileName);

            if (!string.Equals(
                    Path.GetFullPath(_studentService.DatabaseFilePath),
                    Path.GetFullPath(targetPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                var newDatabase = new SqliteDatabaseService(targetPath);
                _studentService.SwitchDatabase(newDatabase, migrateCurrentData: true);
            }

            DatabaseStorageSettings.ClearSavedFolder();
            Refresh();
            _onDataChanged();
            _notify("Đã đặt lại thư mục lưu CSDL về mặc định.", false);
        }
        catch (Exception ex)
        {
            _notify($"Không thể đặt lại thư mục lưu CSDL: {ex.Message}", true);
        }
    }

    /// <summary>
    /// Đọc file Excel và mở hộp thoại xác nhận trước khi ghi đè dữ liệu SQLite.
    /// </summary>
    public void PrepareImport(string excelPath)
    {
        if (!_isAdmin())
        {
            _notify("Chỉ tài khoản admin mới có quyền nhập dữ liệu từ Excel.", true);
            return;
        }

        try
        {
            var students = ExcelTransferService.ReadStudents(excelPath);

            _pendingImportStudents = students;
            PendingImportPath = excelPath;
            PendingImportFileName = Path.GetFileName(excelPath);
            PendingImportCount = students.Count;
            IsImportConfirmOpen = true;
        }
        catch (Exception ex)
        {
            _notify($"Không thể đọc file Excel: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void ConfirmImport()
    {
        if (!_isAdmin())
        {
            CancelImport();
            _notify("Chỉ tài khoản admin mới có quyền nhập dữ liệu từ Excel.", true);
            return;
        }

        try
        {
            int count = _pendingImportStudents.Count;
            string fileName = PendingImportFileName;

            _studentService.ReplaceAllStudents(_pendingImportStudents);
            CancelImport();
            Refresh();
            _onDataChanged();
            _notify($"Đã nhập {count} học viên từ {fileName} vào CSDL SQLite.", false);
        }
        catch (Exception ex)
        {
            CancelImport();
            _notify($"Không thể nhập dữ liệu từ Excel: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void CancelImport()
    {
        _pendingImportStudents = new List<Student>();
        PendingImportPath = string.Empty;
        PendingImportFileName = string.Empty;
        PendingImportCount = 0;
        IsImportConfirmOpen = false;
    }

    public void ExportExcel(string savePath)
    {
        if (!_isAdmin())
        {
            _notify("Chỉ tài khoản admin mới có quyền xuất dữ liệu ra Excel.", true);
            return;
        }

        if (string.IsNullOrWhiteSpace(savePath))
            return;

        try
        {
            string fullPath = savePath.Trim();
            if (!fullPath.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                fullPath += ".xlsx";

            var students = _studentService.GetAll();
            ExcelTransferService.ExportStudents(fullPath, students);
            _notify($"Đã xuất {students.Count} học viên ra file Excel: {Path.GetFileName(fullPath)}", false);
        }
        catch (Exception ex)
        {
            _notify($"Không thể xuất file Excel: {ex.Message}", true);
        }
    }
}
