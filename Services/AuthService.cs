using System;

namespace GymManagement.Services;

public static class AuthService
{
    private const string AdminUsername = "admin";
    private const string AdminPassword = "gymtoan1996";

    public static bool ValidateAdmin(string? username, string? password)
    {
        return string.Equals(username?.Trim(), AdminUsername, StringComparison.Ordinal)
            && string.Equals(password, AdminPassword, StringComparison.Ordinal);
    }
}
