using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using DeviceCollection.Models;

namespace DeviceCollection.Converters;

/// <summary>布尔取反，用于按钮 IsEnabled 等场景。</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;
}

/// <summary>
/// 将 DeviceConnectionState 映射为中文显示文本。
/// </summary>
public sealed class ConnectionStateConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DeviceConnectionState.Connected => "已连接",
            DeviceConnectionState.Connecting => "连接中",
            DeviceConnectionState.Faulted => "故障",
            _ => "未连接"
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 连接状态对应的颜色（绿/黄/红/灰）。
/// </summary>
public sealed class ConnectionStateBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            DeviceConnectionState.Connected => new SolidColorBrush(Color.FromRgb(46, 125, 50)),
            DeviceConnectionState.Connecting => new SolidColorBrush(Color.FromRgb(245, 124, 0)),
            DeviceConnectionState.Faulted => new SolidColorBrush(Color.FromRgb(198, 40, 40)),
            _ => new SolidColorBrush(Color.FromRgb(117, 117, 117))
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 告警严重级别对应颜色。
/// </summary>
public sealed class AlarmSeverityBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value switch
        {
            AlarmSeverity.Critical => new SolidColorBrush(Color.FromRgb(183, 28, 28)),
            AlarmSeverity.Warning => new SolidColorBrush(Color.FromRgb(230, 81, 0)),
            _ => new SolidColorBrush(Color.FromRgb(25, 118, 210))
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
