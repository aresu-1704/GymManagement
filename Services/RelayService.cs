using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GymManagement.Services;

/// <summary>
/// Giao tiếp phần cứng relay. Có thể thay bằng transport khác nếu module USB
/// dùng giao thức riêng.
/// </summary>
public interface IRelayTransport : IDisposable
{
    void SetOpen(bool open);
}

/// <summary>
/// Cho phép đổi cổng COM của transport khi ứng dụng đang chạy.
/// </summary>
public interface IRelayPortConfigurable
{
    void ApplyConfiguredPort(string? portName);
}

/// <summary>
/// Cho phép đổi kênh relay trên module nhiều kênh khi ứng dụng đang chạy.
/// </summary>
public interface IRelayChannelConfigurable
{
    void ApplyConfiguredChannel(int channel);
}

/// <summary>
/// Module điều khiển relay USB dạng cổng serial (ví dụ mạch relay USB CH340).
/// Cấu hình tùy chọn nằm tại %LOCALAPPDATA%\GymManagement\relay_config.json:
/// { "port": "COM3", "channel": 2, "baudRate": 9600, "openCommandHex": "A0 01 01 A2", "closeCommandHex": "A0 01 00 A1" }
/// Nếu bỏ trống "port" (hoặc "auto"), module sẽ tự tìm cổng serial USB.
/// "channel" mặc định là 1; module 2 relay dùng kênh 1 hoặc 2.
/// </summary>
public sealed class UsbSerialRelayTransport : IRelayTransport, IRelayPortConfigurable, IRelayChannelConfigurable
{
    private const string ConfigFileName = "relay_config.json";
    public const int DefaultChannel = 1;
    private const int DefaultBaudRate = 9600;

    // Mạch relay USB CH340 cần thời gian ổn định sau khi mở cổng và cần được giữ cổng
    // đủ lâu sau khi ghi để USB-serial truyền xong lệnh trước khi đóng cổng.
    private const int OpenPortSettleDelayMs = 100;
    private const int PostWriteDelayMs = 200;

    private static readonly JsonSerializerOptions ConfigJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private volatile string _configuredPort;
    private volatile int _configuredChannel;
    private readonly int _baudRate;
    private volatile byte[] _openCommand;
    private volatile byte[] _closeCommand;
    private bool _hasCustomOpenCommand;
    private bool _hasCustomCloseCommand;
    private readonly string _configError = string.Empty;

    private sealed class RelayConfigFile
    {
        public string? Port { get; set; }
        public int? Channel { get; set; }
        public int? BaudRate { get; set; }
        public string? OpenCommandHex { get; set; }
        public string? CloseCommandHex { get; set; }
    }

    public UsbSerialRelayTransport()
    {
        _configuredPort = string.Empty;
        _configuredChannel = DefaultChannel;
        _baudRate = DefaultBaudRate;
        _openCommand = BuildStandardCommand(DefaultChannel, true);
        _closeCommand = BuildStandardCommand(DefaultChannel, false);

        try
        {
            string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
            if (!File.Exists(configPath))
                return;

            var config = JsonSerializer.Deserialize<RelayConfigFile>(
                File.ReadAllText(configPath),
                ConfigJsonOptions);

            if (config == null)
                return;

            _configuredPort = NormalizePort(config.Port);
            _configuredChannel = NormalizeChannel(config.Channel ?? DefaultChannel);

            if (config.BaudRate is > 0)
                _baudRate = config.BaudRate.Value;

            _hasCustomOpenCommand = !string.IsNullOrWhiteSpace(config.OpenCommandHex);
            if (_hasCustomOpenCommand)
                _openCommand = ParseHex(config.OpenCommandHex!, "openCommandHex");
            else
                _openCommand = BuildStandardCommand(_configuredChannel, true);

            _hasCustomCloseCommand = !string.IsNullOrWhiteSpace(config.CloseCommandHex);
            if (_hasCustomCloseCommand)
                _closeCommand = ParseHex(config.CloseCommandHex!, "closeCommandHex");
            else
                _closeCommand = BuildStandardCommand(_configuredChannel, false);
        }
        catch (Exception ex)
        {
            _configError = $"Cấu hình relay không hợp lệ ({ConfigFileName}): {ex.Message}";
        }
    }

    public string? ConfiguredPort => string.IsNullOrWhiteSpace(_configuredPort) ? null : _configuredPort;

    public int ConfiguredChannel => _configuredChannel;

    public void ApplyConfiguredPort(string? portName)
    {
        _configuredPort = NormalizePort(portName);
    }

    public void ApplyConfiguredChannel(int channel)
    {
        _configuredChannel = NormalizeChannel(channel);
        if (!_hasCustomOpenCommand)
            _openCommand = BuildStandardCommand(_configuredChannel, true);
        if (!_hasCustomCloseCommand)
            _closeCommand = BuildStandardCommand(_configuredChannel, false);
    }

    public static string[] GetAvailablePortNames()
    {
        try
        {
            return SerialPort.GetPortNames()
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static string? ReadConfiguredPort()
    {
        try
        {
            string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
            if (!File.Exists(configPath))
                return null;

            var config = JsonSerializer.Deserialize<RelayConfigFile>(
                File.ReadAllText(configPath),
                ConfigJsonOptions);
            string normalized = NormalizePort(config?.Port);
            return normalized.Length == 0 ? null : normalized;
        }
        catch
        {
            return null;
        }
    }

    public static int ReadConfiguredChannel()
    {
        try
        {
            string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
            if (!File.Exists(configPath))
                return DefaultChannel;

            var config = JsonSerializer.Deserialize<RelayConfigFile>(
                File.ReadAllText(configPath),
                ConfigJsonOptions);
            return NormalizeChannel(config?.Channel ?? DefaultChannel);
        }
        catch
        {
            return DefaultChannel;
        }
    }

    public static void SaveConfiguredPort(string? portName)
    {
        string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
        RelayConfigFile config;

        if (File.Exists(configPath))
        {
            config = JsonSerializer.Deserialize<RelayConfigFile>(
                File.ReadAllText(configPath),
                ConfigJsonOptions)
                ?? throw new InvalidOperationException("File cấu hình relay không hợp lệ.");
        }
        else
        {
            config = new RelayConfigFile();
        }

        string normalized = NormalizePort(portName);
        config.Port = normalized.Length == 0 ? null : normalized;

        string? directory = Path.GetDirectoryName(configPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(configPath, JsonSerializer.Serialize(config, ConfigJsonOptions));
    }

    public static void SaveConfiguredChannel(int channel)
    {
        string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
        RelayConfigFile config;

        if (File.Exists(configPath))
        {
            config = JsonSerializer.Deserialize<RelayConfigFile>(
                File.ReadAllText(configPath),
                ConfigJsonOptions)
                ?? throw new InvalidOperationException("File cấu hình relay không hợp lệ.");
        }
        else
        {
            config = new RelayConfigFile();
        }

        config.Channel = NormalizeChannel(channel);

        string? directory = Path.GetDirectoryName(configPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(configPath, JsonSerializer.Serialize(config, ConfigJsonOptions));
    }

    private static string NormalizePort(string? portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
            return string.Empty;

        string trimmed = portName.Trim();
        if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        return trimmed;
    }

    private static int NormalizeChannel(int channel)
        => channel == 2 ? 2 : 1;

    private static byte[] BuildStandardCommand(int channel, bool open)
    {
        byte channelByte = (byte)NormalizeChannel(channel);
        byte stateByte = open ? (byte)0x01 : (byte)0x00;
        byte checksum = (byte)(0xA0 + channelByte + stateByte);
        return new[] { (byte)0xA0, channelByte, stateByte, checksum };
    }

    public void SetOpen(bool open)
    {
        if (!string.IsNullOrEmpty(_configError))
            throw new InvalidOperationException(_configError);

        string portName = ResolvePortName();
        byte[] command = open ? _openCommand : _closeCommand;

        using var port = new SerialPort(portName, _baudRate, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None,
            DtrEnable = false,
            RtsEnable = false,
            ReadTimeout = 500,
            WriteTimeout = 1000
        };

        port.Open();
        try
        {
            Thread.Sleep(OpenPortSettleDelayMs);
            port.DiscardInBuffer();
            port.Write(command, 0, command.Length);
            port.BaseStream.Flush();
            Thread.Sleep(PostWriteDelayMs);
        }
        finally
        {
            if (port.IsOpen)
                port.Close();
        }
    }

    public void Dispose()
    {
        // Mỗi lệnh tự mở/đóng cổng nên không cần giải phóng tài nguyên thường trú.
    }

    private string ResolvePortName()
    {
        if (!string.IsNullOrWhiteSpace(_configuredPort))
            return _configuredPort;

        string[] available = SerialPort.GetPortNames()
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (available.Length == 0)
            throw new InvalidOperationException("Không tìm thấy cổng serial USB của relay. Hãy cắm relay và chọn cổng COM trong Cấu hình & Dữ liệu.");

        if (OperatingSystem.IsWindows())
        {
            foreach (string usbPort in GetWindowsUsbSerialPorts())
            {
                string? matched = available.FirstOrDefault(
                    p => string.Equals(p, usbPort, StringComparison.OrdinalIgnoreCase));
                if (matched != null)
                    return matched;
            }
        }

        string[] likelyUsbPorts = available
            .Where(IsLikelyUsbSerialPortName)
            .ToArray();

        if (likelyUsbPorts.Length > 0)
            return likelyUsbPorts[0];

        if (available.Length == 1)
            return available[0];

        throw new InvalidOperationException(
            "Không xác định được cổng USB relay. Hãy chọn cổng COM trong Cấu hình & Dữ liệu.");
    }

    private static bool IsLikelyUsbSerialPortName(string portName)
    {
        return portName.Contains("usb", StringComparison.OrdinalIgnoreCase)
            || portName.Contains("wch", StringComparison.OrdinalIgnoreCase)
            || portName.Contains("acm", StringComparison.OrdinalIgnoreCase)
            || portName.Contains("slab", StringComparison.OrdinalIgnoreCase)
            || portName.Contains("ftdi", StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> GetWindowsUsbSerialPorts()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
            if (key == null)
                yield break;

            foreach (string valueName in key.GetValueNames())
            {
                if (!valueName.Contains("USBSER", StringComparison.OrdinalIgnoreCase) &&
                    !valueName.Contains("VCP", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (key.GetValue(valueName) is string portName && !string.IsNullOrWhiteSpace(portName))
                    yield return portName.Trim();
            }
        }
        finally
        {
            // Không có tài nguyên cần dọn thêm ngoài RegistryKey đã dùng using.
        }
    }

    private static byte[] ParseHex(string hex, string fieldName)
    {
        string cleaned = hex
            .Replace(" ", string.Empty)
            .Replace("-", string.Empty)
            .Replace(",", string.Empty)
            .Trim();

        if (cleaned.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[2..];

        if (cleaned.Length == 0 || cleaned.Length % 2 != 0)
            throw new FormatException($"{fieldName} phải là chuỗi hex có số ký tự chẵn.");

        var bytes = new byte[cleaned.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            if (!byte.TryParse(cleaned.AsSpan(i * 2, 2), System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                throw new FormatException($"{fieldName} chứa ký tự hex không hợp lệ.");
        }

        return bytes;
    }
}

/// <summary>
/// Module quản lý trạng thái relay mở/đóng cửa, dùng chung giữa API xác minh,
/// giao diện chính (F10) và trạng thái hiển thị trên sidebar.
/// </summary>
public sealed class RelayService : IDisposable
{
    private readonly IRelayTransport _transport;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _generation;
    private volatile bool _disposed;

    public bool IsOpen { get; private set; }

    public string LastError { get; private set; } = string.Empty;

    public event EventHandler? StateChanged;

    public RelayService()
        : this(new UsbSerialRelayTransport())
    {
    }

    public RelayService(IRelayTransport transport)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    public string? ConfiguredPort => UsbSerialRelayTransport.ReadConfiguredPort();

    public int ConfiguredChannel => UsbSerialRelayTransport.ReadConfiguredChannel();

    public string[] GetAvailablePorts() => UsbSerialRelayTransport.GetAvailablePortNames();

    public void SetConfiguredPort(string? portName)
    {
        UsbSerialRelayTransport.SaveConfiguredPort(portName);
        if (_transport is IRelayPortConfigurable configurable)
            configurable.ApplyConfiguredPort(portName);
    }

    public void SetConfiguredChannel(int channel)
    {
        UsbSerialRelayTransport.SaveConfiguredChannel(channel);
        if (_transport is IRelayChannelConfigurable configurable)
            configurable.ApplyConfiguredChannel(channel);
    }

    /// <summary>
    /// Kích hoạt relay mở cửa. Trả về mã phiên để lệnh đóng tự động chỉ đóng
    /// đúng lần mở này (không đóng nhầm nếu có lần mở mới hơn hoặc F10 xen vào).
    /// </summary>
    public async Task<long> OpenAsync()
    {
        if (_disposed)
            return 0;

        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return 0;
        }

        bool changed = false;
        try
        {
            if (_disposed)
                return 0;

            long generation = ++_generation;
            bool wasOpen = IsOpen;

            try
            {
                await Task.Run(() => _transport.SetOpen(true)).ConfigureAwait(false);
                IsOpen = true;
                LastError = string.Empty;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                changed = wasOpen != IsOpen;
            }

            return generation;
        }
        finally
        {
            try { _gate.Release(); } catch (ObjectDisposedException) { }
            if (changed)
                RaiseStateChanged();
        }
    }

    /// <summary>
    /// Đóng relay. Nếu truyền expectedGeneration, chỉ đóng khi đây vẫn là phiên mở mới nhất.
    /// </summary>
    public async Task CloseAsync(long? expectedGeneration = null)
    {
        if (_disposed)
            return;

        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        bool changed = false;
        try
        {
            if (_disposed)
                return;

            if (expectedGeneration.HasValue && expectedGeneration.Value != _generation)
                return;

            _generation++;
            bool wasOpen = IsOpen;

            try
            {
                await Task.Run(() => _transport.SetOpen(false)).ConfigureAwait(false);
                IsOpen = false;
                LastError = string.Empty;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                changed = wasOpen != IsOpen;
            }
        }
        finally
        {
            try { _gate.Release(); } catch (ObjectDisposedException) { }
            if (changed)
                RaiseStateChanged();
        }
    }

    /// <summary>
    /// Hẹn giờ đóng relay sau khoảng thời gian chỉ định cho phiên mở cụ thể.
    /// </summary>
    public void ScheduleClose(TimeSpan delay, long expectedGeneration)
    {
        if (_disposed)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay).ConfigureAwait(false);
                await CloseAsync(expectedGeneration).ConfigureAwait(false);
            }
            catch
            {
                // Bỏ qua lỗi hẹn giờ đóng relay
            }
        });
    }

    /// <summary>
    /// Đóng / mở cửa chủ động (dùng cho phím F10).
    /// </summary>
    public async Task ToggleAsync()
    {
        if (_disposed)
            return;

        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        bool changed = false;
        try
        {
            if (_disposed)
                return;

            bool wasOpen = IsOpen;
            bool targetState = !wasOpen;

            try
            {
                await Task.Run(() => _transport.SetOpen(targetState)).ConfigureAwait(false);
                IsOpen = targetState;
                _generation++;
                LastError = string.Empty;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                changed = wasOpen != IsOpen;
            }
        }
        finally
        {
            try { _gate.Release(); } catch (ObjectDisposedException) { }
            if (changed)
                RaiseStateChanged();
        }
    }

    private void RaiseStateChanged()
    {
        try
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // Không để lỗi hiển thị giao diện ảnh hưởng relay
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        bool acquired = false;

        try
        {
            try { acquired = _gate.Wait(TimeSpan.FromSeconds(2)); }
            catch (ObjectDisposedException) { acquired = false; }
            if (acquired && IsOpen)
            {
                try
                {
                    _transport.SetOpen(false);
                }
                catch
                {
                    // Bỏ qua lỗi đóng relay khi thoát ứng dụng
                }

                IsOpen = false;
                RaiseStateChanged();
            }
        }
        finally
        {
            if (acquired)
            {
                try { _gate.Release(); } catch { }
            }
            try { _transport.Dispose(); } catch { }
            try { _gate.Dispose(); } catch { }
        }
    }
}
