using GymManagement.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GymManagement.Services;

public record DashboardStats(
    int TotalStudents,
    int ActiveStudents,
    int ExpiredStudents,
    int ExpiringTodayStudents,
    int RegisteredOrRenewedThisMonth);

public class StudentService
{
    private ExcelService? _excelService;
    private readonly List<Student> _students = new();

    public string DataFilePath => _excelService?.FilePath ?? string.Empty;

    public StudentService()
        : this(new ExcelService())
    {
    }

    public StudentService(ExcelService? excelService)
    {
        _excelService = excelService;
        Reload();
    }

    public void Reload()
    {
        _students.Clear();
        if (_excelService != null)
        {
            _students.AddRange(_excelService.GetAllStudents());
        }
    }

    // Chuyển sang file Excel khác; chỉ đổi dữ liệu khi file hợp lệ và đọc được.
    public void SwitchExcelFile(string filePath)
    {
        var excel = new ExcelService(filePath);
        excel.EnsureValidWorkbook();
        var students = excel.GetAllStudents();

        _excelService = excel;
        _students.Clear();
        _students.AddRange(students);
    }

    // Lấy toàn bộ học viên
    public IReadOnlyList<Student> GetAll()
    {
        return _students
            .OrderBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ToList()
            .AsReadOnly();
    }

    // Tìm học viên theo ID
    public Student? FindById(Guid id)
    {
        return _students.FirstOrDefault(s => s.Id == id);
    }

    // Thêm học viên
    public void AddStudent(Student student)
    {
        if (student == null)
            throw new ArgumentNullException(nameof(student));

        if (!string.IsNullOrWhiteSpace(student.PhoneNumber) &&
            _students.Any(s => string.Equals(
                s.PhoneNumber?.Trim(),
                student.PhoneNumber.Trim(),
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Số điện thoại đã được đăng ký!");
        }

        _excelService?.AddStudent(student);
        _students.Add(student);
    }

    // Tìm học viên theo số điện thoại
    public Student? FindByPhoneNumber(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
            return null;

        return _students.FirstOrDefault(s =>
            string.Equals(
                s.PhoneNumber?.Trim(),
                phoneNumber.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }

    // Tìm học viên theo họ tên
    public List<Student> FindByName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return GetAll().ToList();

        string keyword = name.Trim();
        return _students
            .Where(s => s.FullName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Cập nhật thông tin học viên
    public void UpdateStudent(Student student)
    {
        if (student == null)
            throw new ArgumentNullException(nameof(student));

        var existing = _students.FirstOrDefault(s => s.Id == student.Id);

        if (existing == null)
            throw new InvalidOperationException("Không tìm thấy học viên!");

        if (!string.IsNullOrWhiteSpace(student.PhoneNumber) &&
            _students.Any(s => s.Id != student.Id &&
                string.Equals(
                    s.PhoneNumber?.Trim(),
                    student.PhoneNumber.Trim(),
                    StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Số điện thoại đã được đăng ký cho học viên khác!");
        }

        existing.UpdateInfo(
            student.LastName,
            student.FirstName,
            student.PhoneNumber,
            student.ExpiredDay,
            student.LastRegisterDate);

        _excelService?.UpdateStudent(existing);
    }

    // Gia hạn học viên theo số tháng
    public Student RenewStudent(Guid id, int months)
    {
        var existing = _students.FirstOrDefault(s => s.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy học viên!");

        existing.Renew(months);
        _excelService?.UpdateStudent(existing);
        return existing;
    }

    // Gia hạn học viên đến ngày cụ thể
    public Student RenewStudentToDate(Guid id, DateTime newExpiredDay)
    {
        var existing = _students.FirstOrDefault(s => s.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy học viên!");

        existing.RenewToDate(newExpiredDay);
        _excelService?.UpdateStudent(existing);
        return existing;
    }

    // Xóa học viên theo ID
    public bool DeleteStudent(Guid id)
    {
        var student = FindById(id);
        if (student == null)
            return false;

        _excelService?.DeleteStudent(id);
        _students.Remove(student);
        return true;
    }

    // Xóa học viên theo số điện thoại
    public bool DeleteStudent(string phoneNumber)
    {
        var student = FindByPhoneNumber(phoneNumber);
        if (student == null)
            return false;

        return DeleteStudent(student.Id);
    }

    // Thống kê tổng quan cho Dashboard
    public DashboardStats GetDashboardStats(DateTime? referenceDate = null)
    {
        var today = referenceDate?.Date ?? DateTime.Today;

        int total = _students.Count;
        int active = _students.Count(s => s.IsActive(today));
        int expired = _students.Count(s => s.IsExpired(today));
        int expiringToday = _students.Count(s => s.IsExpiringToday(today));
        int registeredThisMonth = _students.Count(s =>
            s.LastRegisterDate.Month == today.Month &&
            s.LastRegisterDate.Year == today.Year);

        return new DashboardStats(total, active, expired, expiringToday, registeredThisMonth);
    }

    // Học viên đăng ký/gia hạn trong tháng/năm
    public List<Student> GetRegisteredOrRenewedInMonth(int month, int year)
    {
        return _students
            .Where(s => s.LastRegisterDate.Month == month && s.LastRegisterDate.Year == year)
            .OrderByDescending(s => s.LastRegisterDate)
            .ThenBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Danh sách học viên quá hạn (ngày hết hạn trước hôm nay)
    public List<Student> GetOverdueStudents(DateTime? referenceDate = null)
    {
        var today = referenceDate?.Date ?? DateTime.Today;
        return _students
            .Where(s => s.IsExpired(today))
            .OrderBy(s => s.ExpiredDay)
            .ThenBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Danh sách học viên hết hạn hôm nay
    public List<Student> GetExpiringTodayStudents(DateTime? referenceDate = null)
    {
        var today = referenceDate?.Date ?? DateTime.Today;
        return _students
            .Where(s => s.IsExpiringToday(today))
            .OrderBy(s => s.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Lấy danh sách năm phục vụ bộ lọc thống kê
    public List<int> GetAvailableYears()
    {
        var currentYear = DateTime.Today.Year;
        var years = _students
            .Select(s => s.LastRegisterDate.Year)
            .Append(currentYear)
            .Append(currentYear - 1)
            .Append(currentYear + 1)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

        return years;
    }
}
