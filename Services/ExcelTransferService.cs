using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using GymManagement.Models;

namespace GymManagement.Services;

/// <summary>
/// Nhập / xuất dữ liệu học viên giữa file Excel (.xlsx) và CSDL SQLite.
/// Không còn dùng file Excel làm nơi lưu trữ chính.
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

        foreach (var row in worksheet.RowsUsed().Skip(1))
        {
            if (row.CellsUsed().All(c => c.IsEmpty()))
                continue;

            string idText = row.Cell(1).GetString().Trim();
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

        int rowNumber = 2;
        foreach (var student in students)
        {
            WriteStudent(worksheet, rowNumber, student);
            rowNumber++;
        }

        workbook.SaveAs(fullPath);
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
}
