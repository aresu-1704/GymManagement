using System;
using System.ComponentModel;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GymManagement.ViewModels;

namespace GymManagement.Views;

public partial class MainWindow : Window
{
    private bool _updatingSecondaryDigits;
    private MainViewModel? _attachedViewModel;
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        KeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;
        DataContextChanged += OnWindowDataContextChanged;
        AttachViewModel(DataContext as MainViewModel);
    }

    /// <summary>
    /// Cho phép cửa sổ đóng thật sự (chỉ dùng khi người dùng chọn thoát ứng dụng).
    /// </summary>
    public void AllowClose()
    {
        _allowClose = true;
    }

    /// <summary>
    /// Hiện lại cửa sổ từ khay hệ thống.
    /// </summary>
    public void ShowFromBackground()
    {
        Show();
        if (WindowState != WindowState.FullScreen)
            WindowState = WindowState.FullScreen;
        Activate();
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        // Tự động mở toàn màn hình khi khởi động ứng dụng (giống nhấn F11).
        if (WindowState != WindowState.FullScreen)
            WindowState = WindowState.FullScreen;

        if (DataContext is not MainViewModel vm)
            return;

        vm.StartUpdateCheckTimer();
        await vm.CheckForUpdatesAsync();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose)
            return;

        // Đóng cửa sổ bằng nút X / Alt+F4 chỉ ẩn xuống khay hệ thống;
        // ứng dụng và API vẫn tiếp tục chạy ngầm.
        e.Cancel = true;
        Hide();
    }

    private void OnWindowDataContextChanged(object? sender, EventArgs e)
    {
        AttachViewModel(DataContext as MainViewModel);
    }

    private void AttachViewModel(MainViewModel? vm)
    {
        if (_attachedViewModel != null)
            _attachedViewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _attachedViewModel = vm;

        if (_attachedViewModel != null)
            _attachedViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.IsSecondaryPasswordOpen))
            return;

        if (DataContext is MainViewModel vm && vm.IsSecondaryPasswordOpen)
        {
            ClearSecondaryDigits();
            Dispatcher.UIThread.Post(() => SecondaryDigit1.Focus(), DispatcherPriority.Input);
        }
        else
        {
            ClearSecondaryDigits();
        }
    }

    private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.IsSecondaryPasswordOpen)
        {
            if (e.Key == Key.Escape)
            {
                vm.CancelSecondaryPassword();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter)
            {
                SubmitSecondaryPassword();
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.F10)
        {
            if (DataContext is MainViewModel mainVm && mainVm.IsLoggedIn)
            {
                e.Handled = true;
                await mainVm.ToggleDoorAsync();
            }
            return;
        }

        if (e.Key != Key.F11)
            return;

        WindowState = WindowState == WindowState.FullScreen
            ? WindowState.Normal
            : WindowState.FullScreen;
        e.Handled = true;
    }

    private TextBox[] SecondaryDigitBoxes =>
        new[] { SecondaryDigit1, SecondaryDigit2, SecondaryDigit3, SecondaryDigit4 };

    private void ClearSecondaryDigits()
    {
        _updatingSecondaryDigits = true;
        try
        {
            foreach (var box in SecondaryDigitBoxes)
                box.Text = string.Empty;
        }
        finally
        {
            _updatingSecondaryDigits = false;
        }
    }

    private void OnSecondaryDigitTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_updatingSecondaryDigits || sender is not TextBox box)
            return;

        var boxes = SecondaryDigitBoxes;
        int index = Array.IndexOf(boxes, box);
        if (index < 0)
            return;

        string digits = new string((box.Text ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length > 1)
            digits = digits[^1..];

        if (!string.Equals(box.Text, digits, StringComparison.Ordinal))
        {
            _updatingSecondaryDigits = true;
            try
            {
                box.Text = digits;
                box.CaretIndex = digits.Length;
            }
            finally
            {
                _updatingSecondaryDigits = false;
            }
        }

        if (digits.Length == 1)
        {
            if (DataContext is MainViewModel vm)
                vm.ClearSecondaryPasswordError();

            if (index < boxes.Length - 1)
                boxes[index + 1].Focus();
            else if (boxes.All(b => !string.IsNullOrWhiteSpace(b.Text)))
                SubmitSecondaryPassword();
        }
    }

    private void OnSecondaryDigitKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box)
            return;

        var boxes = SecondaryDigitBoxes;
        int index = Array.IndexOf(boxes, box);
        if (index < 0)
            return;

        if (e.Key == Key.Back && string.IsNullOrEmpty(box.Text) && index > 0)
        {
            boxes[index - 1].Text = string.Empty;
            boxes[index - 1].Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && index > 0)
        {
            boxes[index - 1].Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Right && index < boxes.Length - 1)
        {
            boxes[index + 1].Focus();
            e.Handled = true;
        }
    }

    private void OnSecondaryDigitGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is TextBox box)
            Dispatcher.UIThread.Post(() => box.SelectAll(), DispatcherPriority.Input);
    }

    private void SubmitSecondaryPassword()
    {
        if (DataContext is not MainViewModel vm)
            return;

        var boxes = SecondaryDigitBoxes;
        var code = new StringBuilder();
        foreach (var box in boxes)
            code.Append(new string((box.Text ?? string.Empty).Where(char.IsDigit).ToArray()));

        if (code.Length < 4)
        {
            vm.SetSecondaryPasswordError("Vui lòng nhập đủ 4 chữ số mật khẩu cấp 2.");
            return;
        }

        if (!vm.VerifySecondaryPassword(code.ToString()))
        {
            ClearSecondaryDigits();
            SecondaryDigit1.Focus();
        }
    }

    private void OnSecondaryConfirmClick(object? sender, RoutedEventArgs e)
    {
        SubmitSecondaryPassword();
    }

    private void OnSecondaryCancelClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.CancelSecondaryPassword();
    }

    private async void OnOpenUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null)
            return;

        if (Uri.TryCreate(vm.UpdateUrl, UriKind.Absolute, out var uri))
            await topLevel.Launcher.LaunchUriAsync(uri);
    }
}
