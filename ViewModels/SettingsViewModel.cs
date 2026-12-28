using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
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
    private readonly RelayService? _relayService;

    private List<Student> _pendingImportStudents = new();
    private bool _suppressStartupToggle;
    private bool _suppressRelayPortChange;
    private bool _suppressRelayChannelChange;
    private bool _suppressRelayConnectionChange;

    public const string AutoRelayPortOption = "Tự động phát hiện";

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

    // Danh sách số điện thoại luôn trả về true trong API
    [ObservableProperty]
    public partial string AlwaysTruePhonesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AlwaysTruePhonesFilePath { get; set; } = string.Empty;

    // Cấu hình cổng COM cho relay USB
    public ObservableCollection<string> RelayPortOptions { get; } = new();

    [ObservableProperty]
    public partial string SelectedRelayPort { get; set; } = AutoRelayPortOption;

    // Chỉ số kết nối relay trên ComboBox: 0 = Tự động (ưu tiên HID), 1 = USB HID, 2 = Cổng COM serial
    [ObservableProperty]
    public partial int SelectedRelayConnectionIndex { get; set; }

    // Chỉ số kênh relay trên ComboBox: 0 = Kênh 1, 1 = Kênh 2
    [ObservableProperty]
    public partial int SelectedRelayChannelIndex { get; set; }

    [ObservableProperty]
    public partial string RelayPortStatusText { get; set; } = string.Empty;

    public SettingsViewModel(
        StudentService studentService,
        Func<bool> isAdmin,
        Action onDataChanged,
        Action<string, bool> notify,
        AuthApiService? apiService = null,
        RelayService? relayService = null)
    {
        _studentService = studentService;
        _isAdmin = isAdmin;
        _onDataChanged = onDataChanged;
        _notify = notify;
        _apiService = apiService;
        _relayService = relayService;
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
        RefreshRelayPortState();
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
        AlwaysTruePhonesText = string.Join(Environment.NewLine, AuthApiService.LoadAlwaysTruePhones());
        AlwaysTruePhonesFilePath = AuthApiService.AlwaysTruePhonesFilePath;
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
    private void SaveAlwaysTruePhones()
    {
        if (!_isAdmin())
        {
            _notify("Chỉ tài khoản admin mới có quyền cấu hình danh sách số luôn trả về true.", true);
            return;
        }

        try
        {
            var phones = AuthApiService.ParseAlwaysTruePhones(AlwaysTruePhonesText);
            AuthApiService.SaveAlwaysTruePhones(phones);
            AlwaysTruePhonesText = string.Join(Environment.NewLine, phones);
            AlwaysTruePhonesFilePath = AuthApiService.AlwaysTruePhonesFilePath;
            _notify(
                phones.Count == 0
                    ? "Đã xóa danh sách số luôn trả về true."
                    : $"Đã lưu {phones.Count} số điện thoại luôn trả về true.",
                false);
        }
        catch (Exception ex)
        {
            _notify($"Không thể lưu danh sách số luôn trả về true: {ex.Message}", true);
        }
    }

    private string? GetConfiguredRelayPort()
        => _relayService?.ConfiguredPort ?? UsbSerialRelayTransport.ReadConfiguredPort();

    private int GetConfiguredRelayChannel()
        => _relayService?.ConfiguredChannel ?? UsbSerialRelayTransport.ReadConfiguredChannel();

    private string[] GetAvailableRelayPorts()
        => _relayService?.GetAvailablePorts() ?? UsbSerialRelayTransport.GetAvailablePortNames();

    private string GetConfiguredRelayConnection()
        => _relayService?.ConfiguredConnection ?? UsbSerialRelayTransport.ReadConfiguredConnection();

    private HidRelayDeviceInfo? GetHidRelayInfo()
        => _relayService?.FindHidRelay() ?? UsbHidRelayTransport.FindFirstDevice();

    public void RefreshRelayPortState()
    {
        string? configuredPort = GetConfiguredRelayPort();
        int configuredChannel = GetConfiguredRelayChannel();
        string configuredConnection = GetConfiguredRelayConnection();
        string[] availablePorts = GetAvailableRelayPorts();
        HidRelayDeviceInfo? hidRelay = GetHidRelayInfo();

        _suppressRelayPortChange = true;
        try
        {
            RelayPortOptions.Clear();
            RelayPortOptions.Add(AutoRelayPortOption);
            foreach (string port in availablePorts)
                RelayPortOptions.Add(port);

            if (!string.IsNullOrWhiteSpace(configuredPort) &&
                !RelayPortOptions.Any(p => string.Equals(p, configuredPort, StringComparison.OrdinalIgnoreCase)))
            {
                RelayPortOptions.Add(configuredPort);
            }

            SelectedRelayPort = string.IsNullOrWhiteSpace(configuredPort)
                ? AutoRelayPortOption
                : RelayPortOptions.First(p => string.Equals(p, configuredPort, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _suppressRelayPortChange = false;
        }

        _suppressRelayChannelChange = true;
        try
        {
            SelectedRelayChannelIndex = configuredChannel == 2 ? 1 : 0;
        }
        finally
        {
            _suppressRelayChannelChange = false;
        }

        _suppressRelayConnectionChange = true;
        try
        {
            SelectedRelayConnectionIndex = configuredConnection switch
            {
                "hid" => 1,
                "serial" => 2,
                _ => 0
            };
        }
        finally
        {
            _suppressRelayConnectionChange = false;
        }

        UpdateRelayPortStatusText(configuredPort, configuredChannel, configuredConnection, availablePorts.Length, hidRelay);
    }

    private void UpdateRelayPortStatusText(
        string? configuredPort,
        int configuredChannel,
        string configuredConnection,
        int availablePortCount,
        HidRelayDeviceInfo? hidRelay)
    {
        if (configuredConnection == "hid")
        {
            RelayPortStatusText = hidRelay != null
                ? $"Đang dùng relay USB HID {hidRelay.DisplayName}, Kênh {configuredChannel}."
                : "Chưa phát hiện relay USB HID. Hãy cắm module HID trực tiếp và bấm Làm mới thiết bị.";
            return;
        }

        string serialStatus;
        if (!string.IsNullOrWhiteSpace(configuredPort))
        {
            bool isAvailable = GetAvailableRelayPorts()
                .Any(p => string.Equals(p, configuredPort, StringComparison.OrdinalIgnoreCase));
            serialStatus = isAvailable
                ? $"Đang dùng cổng {configuredPort}, Kênh {configuredChannel} cho relay USB."
                : $"Đang cấu hình cổng {configuredPort}, Kênh {configuredChannel} cho relay USB (hiện chưa thấy cổng này được kết nối).";
        }
        else
        {
            serialStatus = availablePortCount > 0
                ? $"Đang tự động phát hiện cổng USB relay, Kênh {configuredChannel} ({availablePortCount} cổng COM khả dụng)."
                : $"Đang tự động phát hiện cổng USB relay, Kênh {configuredChannel} (hiện không thấy cổng COM nào).";
        }

        if (configuredConnection == "serial")
        {
            RelayPortStatusText = $"Chế độ cổng COM serial: {serialStatus}";
            return;
        }

        RelayPortStatusText = hidRelay != null
            ? $"Đã phát hiện relay USB HID {hidRelay.DisplayName}, Kênh {configuredChannel} (ưu tiên HID)."
            : $"Không thấy relay USB HID; {serialStatus}";
    }

    partial void OnSelectedRelayConnectionIndexChanged(int value)
    {
        if (_suppressRelayConnectionChange)
            return;

        if (!_isAdmin())
        {
            RefreshRelayPortState();
            _notify("Chỉ tài khoản admin mới có quyền đổi kiểu kết nối relay.", true);
            return;
        }

        string mode = value switch
        {
            1 => "hid",
            2 => "serial",
            _ => "auto"
        };

        try
        {
            if (_relayService != null)
                _relayService.SetConfiguredConnection(mode);
            else
                UsbSerialRelayTransport.SaveConfiguredConnection(mode);

            RefreshRelayPortState();
            string label = mode switch
            {
                "hid" => "USB HID",
                "serial" => "cổng COM serial",
                _ => "tự động (ưu tiên USB HID, dự phòng cổng COM)"
            };
            _notify($"Đã chuyển relay sang chế độ {label}.", false);
        }
        catch (Exception ex)
        {
            RefreshRelayPortState();
            _notify($"Không thể lưu kiểu kết nối relay: {ex.Message}", true);
        }
    }

    partial void OnSelectedRelayChannelIndexChanged(int value)
    {
        if (_suppressRelayChannelChange)
            return;

        if (!_isAdmin())
        {
            RefreshRelayPortState();
            _notify("Chỉ tài khoản admin mới có quyền chọn kênh relay.", true);
            return;
        }

        int channel = value == 1 ? 2 : 1;
        try
        {
            if (_relayService != null)
                _relayService.SetConfiguredChannel(channel);
            else
                UsbSerialRelayTransport.SaveConfiguredChannel(channel);

            RefreshRelayPortState();
            _notify($"Đã chọn Kênh {channel} cho relay USB.", false);
        }
        catch (Exception ex)
        {
            RefreshRelayPortState();
            _notify($"Không thể lưu kênh relay: {ex.Message}", true);
        }
    }

    partial void OnSelectedRelayPortChanged(string value)
    {
        if (_suppressRelayPortChange || string.IsNullOrWhiteSpace(value))
            return;

        if (!_isAdmin())
        {
            RefreshRelayPortState();
            _notify("Chỉ tài khoản admin mới có quyền chọn cổng COM cho relay.", true);
            return;
        }

        string? portName = string.Equals(value, AutoRelayPortOption, StringComparison.Ordinal)
            ? null
            : value.Trim();

        try
        {
            if (_relayService != null)
                _relayService.SetConfiguredPort(portName);
            else
                UsbSerialRelayTransport.SaveConfiguredPort(portName);

            RefreshRelayPortState();
            _notify(portName == null
                ? "Đã chuyển relay sang tự động phát hiện cổng COM USB."
                : $"Đã chọn cổng {portName} cho relay USB.", false);
        }
        catch (Exception ex)
        {
            RefreshRelayPortState();
            _notify($"Không thể lưu cổng COM relay: {ex.Message}", true);
        }
    }

    [RelayCommand]
    private void RefreshRelayPorts()
    {
        RefreshRelayPortState();
        _notify("Đã làm mới danh sách thiết bị relay (USB HID và cổng COM).", false);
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
