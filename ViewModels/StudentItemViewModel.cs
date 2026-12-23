using System;
using System.Linq;
using GymManagement.Models;

namespace GymManagement.ViewModels;

public class StudentItemViewModel
{
    public Student Model { get; }

    public Guid Id => Model.Id;
    public string LastName => Model.LastName;
    public string FirstName => Model.FirstName;
    public string FullName => Model.FullName;
    public string PhoneNumber => Model.PhoneNumber;
    public string PhoneDisplay => string.IsNullOrWhiteSpace(Model.PhoneNumber) ? "—" : Model.PhoneNumber;

    public DateTime ExpiredDay => Model.ExpiredDay;
    public DateTime LastRegisterDate => Model.LastRegisterDate;
    public string ExpiredDayText => Model.ExpiredDay.ToString("dd/MM/yyyy");
    public string LastRegisterDateText => Model.LastRegisterDate.ToString("dd/MM/yyyy");

    public bool IsExpired { get; }
    public bool IsExpiringToday { get; }
    public bool IsActive { get; }
    public int OverdueDays { get; }

    public string StatusText => IsExpired
        ? "Hết hạn"
        : IsExpiringToday
            ? "Hết hạn hôm nay"
            : "Còn hạn";

    public string StatusBackground => IsExpired
        ? "#301014"
        : IsExpiringToday
            ? "#2D2007"
            : "#0D2818";

    public string StatusForeground => IsExpired
        ? "#F87171"
        : IsExpiringToday
            ? "#FBBF24"
            : "#4ADE80";

    public string OverdueBadgeText => OverdueDays > 0 ? $"Quá hạn {OverdueDays} ngày" : StatusText;

    public string Initials
    {
        get
        {
            var parts = FullName
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "HV";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
        }
    }

    public StudentItemViewModel(Student student, DateTime? referenceDate = null)
    {
        Model = student;
        var today = referenceDate?.Date ?? DateTime.Today;
        IsExpired = student.IsExpired(today);
        IsExpiringToday = student.IsExpiringToday(today);
        IsActive = student.IsActive(today);
        OverdueDays = student.GetOverdueDays(today);
    }
}
