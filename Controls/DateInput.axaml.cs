using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;

namespace GymManagement.Controls;

/// <summary>
/// Ô nhập ngày gồm 3 trường Ngày / Tháng / Năm, được điền sẵn theo giá trị Date
/// (mặc định là ngày hiện tại) để người dùng chỉ cần sửa phần cần thay đổi.
/// </summary>
public partial class DateInput : UserControl
{
    public static readonly StyledProperty<DateTimeOffset?> DateProperty =
        AvaloniaProperty.Register<DateInput, DateTimeOffset?>(
            nameof(Date),
            defaultValue: new DateTimeOffset(DateTime.Today),
            defaultBindingMode: BindingMode.TwoWay);

    private bool _isUpdatingText;
    private bool _isUpdatingFromInput;

    public DateTimeOffset? Date
    {
        get => GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    public DateInput()
    {
        InitializeComponent();
        UpdateParts(Date);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DateProperty && !_isUpdatingFromInput)
            UpdateParts(Date);
    }

    private void OnPartGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is TextBox box)
            box.SelectAll();
    }

    private void OnPartTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isUpdatingText || sender is not TextBox box)
            return;

        var current = box.Text ?? string.Empty;
        var digits = new string(current.Where(char.IsDigit).ToArray());
        var maxLength = box == YearBox ? 4 : 2;
        if (digits.Length > maxLength)
            digits = digits[..maxLength];

        if (digits != current)
        {
            _isUpdatingText = true;
            box.Text = digits;
            box.CaretIndex = digits.Length;
            _isUpdatingText = false;
        }

        SyncDateFromParts();
    }

    private void SyncDateFromParts()
    {
        DateTimeOffset? result = null;

        var hasDay = int.TryParse(DayBox.Text, out var day);
        var hasMonth = int.TryParse(MonthBox.Text, out var month);
        var hasYear = int.TryParse(YearBox.Text, out var year) && YearBox.Text?.Length == 4;

        if (hasDay && hasMonth && hasYear && year >= 1900 && year <= 2100)
        {
            try
            {
                result = new DateTimeOffset(new DateTime(year, month, day));
            }
            catch (ArgumentOutOfRangeException)
            {
                result = null;
            }
        }

        _isUpdatingFromInput = true;
        try
        {
            SetCurrentValue(DateProperty, result);
        }
        finally
        {
            _isUpdatingFromInput = false;
        }
    }

    private void UpdateParts(DateTimeOffset? date)
    {
        _isUpdatingText = true;
        try
        {
            if (date is null)
            {
                DayBox.Text = string.Empty;
                MonthBox.Text = string.Empty;
                YearBox.Text = string.Empty;
            }
            else
            {
                var value = date.Value.Date;
                DayBox.Text = value.Day.ToString();
                MonthBox.Text = value.Month.ToString();
                YearBox.Text = value.Year.ToString();
            }
        }
        finally
        {
            _isUpdatingText = false;
        }
    }
}
