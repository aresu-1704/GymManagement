using System;

namespace GymManagement.Services;

public enum UserRole
{
    Admin,
    Staff
}

public static class AuthService
{
    private const string AdminUsername = "admin";
    private const string AdminPassword = "010605";
    private const string StaffUsername = "ToanGym";
    private const string StaffPassword = "gymtoan1996";
    private const string SecondaryPassword = "4354";

    public static UserRole? Authenticate(string? username, string? password)
    {
        var user = username?.Trim() ?? string.Empty;

        if (string.Equals(user, AdminUsername, StringComparison.Ordinal) &&
            string.Equals(password, AdminPassword, StringComparison.Ordinal))
        {
            return UserRole.Admin;
        }

        if (string.Equals(user, StaffUsername, StringComparison.Ordinal) &&
            string.Equals(password, StaffPassword, StringComparison.Ordinal))
        {
            return UserRole.Staff;
        }

        return null;
    }

    public static bool ValidateAdmin(string? username, string? password)
        => Authenticate(username, password) == UserRole.Admin;

    /// <summary>
    /// Mật khẩu cấp 2 gồm 4 chữ số, dùng để xác thực trước khi thực hiện
    /// các thao tác thêm / sửa / xóa / gia hạn học viên.
    /// </summary>
    public static bool ValidateSecondaryPassword(string? code)
        => string.Equals(code, SecondaryPassword, StringComparison.Ordinal);
}
