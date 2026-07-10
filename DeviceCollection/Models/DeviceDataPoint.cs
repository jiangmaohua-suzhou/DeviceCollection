namespace DeviceCollection.Models;

/// <summary>
/// 单次采集产生的数据点，是 Channel 中流转的核心消息体。
/// 一条记录对应一个设备的一个参数在某个时刻的读数。
/// </summary>
public sealed class DeviceDataPoint
{
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public string ParameterName { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public double Value { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public ProtocolType Protocol { get; init; }
}

/// <summary>
/// 设备运行时状态快照，供 UI 绑定显示。
/// </summary>
public sealed class DeviceRuntimeStatus
{
    public string DeviceId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public ProtocolType Protocol { get; init; }
    public DeviceConnectionState State { get; set; } = DeviceConnectionState.Disconnected;
    public DateTime? LastHeartbeat { get; set; }
    public string? LastError { get; set; }
    public int ReconnectCount { get; set; }

    /// <summary>各参数最新值，Key 为参数名</summary>
    public Dictionary<string, double> LatestValues { get; } = new();
}

/// <summary>
/// 告警记录，当参数超出阈值时由 AlarmService 生成。
/// </summary>
public sealed class AlarmRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public string ParameterName { get; init; } = string.Empty;
    public double Value { get; init; }
    public double Threshold { get; init; }
    public bool IsHighAlarm { get; init; }
    public AlarmSeverity Severity { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool IsAcknowledged { get; set; }
}
