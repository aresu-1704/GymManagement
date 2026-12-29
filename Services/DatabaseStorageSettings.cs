using System;
using System.IO;

namespace GymManagement.Services;

/// <summary>
/// Quản lý thư mục AppData dùng chung cho các file cấu hình của ứng dụng
/// (MongoDB Atlas, relay USB, danh sách số API luôn trả về true).
/// </summary>
public static class DatabaseStorageSettings
{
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
}
