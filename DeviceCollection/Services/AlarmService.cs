using DeviceCollection.Models;

namespace DeviceCollection.Services;

/// <summary>
/// 告警服务：根据参数阈值检测超限并记录告警。
/// 通过事件通知 UI 层刷新告警列表。
/// </summary>
public sealed class AlarmService
{
    private readonly object _lock = new();
    private readonly List<AlarmRecord> _alarms = [];
    private readonly Dictionary<string, DateTime> _lastAlarmTime = new();

    /// <summary>同一设备+参数在冷却期内不重复告警（秒）</summary>
    public int CooldownSeconds { get; set; } = 30;

    public event Action<AlarmRecord>? AlarmRaised;

    public IReadOnlyList<AlarmRecord> GetAlarms()
    {
        lock (_lock)
        {
            return _alarms.ToList();
        }
    }

    /// <summary>
    /// 检查数据点是否触发告警阈值。
    /// </summary>
    public void Evaluate(DeviceDataPoint point, ParameterConfig parameter)
    {
        AlarmRecord? alarm = null;

        if (parameter.AlarmHigh.HasValue && point.Value > parameter.AlarmHigh.Value)
        {
            alarm = CreateAlarm(point, parameter.AlarmHigh.Value, isHigh: true, AlarmSeverity.Warning);
        }
        else if (parameter.AlarmLow.HasValue && point.Value < parameter.AlarmLow.Value)
        {
            alarm = CreateAlarm(point, parameter.AlarmLow.Value, isHigh: false, AlarmSeverity.Critical);
        }

        if (alarm is null) return;

        string key = $"{point.DeviceId}:{point.ParameterName}";
        lock (_lock)
        {
            if (_lastAlarmTime.TryGetValue(key, out var last) &&
                (DateTime.Now - last).TotalSeconds < CooldownSeconds)
            {
                return;
            }

            _lastAlarmTime[key] = DateTime.Now;
            _alarms.Insert(0, alarm);

            // 保留最近 500 条
            if (_alarms.Count > 500)
                _alarms.RemoveRange(500, _alarms.Count - 500);
        }

        AlarmRaised?.Invoke(alarm);
    }

    private static AlarmRecord CreateAlarm(DeviceDataPoint point, double threshold, bool isHigh, AlarmSeverity severity)
    {
        string direction = isHigh ? "超过高限" : "低于低限";
        return new AlarmRecord
        {
            DeviceId = point.DeviceId,
            DeviceName = point.DeviceName,
            ParameterName = point.ParameterName,
            Value = point.Value,
            Threshold = threshold,
            IsHighAlarm = isHigh,
            Severity = severity,
            Message = $"[{point.DeviceName}] {point.ParameterName}={point.Value:F2} {direction} {threshold:F2}"
        };
    }

    public void Acknowledge(Guid alarmId)
    {
        lock (_lock)
        {
            var alarm = _alarms.FirstOrDefault(a => a.Id == alarmId);
            if (alarm is not null)
                alarm.IsAcknowledged = true;
        }
    }

    public void ClearAll()
    {
        lock (_lock)
        {
            _alarms.Clear();
            _lastAlarmTime.Clear();
        }
    }
}
