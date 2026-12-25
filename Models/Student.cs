using System;
using System.Linq;

namespace GymManagement.Models;

public class Student
{
    public Guid Id { get; private set; }

    public string LastName { get; private set; }
    public string FirstName { get; private set; }
    public string PhoneNumber { get; private set; }

    public DateTime ExpiredDay { get; private set; }
    public DateTime LastRegisterDate { get; private set; }

    public string FullName => $"{LastName} {FirstName}".Trim();

    public Student(
        string lastName,
        string firstName,
        string phoneNumber,
        DateTime expiredDay,
        DateTime lastRegisterDate)
        : this(Guid.NewGuid(), lastName, firstName, phoneNumber, expiredDay, lastRegisterDate)
    {
    }

    public Student(
        Guid id,
        string lastName,
        string firstName,
        string phoneNumber,
        DateTime expiredDay,
        DateTime lastRegisterDate)
    {
        if (id == Guid.Empty)
            id = Guid.NewGuid();

        Id = id;

        if (string.IsNullOrWhiteSpace(firstName))
            throw new ArgumentException("Tên học viên không được để trống.");

        LastName = lastName?.Trim() ?? string.Empty;
        FirstName = firstName.Trim();
        PhoneNumber = string.Empty;

        if (!SetPhone(phoneNumber))
            throw new ArgumentException("Số điện thoại không hợp lệ (cần đúng 10 chữ số hoặc để trống).");

        ExpiredDay = expiredDay.Date;
        LastRegisterDate = lastRegisterDate.Date;
    }

    public bool SetPhone(string phoneNumber)
    {
        var cleaned = phoneNumber?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            PhoneNumber = string.Empty;
            return true;
        }

        if (cleaned.Length != 10 || !cleaned.All(char.IsDigit))
            return false;

        PhoneNumber = cleaned;
        return true;
    }

    public void UpdateInfo(
        string lastName,
        string firstName,
        string phoneNumber,
        DateTime expiredDay,
        DateTime lastRegisterDate)
    {
        if (string.IsNullOrWhiteSpace(firstName))
            throw new ArgumentException("Tên học viên không được để trống.");

        var previousPhone = PhoneNumber;
        if (!SetPhone(phoneNumber))
        {
            PhoneNumber = previousPhone;
            throw new ArgumentException("Số điện thoại không hợp lệ (cần đúng 10 chữ số hoặc để trống).");
        }

        LastName = lastName?.Trim() ?? string.Empty;
        FirstName = firstName.Trim();
        ExpiredDay = expiredDay.Date;
        LastRegisterDate = lastRegisterDate.Date;
    }

    /// <summary>
    /// Số tháng khuyến mãi theo gói: 3 tháng tặng 1 tháng, 6 tháng tặng 3 tháng, 12 tháng tặng 6 tháng.
    /// </summary>
    public static int GetBonusMonths(int months)
    {
        return months switch
        {
            3 => 1,
            6 => 3,
            12 => 6,
            _ => 0
        };
    }

    public static int GetTotalMonthsWithBonus(int months)
    {
        return months + GetBonusMonths(months);
    }

    /// <summary>
    /// Ngày bắt đầu kỳ hạn mới khi gia hạn: bắt đầu từ ngày sau ngày hết hạn hiện tại.
    /// Học viên đã quá hạn thì tính từ hôm nay như trước đây.
    /// </summary>
    public DateTime CalculateRenewalStartDate(DateTime? referenceDate = null)
    {
        DateTime today = (referenceDate ?? DateTime.Today).Date;
        return ExpiredDay.Date < today
            ? today
            : ExpiredDay.Date.AddDays(1);
    }

    public DateTime CalculateRenewedExpiredDay(int months)
    {
        if (months <= 0)
            throw new ArgumentException("Số tháng gia hạn phải lớn hơn 0.");

        DateTime startDate = CalculateRenewalStartDate();
        return startDate.AddMonths(GetTotalMonthsWithBonus(months)).Date;
    }

    public void Renew(int months)
    {
        ExpiredDay = CalculateRenewedExpiredDay(months);
        LastRegisterDate = DateTime.Today;
    }

    public void RenewToDate(DateTime newExpiredDay)
    {
        var targetDate = newExpiredDay.Date;
        if (targetDate < DateTime.Today)
            throw new ArgumentException("Ngày hết hạn mới không được trước ngày hôm nay.");

        ExpiredDay = targetDate;
        LastRegisterDate = DateTime.Today;
    }

    public bool IsExpired(DateTime? referenceDate = null)
        => ExpiredDay.Date < (referenceDate?.Date ?? DateTime.Today);

    public bool IsExpiringToday(DateTime? referenceDate = null)
        => ExpiredDay.Date == (referenceDate?.Date ?? DateTime.Today);

    public bool IsActive(DateTime? referenceDate = null)
        => ExpiredDay.Date >= (referenceDate?.Date ?? DateTime.Today);

    public int GetOverdueDays(DateTime? referenceDate = null)
    {
        var today = referenceDate?.Date ?? DateTime.Today;
        return ExpiredDay.Date < today ? (today - ExpiredDay.Date).Days : 0;
    }
}
