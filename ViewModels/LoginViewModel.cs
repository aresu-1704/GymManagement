using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymManagement.Services;

namespace GymManagement.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly Action _onLoginSuccess;

    [ObservableProperty]
    public partial string Username { get; set; } = "admin";

    [ObservableProperty]
    public partial string Password { get; set; } = "gymtoan1996";

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial bool ShowPassword { get; set; }

    public char PasswordChar => ShowPassword ? '\0' : '•';

    public LoginViewModel(Action onLoginSuccess)
    {
        _onLoginSuccess = onLoginSuccess;
    }

    partial void OnShowPasswordChanged(bool value)
    {
        OnPropertyChanged(nameof(PasswordChar));
    }

    partial void OnUsernameChanged(string value)
    {
        if (HasError) ClearError();
    }

    partial void OnPasswordChanged(string value)
    {
        if (HasError) ClearError();
    }

    [RelayCommand]
    private void Login()
    {
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            ShowError("Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.");
            return;
        }

        if (!AuthService.ValidateAdmin(Username, Password))
        {
            ShowError("Tên đăng nhập hoặc mật khẩu không chính xác.");
            return;
        }

        ClearError();
        _onLoginSuccess();
    }

    [RelayCommand]
    private void ToggleShowPassword()
    {
        ShowPassword = !ShowPassword;
    }

    public void Reset()
    {
        Username = "admin";
        Password = "gymtoan1996";
        ShowPassword = false;
        ClearError();
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasError = true;
    }

    private void ClearError()
    {
        ErrorMessage = string.Empty;
        HasError = false;
    }
}
