using System;
using System.IO;
using System.Text.Json;

namespace GymManagement.Services;

public sealed class MongoDatabaseConfig
{
    public string ConnectionString { get; set; } = string.Empty;
    public string DatabaseName { get; set; } = MongoDatabaseSettings.DefaultDatabaseName;
}

/// <summary>
/// Cấu hình kết nối MongoDB Atlas được lưu thủ công tại
/// %LOCALAPPDATA%\GymManagement\mongodb_config.json (Windows)
/// hoặc ~/Library/Application Support/GymManagement/mongodb_config.json (macOS).
/// </summary>
public static class MongoDatabaseSettings
{
    public const string ConfigFileName = "mongodb_config.json";
    public const string DefaultDatabaseName = "GymManagement";
    public const string ConnectionStringTemplate =
        "mongodb+srv://<username>:<password>@<cluster>.mongodb.net/?retryWrites=true&w=majority";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string ConfigFilePath =>
        Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);

    /// <summary>
    /// Đọc file cấu hình MongoDB Atlas. Nếu file chưa tồn tại, tạo sẵn file mẫu
    /// để người dùng tự điền ConnectionString và DatabaseName.
    /// </summary>
    public static MongoDatabaseConfig Load()
    {
        string path = ConfigFilePath;
        if (!File.Exists(path))
        {
            var template = new MongoDatabaseConfig
            {
                ConnectionString = ConnectionStringTemplate,
                DatabaseName = DefaultDatabaseName
            };

            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, JsonSerializer.Serialize(template, JsonOptions));
        }

        string json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<MongoDatabaseConfig>(json, JsonOptions)
            ?? throw new InvalidOperationException("Nội dung file cấu hình MongoDB Atlas không hợp lệ.");

        config.ConnectionString ??= string.Empty;
        if (string.IsNullOrWhiteSpace(config.DatabaseName))
            config.DatabaseName = DefaultDatabaseName;

        return config;
    }

    public static string? Validate(MongoDatabaseConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        string connectionString = config.ConnectionString?.Trim() ?? string.Empty;
        if (connectionString.Length == 0)
        {
            return $"Chưa điền ConnectionString trong file {ConfigFilePath}.";
        }

        if (connectionString.Contains('<') || connectionString.Contains('>'))
        {
            return $"ConnectionString trong file {ConfigFilePath} vẫn đang dùng giá trị mẫu.";
        }

        if (!connectionString.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase) &&
            !connectionString.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
        {
            return "ConnectionString phải bắt đầu bằng mongodb:// hoặc mongodb+srv://.";
        }

        string databaseName = config.DatabaseName?.Trim() ?? string.Empty;
        if (databaseName.Length == 0)
            return "DatabaseName không được để trống.";

        if (databaseName.IndexOfAny(new[] { '/', '\\', '.', ' ', '"', '$', '*', '<', '>', ':', '|', '?' }) >= 0)
            return "DatabaseName chứa ký tự không hợp lệ.";

        return null;
    }
}
