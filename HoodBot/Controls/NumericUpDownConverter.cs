namespace RobinHood70.HoodBot.Controls;

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Windows.Data;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated via XAML")]
internal sealed class NumericUpDownConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (double)value / 1.5;

	public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => null;
}