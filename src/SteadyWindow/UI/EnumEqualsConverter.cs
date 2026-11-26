using System;
using System.Globalization;
using System.Windows.Data;

namespace SteadyWindow.UI;

/// <summary>열거형 값이 ConverterParameter와 같으면 true. 라디오 버튼 묶음을 열거형 속성에 연결할 때 쓴다.</summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value != null && parameter != null && string.Equals(value.ToString(), parameter.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter != null ? Enum.Parse(targetType, parameter.ToString()!) : Binding.DoNothing;
}
