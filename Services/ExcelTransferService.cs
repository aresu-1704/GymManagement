using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using GymManagement.Models;

namespace GymManagement.Services;

/// <summary>
/// Nhập / xuất dữ liệu học viên giữa file Excel (.xlsx) và CSDL MongoDB Atlas.
/// Không dùng file Excel làm nơi lưu trữ chính và không lưu ID do MongoDB quản lý.
/// </summary>
public static class ExcelTransferService
{
    public const string SheetName = "DSHV";

    public static List<Student> ReadStudents(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Đường dẫn file Excel không hợp lệ.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException("Không tìm thấy file Excel.", filePath);

        using var workbook = new XLWorkbook(filePath);
        if (!workbook.TryGetWorksheet(SheetName, out var worksheet))
            throw new InvalidOperationException($"File Excel không chứa sheet dữ liệu \"{SheetName}\".");

        var students = new List<Student>();
        var rows = worksheet.RowsUsed().ToList();
        if (rows.Count < 2)
            return students;

        var headerRow = rows[0];

        int lastNameColumn = FindHeaderColumn(headerRow, "Họ");
        int firstNameColumn = FindHeaderColumn(headerRow, "Tên");
        int phoneColumn = FindHeaderColumn(headerRow, "Số điện thoại");
        int expiredColumn = FindHeaderColumn(headerRow, "Ngày hết hạn");
        int registerColumn = FindHeaderColumnStartsWith(headerRow, "Ngày đăng ký");

        bool headersFound =
            lastNameColumn > 0 &&
            firstNameColumn > 0 &&
            phoneColumn > 0 &&
            expiredColumn > 0 &&
            registerColumn > 0;

        if (!headersFound)
        {
            // Hỗ trợ cả file cũ 6 cột có cột ID (bỏ qua ID) và file mới 5 cột không có ID.
            bool hasIdColumn = HasHeader(headerRow, "ID");
            if (!hasIdColumn)
            {
                hasIdColumn = rows.Skip(1)
                    .Any(r => !r.Cell(1).IsEmpty() && !r.Cell(6).IsEmpty() &&
                              !string.IsNullOrWhiteSpace(r.Cell(2).GetString()));
            }

            int offset = hasIdColumn ? 1 : 0;
            lastNameColumn = 1 + offset;
            firstNameColumn = 2 + offset;
            phoneColumn = 3 + offset;
            expiredColumn = 4 + offset;
            registerColumn = 5 + offset;
        }

        foreach (var row in rows.Skip(1))
        {
            if (row.CellsUsed().All(c => c.IsEmpty()))
                continue;

            string lastName = row.Cell(lastNameColumn).GetString().Trim();
            string firstName = row.Cell(firstNameColumn).GetString().Trim();

            if (string.IsNullOrWhiteSpace(firstName))
                continue;

            string phone = row.Cell(phoneColumn).GetString().Trim();
            DateTime expiredDay = ReadDate(row.Cell(expiredColumn), DateTime.Today);
            DateTime lastRegisterDate = ReadDate(row.Cell(registerColumn), DateTime.Today);

            students.Add(new Student(
                lastName,
                firstName,
                phone,
                expiredDay,
                lastRegisterDate));
        }

        return students;
    }

    public static void ExportStudents(string filePath, IEnumerable<Student> students)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Đường dẫn file Excel không hợp lệ.", nameof(filePath));

        string fullPath = Path.GetFullPath(filePath);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add(SheetName);

        worksheet.Cell("A1").Value = "Họ";
        worksheet.Cell("B1").Value = "Tên";
        worksheet.Cell("C1").Value = "Số điện thoại";
        worksheet.Cell("D1").Value = "Ngày hết hạn";
        worksheet.Cell("E1").Value = "Ngày đăng ký/gia hạn gần nhất";

        var header = worksheet.Range("A1:E1");
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#DC2626");
        header.Style.Font.FontColor = XLColor.White;

        worksheet.Column("A").Width = 22;
        worksheet.Column("B").Width = 16;
        worksheet.Column("C").Width = 18;
        worksheet.Column("D").Width = 18;
        worksheet.Column("E").Width = 30;

        worksheet.Column("C").Style.NumberFormat.Format = "@";
        worksheet.Column("D").Style.DateFormat.Format = "dd/MM/yyyy";
        worksheet.Column("E").Style.DateFormat.Format = "dd/MM/yyyy";

        int rowNumber = 2;
        foreach (var student in students)
        {
            WriteStudent(worksheet, rowNumber, student);
            rowNumber++;
        }

        workbook.SaveAs(fullPath);
    }

    private static int FindHeaderColumn(IXLRow headerRow, string headerText)
    {
        foreach (var cell in headerRow.CellsUsed())
        {
            if (string.Equals(cell.GetString().Trim(), headerText, StringComparison.CurrentCultureIgnoreCase))
                return cell.Address.ColumnNumber;
        }

        return 0;
    }

    private static int FindHeaderColumnStartsWith(IXLRow headerRow, string prefix)
    {
        foreach (var cell in headerRow.CellsUsed())
        {
            if (cell.GetString().Trim().StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
                return cell.Address.ColumnNumber;
        }

        return 0;
    }

    private static bool HasHeader(IXLRow headerRow, string headerText)
    {
        return FindHeaderColumn(headerRow, headerText) > 0;
    }

    private static DateTime ReadDate(IXLCell cell, DateTime fallback)
    {
        if (cell.IsEmpty())
            return fallback.Date;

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

        return fallback.Date;
    }

    private static void WriteStudent(IXLWorksheet worksheet, int rowNumber, Student student)
    {
        worksheet.Cell(rowNumber, 1).Value = student.LastName;
        worksheet.Cell(rowNumber, 2).Value = student.FirstName;

        var phoneCell = worksheet.Cell(rowNumber, 3);
        phoneCell.Style.NumberFormat.Format = "@";
        phoneCell.Value = student.PhoneNumber;

        var expiredCell = worksheet.Cell(rowNumber, 4);
        expiredCell.Value = student.ExpiredDay.Date;
        expiredCell.Style.DateFormat.Format = "dd/MM/yyyy";

        var registerCell = worksheet.Cell(rowNumber, 5);
        registerCell.Value = student.LastRegisterDate.Date;
        registerCell.Style.DateFormat.Format = "dd/MM/yyyy";
    }
}
