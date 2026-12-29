using GymManagement.Models;
using MongoDB.Bson;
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
    private readonly IStudentDatabaseService _database;
    private readonly List<Student> _students = new();
    private readonly Dictionary<Student, ObjectId> _studentIds = new(ReferenceEqualityComparer.Instance);

    public string DatabaseConfigFilePath => _database.ConfigFilePath;
    public string DatabaseName => _database.DatabaseName;
    public string ConfigurationError => _database.ConfigurationError ?? string.Empty;
    public string? DatabaseError { get; private set; }

    public StudentService()
        : this(new MongoStudentDatabaseService())
    {
    }

    public StudentService(IStudentDatabaseService database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        Reload();
    }

    public void Reload()
    {
        try
        {
            var records = _database.GetAll();
            _students.Clear();
            _studentIds.Clear();

            foreach (var record in records)
            {
                _students.Add(record.Student);
                _studentIds[record.Student] = record.Id;
            }

            DatabaseError = null;
        }
        catch (Exception ex)
        {
            DatabaseError = ex.Message;
        }
    }

    /// <summary>
    /// Thay thế toàn bộ danh sách học viên (dùng cho nhập Excel).
    /// </summary>
    public void ReplaceAllStudents(IEnumerable<Student> students)
    {
        ArgumentNullException.ThrowIfNull(students);

        var list = students.ToList();
        var records = _database.ReplaceAll(list);

        _students.Clear();
        _studentIds.Clear();
        foreach (var record in records)
        {
            _students.Add(record.Student);
            _studentIds[record.Student] = record.Id;
        }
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

        var record = _database.Add(student);
        _students.Add(student);
        _studentIds[student] = record.Id;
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
    public void UpdateStudent(
        Student existing,
        string lastName,
        string firstName,
        string phoneNumber,
        DateTime expiredDay,
        DateTime lastRegisterDate)
    {
        ArgumentNullException.ThrowIfNull(existing);

        if (!_studentIds.TryGetValue(existing, out var id))
            throw new InvalidOperationException("Không tìm thấy học viên!");

        var updated = new Student(
            lastName,
            firstName,
            phoneNumber,
            expiredDay,
            lastRegisterDate);

        if (!string.IsNullOrWhiteSpace(updated.PhoneNumber) &&
            _students.Any(s => !ReferenceEquals(s, existing) &&
                string.Equals(
                    s.PhoneNumber?.Trim(),
                    updated.PhoneNumber.Trim(),
                    StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Số điện thoại đã được đăng ký cho học viên khác!");
        }

        _database.Update(id, updated);

        existing.UpdateInfo(
            updated.LastName,
            updated.FirstName,
            updated.PhoneNumber,
            updated.ExpiredDay,
            updated.LastRegisterDate);
    }

    // Gia hạn học viên theo số tháng
    public Student RenewStudent(Student student, int months)
    {
        ArgumentNullException.ThrowIfNull(student);

        if (!_studentIds.TryGetValue(student, out var id))
            throw new InvalidOperationException("Không tìm thấy học viên!");

        DateTime newExpiredDay = student.CalculateRenewedExpiredDay(months);
        var updated = new Student(
            student.LastName,
            student.FirstName,
            student.PhoneNumber,
            newExpiredDay,
            DateTime.Today);

        _database.Update(id, updated);
        student.Renew(months);
        return student;
    }

    // Gia hạn học viên đến ngày cụ thể
    public Student RenewStudentToDate(Student student, DateTime newExpiredDay)
    {
        ArgumentNullException.ThrowIfNull(student);

        if (!_studentIds.TryGetValue(student, out var id))
            throw new InvalidOperationException("Không tìm thấy học viên!");

        var targetDate = newExpiredDay.Date;
        if (targetDate < DateTime.Today)
            throw new ArgumentException("Ngày hết hạn mới không được trước ngày hôm nay.");

        var updated = new Student(
            student.LastName,
            student.FirstName,
            student.PhoneNumber,
            targetDate,
            DateTime.Today);

        _database.Update(id, updated);
        student.RenewToDate(targetDate);
        return student;
    }

    // Xóa học viên
    public bool DeleteStudent(Student? student)
    {
        if (student == null)
            return false;

        if (!_studentIds.TryGetValue(student, out var id))
            return false;

        _database.Delete(id);
        _students.Remove(student);
        _studentIds.Remove(student);
        return true;
    }

    // Xóa học viên theo số điện thoại
    public bool DeleteStudent(string phoneNumber)
    {
        var student = FindByPhoneNumber(phoneNumber);
        if (student == null)
            return false;

        return DeleteStudent(student);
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
