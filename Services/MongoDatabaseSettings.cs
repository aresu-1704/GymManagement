using System;

namespace GymManagement.Services;

/// <summary>
/// Cấu hình kết nối MongoDB Atlas được khai báo trực tiếp trong mã nguồn.
/// Thay <see cref="ConnectionString"/> và <see cref="DatabaseName"/> bên dưới
/// bằng thông tin cluster MongoDB Atlas của bạn rồi build/chạy lại ứng dụng.
/// Lưu ý: không nên đưa connection string thật lên repository công khai.
/// </summary>
public static class MongoDatabaseSettings
{
    // Thay chuỗi kết nối bên dưới bằng Connection String thật của MongoDB Atlas.
    public const string ConnectionString =
        "mongodb+srv://<username>:<password>@<cluster>.mongodb.net/?retryWrites=true&w=majority";

    // Tên database trên MongoDB Atlas (có thể đổi tùy ý).
    public const string DatabaseName = "GymManagement";

    public const string ConfigLocation = "Services/MongoDatabaseSettings.cs";

    public static string? GetValidationError()
    {
        string connectionString = ConnectionString?.Trim() ?? string.Empty;
        if (connectionString.Length == 0)
        {
            return $"Chưa điền ConnectionString trong {ConfigLocation}.";
        }

        if (connectionString.Contains('<') || connectionString.Contains('>'))
        {
            return $"ConnectionString trong {ConfigLocation} vẫn đang dùng giá trị mẫu.";
        }

        if (!connectionString.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase) &&
            !connectionString.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
        {
            return "ConnectionString phải bắt đầu bằng mongodb:// hoặc mongodb+srv://.";
        }

        string databaseName = DatabaseName?.Trim() ?? string.Empty;
        if (databaseName.Length == 0)
            return "DatabaseName không được để trống.";

        if (databaseName.IndexOfAny(new[] { '/', '\\', '.', ' ', '"', '$', '*', '<', '>', ':', '|', '?' }) >= 0)
            return "DatabaseName chứa ký tự không hợp lệ.";

        return null;
    }
}
