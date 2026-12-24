using System;
using System.IO;

namespace GymManagement.Services;

/// <summary>
/// Quản lý nơi lưu CSDL SQLite. Cấu hình thư mục được lưu riêng trong AppData
/// để ứng dụng luôn tìm thấy CSDL kể cả khi người dùng đổi thư mục lưu dữ liệu.
/// </summary>
public static class DatabaseStorageSettings
{
    public const string DatabaseFileName = "GymManagement.db";
    private const string StorageFolderSettingFileName = "storage_folder.txt";
    private const string LegacyExcelPathSettingFileName = "last_excel_path.txt";

    public static string AppDataDirectory
    {
        get
        {
            string appData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);

            string directory = Path.Combine(appData, "GymManagement");
            Directory.CreateDirectory(directory);
            return directory;
        }
    }

    public static string DefaultFolder => AppDataDirectory;

    private static string StorageFolderSettingPath =>
        Path.Combine(AppDataDirectory, StorageFolderSettingFileName);

    public static string LegacyExcelPathSetting =>
        Path.Combine(AppDataDirectory, LegacyExcelPathSettingFileName);

    public static string GetConfiguredFolder()
    {
        try
        {
            if (File.Exists(StorageFolderSettingPath))
            {
                string savedFolder = File.ReadAllText(StorageFolderSettingPath).Trim();
                if (!string.IsNullOrWhiteSpace(savedFolder))
                    return Path.GetFullPath(savedFolder);
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc cấu hình, quay về thư mục mặc định
        }

        return DefaultFolder;
    }

    public static string GetDatabaseFilePath()
        => Path.Combine(GetConfiguredFolder(), DatabaseFileName);

    public static void SaveFolder(string folderPath)
    {
        string normalized = Path.GetFullPath(folderPath.Trim());
        Directory.CreateDirectory(AppDataDirectory);
        File.WriteAllText(StorageFolderSettingPath, normalized);
    }

    public static void ClearSavedFolder()
    {
        try
        {
            if (File.Exists(StorageFolderSettingPath))
                File.Delete(StorageFolderSettingPath);
        }
        catch
        {
            // Không xóa được cấu hình cũng không ảnh hưởng dữ liệu hiện tại
        }
    }
}
