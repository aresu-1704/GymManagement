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
using HidSharp;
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
/// Cho phép đổi kiểu kết nối relay (tự động / USB HID / cổng COM serial) khi ứng dụng đang chạy.
/// </summary>
public interface IRelayConnectionConfigurable
{
    void ApplyConfiguredConnection(string connectionMode);
}

/// <summary>
/// Thông tin module relay USB HID đã phát hiện.
/// </summary>
public sealed record HidRelayDeviceInfo(int VendorId, int ProductId, string ProductName, string SerialNumber)
{
    public string DisplayName
    {
        get
        {
            string name = string.IsNullOrWhiteSpace(ProductName) ? "USB HID Relay" : ProductName.Trim();
            return $"{name} (VID {VendorId:X4}, PID {ProductId:X4})";
        }
    }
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
        public string? Connection { get; set; }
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
            return ConfiguredPortFromConfig(LoadRelayConfig());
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
            var config = LoadRelayConfig();
            return NormalizeChannel(config?.Channel ?? DefaultChannel);
        }
        catch
        {
            return DefaultChannel;
        }
    }

    public static string ReadConfiguredConnection()
    {
        try
        {
            return NormalizeConnection(LoadRelayConfig()?.Connection);
        }
        catch
        {
            return "auto";
        }
    }

    public static void SaveConfiguredPort(string? portName)
    {
        UpdateRelayConfig(config =>
        {
            string normalized = NormalizePort(portName);
            config.Port = normalized.Length == 0 ? null : normalized;
        });
    }

    public static void SaveConfiguredChannel(int channel)
    {
        UpdateRelayConfig(config => config.Channel = NormalizeChannel(channel));
    }

    public static void SaveConfiguredConnection(string? connectionMode)
    {
        UpdateRelayConfig(config => config.Connection = NormalizeConnection(connectionMode));
    }

    internal static (byte[] OpenCommand, byte[] CloseCommand) ReadCommandByteArrays(int channel)
    {
        var config = LoadRelayConfig();
        int normalizedChannel = NormalizeChannel(channel);
        byte[] open = !string.IsNullOrWhiteSpace(config?.OpenCommandHex)
            ? ParseHex(config!.OpenCommandHex!, "openCommandHex")
            : BuildStandardCommand(normalizedChannel, true);
        byte[] close = !string.IsNullOrWhiteSpace(config?.CloseCommandHex)
            ? ParseHex(config!.CloseCommandHex!, "closeCommandHex")
            : BuildStandardCommand(normalizedChannel, false);
        return (open, close);
    }

    private static RelayConfigFile? LoadRelayConfig()
    {
        string configPath = Path.Combine(DatabaseStorageSettings.AppDataDirectory, ConfigFileName);
        if (!File.Exists(configPath))
            return null;

        return JsonSerializer.Deserialize<RelayConfigFile>(
            File.ReadAllText(configPath),
            ConfigJsonOptions);
    }

    private static string? ConfiguredPortFromConfig(RelayConfigFile? config)
    {
        string normalized = NormalizePort(config?.Port);
        return normalized.Length == 0 ? null : normalized;
    }

    private static void UpdateRelayConfig(Action<RelayConfigFile> update)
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

        update(config);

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

    internal static int NormalizeChannel(int channel)
        => channel == 2 ? 2 : 1;

    internal static string NormalizeConnection(string? connectionMode)
    {
        if (string.IsNullOrWhiteSpace(connectionMode))
            return "auto";

        return connectionMode.Trim().ToLowerInvariant() switch
        {
            "hid" or "usbhid" or "usb-hid" => "hid",
            "serial" or "com" or "port" => "serial",
            _ => "auto"
        };
    }

    public static byte[] BuildStandardCommand(int channel, bool open)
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
            throw new InvalidOperationException("Không tìm thấy cổng serial COM của relay. Nếu module là USB HID, hãy cắm trực tiếp và chọn 'Tự động' hoặc 'USB HID' trong Cấu hình & Dữ liệu.");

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
/// Module điều khiển relay USB dạng HID (không tạo cổng COM), ví dụ mạch NOYITO/LCUS HID
/// VID 5131 PID 2007 dùng lệnh output report (Report ID 0):
/// [0x00, 0xA0, kênh, bật/tắt, checksum] (kênh 1 mở A0 01 01 A2, đóng A0 01 00 A1;
/// kênh 2 mở A0 02 01 A3, đóng A0 02 00 A2).
/// Cũng hỗ trợ dòng USBRelay HID phổ biến VID 16C0 PID 05DF / 0519:2018 dùng feature report
/// [0x00, 0xFF mở / 0xFD đóng, kênh, 0...] dài 9 byte.
/// </summary>
public sealed class UsbHidRelayTransport : IRelayTransport, IRelayChannelConfigurable
{
    private const int KnownNoyitoVendorId = 0x5131;
    private const int KnownNoyitoProductId = 0x2007;
    private const int KnownUsbRelayVendorId = 0x16C0;
    private const int KnownUsbRelayProductId = 0x05DF;
    private const int KnownRelayBoardVendorId = 0x0519;
    private const int KnownRelayBoardProductId = 0x2018;

    private enum HidRelayProtocol
    {
        None,
        OutputA0,
        FeatureUsbRelay
    }

    private string _configError = string.Empty;
    private volatile int _configuredChannel;
    private volatile byte[] _openCommand;
    private volatile byte[] _closeCommand;

    public UsbHidRelayTransport()
    {
        _configuredChannel = UsbSerialRelayTransport.ReadConfiguredChannel();
        _openCommand = UsbSerialRelayTransport.BuildStandardCommand(_configuredChannel, true);
        _closeCommand = UsbSerialRelayTransport.BuildStandardCommand(_configuredChannel, false);
        ReloadCommands();
    }

    public int ConfiguredChannel => _configuredChannel;

    public void ApplyConfiguredChannel(int channel)
    {
        _configuredChannel = UsbSerialRelayTransport.NormalizeChannel(channel);
        ReloadCommands();
    }

    private void ReloadCommands()
    {
        try
        {
            var commands = UsbSerialRelayTransport.ReadCommandByteArrays(_configuredChannel);
            _openCommand = commands.OpenCommand;
            _closeCommand = commands.CloseCommand;
            _configError = string.Empty;
        }
        catch (Exception ex)
        {
            _openCommand = UsbSerialRelayTransport.BuildStandardCommand(_configuredChannel, true);
            _closeCommand = UsbSerialRelayTransport.BuildStandardCommand(_configuredChannel, false);
            _configError = $"Cấu hình relay không hợp lệ (relay_config.json): {ex.Message}";
        }
    }

    public static HidRelayDeviceInfo? FindFirstDevice()
    {
        try
        {
            foreach (var (device, _) in GetMatchingDevices())
                return CreateDeviceInfo(device);
        }
        catch
        {
            // Không có HID hoặc hệ điều hành không hỗ trợ HID: coi như không tìm thấy.
        }

        return null;
    }

    public static bool HasRelayDevice() => FindFirstDevice() != null;

    public static byte[] BuildHidOutputReport(int maxOutputReportLength, byte[] command)
    {
        if (command == null || command.Length == 0)
            throw new ArgumentException("Lệnh relay HID không được rỗng.", nameof(command));

        int reportLength = Math.Max(5, maxOutputReportLength);
        if (command.Length + 1 > reportLength)
            throw new InvalidOperationException(
                $"Lệnh relay HID dài {command.Length + 1} byte nhưng thiết bị chỉ nhận report {reportLength} byte.");

        byte[] report = new byte[reportLength];
        report[0] = 0x00; // Report ID 0: module dùng output report không đánh số report ID
        Array.Copy(command, 0, report, 1, command.Length);
        return report;
    }

    public void SetOpen(bool open)
    {
        if (!string.IsNullOrEmpty(_configError))
            throw new InvalidOperationException(_configError);

        List<(HidDevice Device, HidRelayProtocol Protocol)> devices;
        try
        {
            devices = GetMatchingDevices();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Không thể quét thiết bị relay USB HID: {ex.Message}", ex);
        }

        if (devices.Count == 0)
            throw new InvalidOperationException(
                "Không tìm thấy module relay USB HID. Hãy cắm relay trực tiếp và chọn 'Tự động' hoặc 'USB HID' trong Cấu hình & Dữ liệu.");

        byte[] command = open ? _openCommand : _closeCommand;
        Exception? lastError = null;
        foreach (var (device, protocol) in devices)
        {
            try
            {
                SendCommand(device, protocol, command, open, _configuredChannel);
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        throw new InvalidOperationException(
            $"Không thể gửi lệnh tới relay USB HID: {lastError?.Message}",
            lastError);
    }

    public void Dispose()
    {
        // Mỗi lệnh tự mở/đóng thiết bị HID nên không giữ tài nguyên thường trú.
    }

    private static List<(HidDevice Device, HidRelayProtocol Protocol)> GetMatchingDevices()
    {
        var result = new List<(HidDevice Device, HidRelayProtocol Protocol)>();
        foreach (var device in DeviceList.Local.GetHidDevices())
        {
            HidRelayProtocol protocol = ResolveProtocol(device);
            if (protocol != HidRelayProtocol.None)
                result.Add((device, protocol));
        }
        return result;
    }

    private static HidRelayProtocol ResolveProtocol(HidDevice device)
    {
        if (device.VendorID == KnownNoyitoVendorId && device.ProductID == KnownNoyitoProductId)
            return HidRelayProtocol.OutputA0;

        if ((device.VendorID == KnownUsbRelayVendorId && device.ProductID == KnownUsbRelayProductId) ||
            (device.VendorID == KnownRelayBoardVendorId && device.ProductID == KnownRelayBoardProductId))
        {
            return HidRelayProtocol.FeatureUsbRelay;
        }

        string product = SafeGetString(device.GetProductName);
        string manufacturer = SafeGetString(device.GetManufacturer);
        string identity = $"{product} {manufacturer}".ToLowerInvariant();
        if (identity.Contains("usbrelay") ||
            identity.Contains("usb relay") ||
            identity.Contains("hid relay") ||
            identity.Contains("usb-relay"))
        {
            return HidRelayProtocol.OutputA0;
        }

        return HidRelayProtocol.None;
    }

    private static HidRelayDeviceInfo CreateDeviceInfo(HidDevice device)
    {
        return new HidRelayDeviceInfo(
            device.VendorID,
            device.ProductID,
            SafeGetString(device.GetProductName),
            SafeGetString(device.GetSerialNumber));
    }

    private static string SafeGetString(Func<string> getter)
    {
        try
        {
            return getter()?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void SendCommand(
        HidDevice device,
        HidRelayProtocol protocol,
        byte[] command,
        bool open,
        int channel)
    {
        if (!device.TryOpen(out HidStream? stream) || stream == null)
        {
            throw new IOException(
                $"Không mở được thiết bị HID (VID {device.VendorID:X4}, PID {device.ProductID:X4}).");
        }

        using (stream)
        {
            stream.WriteTimeout = 1500;
            if (protocol == HidRelayProtocol.FeatureUsbRelay)
            {
                int maxFeatureLength = device.GetMaxFeatureReportLength();
                int reportLength = maxFeatureLength >= 9 ? maxFeatureLength : 9;
                byte[] report = new byte[reportLength];
                report[0] = 0x00; // Report ID 0
                report[1] = open ? (byte)0xFF : (byte)0xFD;
                report[2] = (byte)UsbSerialRelayTransport.NormalizeChannel(channel);
                stream.SetFeature(report);
            }
            else
            {
                int maxOutputLength = device.GetMaxOutputReportLength();
                byte[] report = BuildHidOutputReport(maxOutputLength, command);
                stream.Write(report);
            }
        }
    }
}

/// <summary>
/// Transport tổng hợp cho relay USB: tự động ưu tiên module HID nếu có, nếu không sẽ dùng
/// cổng serial COM (mạch CH340). Có thể ép chế độ "hid" hoặc "serial" trong relay_config.json.
/// </summary>
public sealed class UsbRelayTransport :
    IRelayTransport,
    IRelayPortConfigurable,
    IRelayChannelConfigurable,
    IRelayConnectionConfigurable
{
    private readonly UsbSerialRelayTransport _serial = new();
    private readonly UsbHidRelayTransport _hid = new();
    private volatile string _connection;

    public UsbRelayTransport()
    {
        _connection = UsbSerialRelayTransport.ReadConfiguredConnection();
    }

    public void ApplyConfiguredPort(string? portName)
    {
        _serial.ApplyConfiguredPort(portName);
    }

    public void ApplyConfiguredChannel(int channel)
    {
        _serial.ApplyConfiguredChannel(channel);
        _hid.ApplyConfiguredChannel(channel);
    }

    public void ApplyConfiguredConnection(string connectionMode)
    {
        _connection = UsbSerialRelayTransport.NormalizeConnection(connectionMode);
    }

    public void SetOpen(bool open)
    {
        if (_connection == "serial")
        {
            _serial.SetOpen(open);
            return;
        }

        if (_connection == "hid")
        {
            _hid.SetOpen(open);
            return;
        }

        if (UsbHidRelayTransport.HasRelayDevice())
        {
            try
            {
                _hid.SetOpen(open);
                return;
            }
            catch (Exception hidError)
            {
                try
                {
                    _serial.SetOpen(open);
                    return;
                }
                catch (Exception serialError)
                {
                    throw new InvalidOperationException(
                        $"Không điều khiển được relay USB HID ({hidError.Message}). {serialError.Message}",
                        hidError);
                }
            }
        }

        _serial.SetOpen(open);
    }

    public void Dispose()
    {
        _hid.Dispose();
        _serial.Dispose();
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
        : this(new UsbRelayTransport())
    {
    }

    public RelayService(IRelayTransport transport)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
    }

    public string? ConfiguredPort => UsbSerialRelayTransport.ReadConfiguredPort();

    public int ConfiguredChannel => UsbSerialRelayTransport.ReadConfiguredChannel();

    public string ConfiguredConnection => UsbSerialRelayTransport.ReadConfiguredConnection();

    public string[] GetAvailablePorts() => UsbSerialRelayTransport.GetAvailablePortNames();

    public HidRelayDeviceInfo? FindHidRelay() => UsbHidRelayTransport.FindFirstDevice();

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

    public void SetConfiguredConnection(string connectionMode)
    {
        string normalized = UsbSerialRelayTransport.NormalizeConnection(connectionMode);
        UsbSerialRelayTransport.SaveConfiguredConnection(normalized);
        if (_transport is IRelayConnectionConfigurable configurable)
            configurable.ApplyConfiguredConnection(normalized);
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
