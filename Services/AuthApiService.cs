using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GymManagement.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GymManagement.Services;

/// <summary>
/// API nội bộ chạy trên loopback (127.0.0.1) cho phép các ứng dụng khác trên cùng máy
/// xác minh học viên còn hạn hay không.
/// Endpoint chính: POST /api/verify với JSON { "name": "...", "phone_number": "..." }
/// Trả về JSON boolean true/false.
/// </summary>
public sealed class AuthApiService : IAsyncDisposable
{
    public const int DefaultPort = 5088;
    public const int MaxPort = 5098;
    public const string VerifyPath = "/api/verify";
    public const string HealthPath = "/api/health";
    public const int RelayCloseDelaySeconds = 2;
    public const string AlwaysTruePhonesFileName = "api_always_true_phones.txt";

    private static readonly TimeSpan RelayCloseDelay = TimeSpan.FromSeconds(RelayCloseDelaySeconds);
    private static readonly object AlwaysTruePhonesFileLock = new();

    public static string AlwaysTruePhonesFilePath =>
        Path.Combine(DatabaseStorageSettings.AppDataDirectory, AlwaysTruePhonesFileName);

    private readonly RelayService _relayService;
    private readonly bool _ownsRelayService;

    public static string BuildBaseUrl(int port) => $"http://127.0.0.1:{port}";

    public static string BuildVerifyUrl(int port) => BuildBaseUrl(port) + VerifyPath;

    private WebApplication? _app;

    public AuthApiService(RelayService? relayService = null)
    {
        if (relayService == null)
        {
            _relayService = new RelayService();
            _ownsRelayService = true;
        }
        else
        {
            _relayService = relayService;
            _ownsRelayService = false;
        }
    }

    public bool IsRunning { get; private set; }

    public int Port { get; private set; } = DefaultPort;

    public string BaseUrl => BuildBaseUrl(Port);

    public string VerifyUrl => BuildVerifyUrl(Port);

    public string HealthUrl => BaseUrl + HealthPath;

    public string LastError { get; private set; } = string.Empty;

    /// <summary>
    /// Khởi động API. Ưu tiên cổng mặc định 5088; nếu bị chiếm sẽ tự thử các cổng
    /// 5089..5098 để API vẫn hoạt động.
    /// </summary>
    public async Task<bool> StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning)
            return true;

        LastError = string.Empty;

        for (int port = DefaultPort; port <= MaxPort; port++)
        {
            WebApplication? app = null;

            try
            {
                var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
                {
                    Args = Array.Empty<string>(),
                    ContentRootPath = AppContext.BaseDirectory
                });

                builder.Logging.ClearProviders();
                builder.WebHost.ConfigureKestrel(options =>
                {
                    options.Listen(IPAddress.Loopback, port);
                });
                builder.Services.AddCors();

                app = builder.Build();
                app.UseCors(policy => policy
                    .AllowAnyOrigin()
                    .AllowAnyHeader()
                    .AllowAnyMethod());

                app.MapGet("/", () => Results.Json(new
                {
                    service = "GymManagement Auth API",
                    endpoint = VerifyPath,
                    method = "POST"
                }));

                app.MapGet(HealthPath, () => Results.Json(new
                {
                    status = "ok",
                    service = "GymManagement Auth API",
                    port
                }));

                app.MapPost(VerifyPath, (Delegate)(Func<HttpContext, Task<IResult>>)VerifyStudentAsync);

                await app.StartAsync(cancellationToken);

                _app = app;
                Port = port;
                IsRunning = true;
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex) when (port < MaxPort)
            {
                LastError = ex.Message;
                if (app != null)
                {
                    try { await app.DisposeAsync(); }
                    catch { /* thử cổng tiếp theo */ }
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                IsRunning = false;
                if (app != null)
                {
                    try { await app.DisposeAsync(); }
                    catch { /* bỏ qua lỗi dọn dẹp */ }
                }
                return false;
            }
        }

        return false;
    }

    private async Task<IResult> VerifyStudentAsync(HttpContext context)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(
                context.Request.Body,
                cancellationToken: context.RequestAborted);

            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Results.BadRequest(new { error = "Body phải là JSON object." });

            string? name = ReadString(root, "name");
            string? phoneNumber = ReadString(root, "phone_number")
                ?? ReadString(root, "phoneNumber")
                ?? ReadString(root, "phone");

            if (string.IsNullOrWhiteSpace(phoneNumber))
            {
                return Results.BadRequest(new
                {
                    error = "Thiếu trường phone_number.",
                    fields = new[] { "name", "phone_number" }
                });
            }

            _ = name; // Nhận theo hợp đồng API; việc xác minh dựa trên phone_number.

            bool isValid = IsAllowedPhoneNumber(phoneNumber);

            if (isValid)
            {
                // Xác thực thành công: mở cổng bằng relay TRƯỚC khi trả dữ liệu về.
                long relayGeneration = await _relayService.OpenAsync();

                // Sau khi response đã gửi đi, chờ 2 giây rồi đóng relay.
                context.Response.OnCompleted(() =>
                {
                    _relayService.ScheduleClose(RelayCloseDelay, relayGeneration);
                    return Task.CompletedTask;
                });
            }

            return Results.Json(isValid);
        }
        catch (JsonException)
        {
            return Results.BadRequest(new { error = "JSON không hợp lệ." });
        }
        catch (Exception ex)
        {
            return Results.Json(
                new { error = "Không thể xác minh dữ liệu học viên.", detail = ex.Message },
                statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    private static string? ReadString(JsonElement root, string propertyName)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                continue;

            return property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.GetRawText(),
                _ => null
            };
        }

        return null;
    }

    /// <summary>
    /// Danh sách số điện thoại luôn được trả về true, ưu tiên trước khi tra CSDL.
    /// Nhập mỗi dòng một số hoặc phân tách bởi dấu phẩy/chấm phẩy; dòng bắt đầu bằng # là ghi chú.
    /// </summary>
    public static IReadOnlyList<string> ParseAlwaysTruePhones(string? text)
    {
        var phones = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return phones;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        string normalizedText = text.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (string line in normalizedText.Split('\n'))
        {
            string trimmedLine = line.Trim();
            if (trimmedLine.Length == 0 || trimmedLine.StartsWith('#'))
                continue;

            foreach (string token in trimmedLine.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string phone = token.Trim();
                if (phone.Length > 0 && seen.Add(phone))
                    phones.Add(phone);
            }
        }

        return phones;
    }

    public static IReadOnlyList<string> LoadAlwaysTruePhones()
    {
        try
        {
            lock (AlwaysTruePhonesFileLock)
            {
                string path = AlwaysTruePhonesFilePath;
                if (!File.Exists(path))
                    return Array.Empty<string>();

                return ParseAlwaysTruePhones(File.ReadAllText(path));
            }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static void SaveAlwaysTruePhones(IEnumerable<string> phoneNumbers)
    {
        var phones = new List<string>();
        if (phoneNumbers != null)
            phones.AddRange(ParseAlwaysTruePhones(string.Join("\n", phoneNumbers)));

        lock (AlwaysTruePhonesFileLock)
        {
            string path = AlwaysTruePhonesFilePath;
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllLines(path, phones);
        }
    }

    public static bool IsAlwaysTruePhone(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return false;

        string normalizedPhone = phoneNumber.Trim();
        foreach (string phone in LoadAlwaysTruePhones())
        {
            if (string.Equals(phone, normalizedPhone, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Ưu tiên danh sách số luôn trả về true; nếu không có mới tra CSDL học viên.
    /// </summary>
    public static bool IsAllowedPhoneNumber(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return false;

        string normalizedPhone = phoneNumber.Trim();
        return IsAlwaysTruePhone(normalizedPhone) || IsStudentActive(normalizedPhone);
    }

    /// <summary>
    /// Đọc dữ liệu mới nhất từ SQLite tại thời điểm gọi API để phản ánh ngay các thay đổi
    /// thêm / sửa / xóa / gia hạn / đổi thư mục lưu CSDL trong ứng dụng.
    /// </summary>
    public static bool IsStudentActive(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return false;

        string normalizedPhone = phoneNumber.Trim();
        var database = new SqliteDatabaseService(DatabaseStorageSettings.GetDatabaseFilePath());
        var studentService = new StudentService(database);
        Student? student = studentService.FindByPhoneNumber(normalizedPhone);

        return student != null && student.IsActive(DateTime.Today);
    }

    public async ValueTask DisposeAsync()
    {
        var app = _app;
        _app = null;
        IsRunning = false;

        if (app != null)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await app.StopAsync(timeout.Token);
            }
            catch
            {
                // Bỏ qua lỗi dừng server khi thoát ứng dụng
            }

            try
            {
                await app.DisposeAsync();
            }
            catch
            {
                // Bỏ qua lỗi dọn dẹp
            }
        }

        if (_ownsRelayService)
        {
            try { _relayService.Dispose(); }
            catch { /* Bỏ qua lỗi dọn dẹp relay */ }
        }
        else
        {
            try { await _relayService.CloseAsync().ConfigureAwait(false); }
            catch { /* Bỏ qua lỗi đóng relay khi dừng API */ }
        }
    }
}
