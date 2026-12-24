using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GymManagement.Models;

namespace GymManagement.Services;

public class ExcelService
{
    private readonly string _filePath;
    private const string SheetName = "DSHV";
    private const int MaxBackups = 20;

    public string FilePath => _filePath;

    public ExcelService()
        : this(GetDefaultFilePath())
    {
    }

    public ExcelService(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Đường dẫn file Excel không hợp lệ.", nameof(filePath));

        _filePath = filePath;

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        Initialize();
    }

    private static string AppDataDirectory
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

    private static string LastFilePathSetting => Path.Combine(AppDataDirectory, "last_excel_path.txt");

    private static string GetDefaultFilePath()
    {
        string directory = AppDataDirectory;

        try
        {
            if (File.Exists(LastFilePathSetting))
            {
                string saved = File.ReadAllText(LastFilePathSetting).Trim();
                if (!string.IsNullOrWhiteSpace(saved) && File.Exists(saved))
                    return saved;
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc cấu hình, dùng file mặc định
        }

        return Path.Combine(directory, "DSHV.xlsx");
    }

    // Lưu đường dẫn file Excel người dùng đã chọn để dùng lại ở lần mở sau
    public static void SaveSelectedFilePath(string filePath)
    {
        try
        {
            File.WriteAllText(LastFilePathSetting, filePath);
        }
        catch
        {
            // Không lưu được cấu hình cũng không ảnh hưởng phiên làm việc hiện tại
        }
    }

    // Kiểm tra file Excel có sheet dữ liệu chuẩn hay không
    public void EnsureValidWorkbook()
    {
        using var workbook = new XLWorkbook(_filePath);
        if (!workbook.TryGetWorksheet(SheetName, out _))
            throw new InvalidOperationException(
                $"File Excel không chứa sheet dữ liệu \"{SheetName}\".");
    }

    // Tạo file Excel nếu chưa tồn tại
    private void Initialize()
    {
        if (File.Exists(_filePath))
            return;

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(SheetName);

        worksheet.Cell("A1").Value = "ID";
        worksheet.Cell("B1").Value = "Họ";
        worksheet.Cell("C1").Value = "Tên";
        worksheet.Cell("D1").Value = "Số điện thoại";
        worksheet.Cell("E1").Value = "Ngày hết hạn";
        worksheet.Cell("F1").Value = "Ngày đăng ký/gia hạn gần nhất";

        var header = worksheet.Range("A1:F1");
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#DC2626");
        header.Style.Font.FontColor = XLColor.White;

        worksheet.Column("A").Width = 38;
        worksheet.Column("B").Width = 22;
        worksheet.Column("C").Width = 16;
        worksheet.Column("D").Width = 18;
        worksheet.Column("E").Width = 18;
        worksheet.Column("F").Width = 30;

        worksheet.Column("D").Style.NumberFormat.Format = "@";
        worksheet.Column("E").Style.DateFormat.Format = "dd/MM/yyyy";
        worksheet.Column("F").Style.DateFormat.Format = "dd/MM/yyyy";

        workbook.SaveAs(_filePath);
    }

    // Đọc toàn bộ học viên
    public List<Student> GetAllStudents()
    {
        var students = new List<Student>();

        if (!File.Exists(_filePath))
        {
            Initialize();
            return students;
        }

        using var workbook = new XLWorkbook(_filePath);

        if (!workbook.TryGetWorksheet(SheetName, out var worksheet))
            return students;

        foreach (var row in worksheet.RowsUsed().Skip(1))
        {
            if (row.CellsUsed().All(c => c.IsEmpty()))
                continue;

            var idText = row.Cell(1).GetString().Trim();
            Guid id = Guid.TryParse(idText, out var parsedId) ? parsedId : Guid.NewGuid();

            string lastName = row.Cell(2).GetString().Trim();
            string firstName = row.Cell(3).GetString().Trim();

            if (string.IsNullOrWhiteSpace(firstName))
                continue;

            string phone = row.Cell(4).GetString().Trim();

            DateTime expiredDay = ReadDate(row.Cell(5), DateTime.Today);
            DateTime lastRegisterDate = ReadDate(row.Cell(6), DateTime.Today);

            students.Add(new Student(
                id,
                lastName,
                firstName,
                phone,
                expiredDay,
                lastRegisterDate
            ));
        }

        return students;
    }

    // Thêm học viên
    public void AddStudent(Student student)
    {
        Backup();

        using var workbook = new XLWorkbook(_filePath);
        var worksheet = workbook.Worksheet(SheetName);

        int lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;
        int newRow = lastRow + 1;

        WriteStudent(worksheet, newRow, student);

        workbook.Save();
    }

    // Cập nhật học viên theo ID
    public void UpdateStudent(Student student)
    {
        Backup();

        using var workbook = new XLWorkbook(_filePath);
        var worksheet = workbook.Worksheet(SheetName);

        var row = FindRowById(worksheet, student.Id);
        if (row == null)
            throw new InvalidOperationException("Không tìm thấy học viên trong file Excel.");

        WriteStudent(worksheet, row.RowNumber(), student);

        workbook.Save();
    }

    // Cập nhật học viên theo số dòng Excel
    public void UpdateStudent(int rowNumber, Student student)
    {
        if (rowNumber < 2)
            throw new ArgumentException("Dòng học viên không hợp lệ.");

        Backup();

        using var workbook = new XLWorkbook(_filePath);
        var worksheet = workbook.Worksheet(SheetName);

        if (worksheet.Cell(rowNumber, 1).IsEmpty())
            throw new InvalidOperationException("Không tìm thấy học viên.");

        WriteStudent(worksheet, rowNumber, student);

        workbook.Save();
    }

    // Xóa học viên theo ID
    public void DeleteStudent(Guid id)
    {
        Backup();

        using var workbook = new XLWorkbook(_filePath);
        var worksheet = workbook.Worksheet(SheetName);

        var row = FindRowById(worksheet, id);
        if (row == null)
            throw new InvalidOperationException("Không tìm thấy học viên trong file Excel.");

        row.Delete();

        workbook.Save();
    }

    // Xóa học viên theo số dòng Excel
    public void DeleteStudent(int rowNumber)
    {
        if (rowNumber < 2)
            throw new ArgumentException("Dòng học viên không hợp lệ.");

        Backup();

        using var workbook = new XLWorkbook(_filePath);
        var worksheet = workbook.Worksheet(SheetName);

        if (worksheet.Cell(rowNumber, 1).IsEmpty())
            throw new InvalidOperationException("Không tìm thấy học viên.");

        worksheet.Row(rowNumber).Delete();

        workbook.Save();
    }

    private static IXLRow? FindRowById(IXLWorksheet worksheet, Guid id)
    {
        string targetId = id.ToString();
        return worksheet.RowsUsed()
            .Skip(1)
            .FirstOrDefault(r => string.Equals(
                r.Cell(1).GetString().Trim(),
                targetId,
                StringComparison.OrdinalIgnoreCase));
    }

    private static DateTime ReadDate(IXLCell cell, DateTime fallback)
    {
        if (cell.IsEmpty())
            return fallback;

        if (cell.DataType == XLDataType.DateTime)
            return cell.GetDateTime().Date;

        if (cell.TryGetValue<DateTime>(out var parsedValue))
            return parsedValue.Date;

        var text = cell.GetString().Trim();
        string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "MM/dd/yyyy" };
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact.Date;

        if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("vi-VN"), DateTimeStyles.None, out var viDate))
            return viDate.Date;

        return fallback;
    }

    // Ghi thông tin học viên
    private static void WriteStudent(
        IXLWorksheet worksheet,
        int rowNumber,
        Student student)
    {
        worksheet.Cell(rowNumber, 1).Value = student.Id.ToString();
        worksheet.Cell(rowNumber, 2).Value = student.LastName;
        worksheet.Cell(rowNumber, 3).Value = student.FirstName;

        var phoneCell = worksheet.Cell(rowNumber, 4);
        phoneCell.Style.NumberFormat.Format = "@";
        phoneCell.Value = student.PhoneNumber;

        var expiredCell = worksheet.Cell(rowNumber, 5);
        expiredCell.Value = student.ExpiredDay.Date;
        expiredCell.Style.DateFormat.Format = "dd/MM/yyyy";

        var registerCell = worksheet.Cell(rowNumber, 6);
        registerCell.Value = student.LastRegisterDate.Date;
        registerCell.Style.DateFormat.Format = "dd/MM/yyyy";
    }

    // Sao lưu trước khi ghi (giữ tối đa 20 bản gần nhất)
    private void Backup()
    {
        if (!File.Exists(_filePath))
            return;

        string dir = Path.GetDirectoryName(_filePath)!;
        string backupPath = Path.Combine(
            dir,
            $"DSHV_Backup_{DateTime.Now:yyyyMMdd_HHmmssfff}.xlsx");

        File.Copy(_filePath, backupPath, overwrite: true);

        try
        {
            var oldBackups = Directory.GetFiles(dir, "DSHV_Backup_*.xlsx")
                .OrderByDescending(f => f)
                .Skip(MaxBackups)
                .ToList();

            foreach (var old in oldBackups)
                File.Delete(old);
        }
        catch
        {
            // Bỏ qua lỗi dọn bản sao lưu cũ
        }
    }
}
