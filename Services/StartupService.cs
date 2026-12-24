using System;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace GymManagement.Services;

/// <summary>
/// Bật / tắt tự khởi động ứng dụng cùng Windows bằng khóa Registry Run của người dùng hiện tại
/// (HKCU\Software\Microsoft\Windows\CurrentVersion\Run), không cần quyền admin.
/// </summary>
public static class StartupService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryValueName = "GymManagement";

    public static bool IsSupported => OperatingSystem.IsWindows();

    public static bool IsEnabled
    {
        get
        {
            if (!OperatingSystem.IsWindows())
                return false;

            return IsEnabledWindows();
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool IsEnabledWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            string? value = key?.GetValue(AppRegistryValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static string? GetRegisteredCommand()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        return GetRegisteredCommandWindows();
    }

    [SupportedOSPlatform("windows")]
    private static string? GetRegisteredCommandWindows()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            return key?.GetValue(AppRegistryValueName) as string;
        }
        catch
        {
            return null;
        }
    }

    public static string BuildLaunchCommand()
    {
        string? executablePath = Environment.ProcessPath;

        if (string.IsNullOrWhiteSpace(executablePath))
            throw new InvalidOperationException("Không xác định được đường dẫn ứng dụng để khởi động cùng Windows.");

        return $"\"{Path.GetFullPath(executablePath)}\"";
    }

    public static void SetEnabled(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Tính năng khởi động cùng Windows chỉ hỗ trợ trên Windows.");

        SetEnabledWindows(enabled);
    }

    [SupportedOSPlatform("windows")]
    private static void SetEnabledWindows(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true)
            ?? throw new InvalidOperationException("Không thể mở khóa Registry để cấu hình khởi động cùng Windows.");

        if (enabled)
        {
            key.SetValue(AppRegistryValueName, BuildLaunchCommand(), RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(AppRegistryValueName, throwOnMissingValue: false);
        }
    }
}
