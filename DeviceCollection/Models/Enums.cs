namespace DeviceCollection.Models;

/// <summary>
/// 设备连接状态枚举。
/// 用于 UI 展示和采集调度逻辑判断。
/// </summary>
public enum DeviceConnectionState
{
    /// <summary>尚未开始连接</summary>
    Disconnected,

    /// <summary>正在尝试建立连接（含重连过程）</summary>
    Connecting,

    /// <summary>已连接，可正常读写</summary>
    Connected,

    /// <summary>连接异常或心跳超时</summary>
    Faulted
}

/// <summary>
/// 告警严重级别。
/// </summary>
public enum AlarmSeverity
{
    Info,
    Warning,
    Critical
}

/// <summary>
/// 支持的通信协议类型。
/// 通过工厂模式创建对应的 <see cref="Protocols.IDeviceProtocol"/> 实现。
/// </summary>
public enum ProtocolType
{
    ModbusTcp,
    TcpText,
    Mqtt
}
