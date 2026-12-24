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
}
