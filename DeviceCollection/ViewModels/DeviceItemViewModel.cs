using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DeviceCollection.Models;

namespace DeviceCollection.ViewModels;

/// <summary>
/// 设备列表行 ViewModel，绑定设备状态与最新读数。
/// </summary>
public sealed partial class DeviceItemViewModel : ObservableObject
{
  [ObservableProperty] private string _deviceId = string.Empty;
  [ObservableProperty] private string _name = string.Empty;
  [ObservableProperty] private ProtocolType _protocol;
  [ObservableProperty] private DeviceConnectionState _state;
  [ObservableProperty] private string _latestValuesText = "-";
  [ObservableProperty] private string? _lastError;
  [ObservableProperty] private int _reconnectCount;

  public void UpdateFrom(DeviceRuntimeStatus status)
  {
    DeviceId = status.DeviceId;
    Name = status.Name;
    Protocol = status.Protocol;
    State = status.State;
    LastError = status.LastError;
    ReconnectCount = status.ReconnectCount;

    if (status.LatestValues.Count > 0)
    {
      LatestValuesText = string.Join(" | ",
        status.LatestValues.Select(kv => $"{kv.Key}={kv.Value:F2}"));
    }
  }
}

/// <summary>
/// 告警列表行 ViewModel。
/// </summary>
public sealed partial class AlarmItemViewModel : ObservableObject
{
  public Guid Id { get; init; }
  [ObservableProperty] private DateTime _timestamp;
  [ObservableProperty] private string _deviceName = string.Empty;
  [ObservableProperty] private string _parameterName = string.Empty;
  [ObservableProperty] private double _value;
  [ObservableProperty] private string _message = string.Empty;
  [ObservableProperty] private AlarmSeverity _severity;
  [ObservableProperty] private bool _isAcknowledged;

  public static AlarmItemViewModel From(AlarmRecord record) => new()
  {
    Id = record.Id,
    Timestamp = record.Timestamp,
    DeviceName = record.DeviceName,
    ParameterName = record.ParameterName,
    Value = record.Value,
    Message = record.Message,
    Severity = record.Severity,
    IsAcknowledged = record.IsAcknowledged
  };
}
