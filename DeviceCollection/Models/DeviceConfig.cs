namespace DeviceCollection.Models;

/// <summary>
/// 单个采集参数的配置（寄存器地址、告警阈值等）。
/// 对应 appsettings.json 中 Devices[].Parameters 节点。
/// </summary>
public sealed class ParameterConfig
{
    /// <summary>参数名称，如 Temperature、Pressure</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>寄存器/数据索引地址（协议相关）</summary>
    public int Address { get; set; }

    /// <summary>显示单位</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>高限告警阈值，null 表示不启用</summary>
    public double? AlarmHigh { get; set; }

    /// <summary>低限告警阈值，null 表示不启用</summary>
    public double? AlarmLow { get; set; }
}

/// <summary>
/// 设备完整配置，从 appsettings.json 反序列化。
/// </summary>
public sealed class DeviceConfig
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public ProtocolType Protocol { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; }
    public byte SlaveId { get; set; } = 1;

    /// <summary>MQTT 订阅主题（仅 Mqtt 协议使用）</summary>
    public string Topic { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 模拟模式：无真实硬件时生成随机数据，便于本地学习调试。
    /// </summary>
    public bool Simulate { get; set; }

    public List<ParameterConfig> Parameters { get; set; } = [];
}

/// <summary>
/// 全局采集与 InfluxDB 配置根对象。
/// </summary>
public sealed class AppSettings
{
    public CollectionSettings Collection { get; set; } = new();
    public InfluxDbSettings InfluxDB { get; set; } = new();
    public List<DeviceConfig> Devices { get; set; } = [];
}

/// <summary>
/// 采集引擎运行参数：并发度、Channel 容量、重连与心跳间隔等。
/// </summary>
public sealed class CollectionSettings
{
    /// <summary>
    /// SemaphoreSlim 允许的最大并发设备数。
    /// 防止同时连接过多设备导致资源耗尽。
    /// </summary>
    public int MaxConcurrentDevices { get; set; } = 8;

    /// <summary>
    /// System.Threading.Channels 有界队列容量。
    /// 生产者（设备读数）与消费者（写 InfluxDB）解耦。
    /// </summary>
    public int ChannelCapacity { get; set; } = 1000;

    public int ReconnectIntervalSeconds { get; set; } = 5;
    public int HeartbeatIntervalSeconds { get; set; } = 10;
    public int HeartbeatTimeoutSeconds { get; set; } = 30;
    public int ReadIntervalMilliseconds { get; set; } = 1000;
}

public sealed class InfluxDbSettings
{
    public string Url { get; set; } = "http://localhost:8086";
    public string Token { get; set; } = string.Empty;
    public string Org { get; set; } = string.Empty;
    public string Bucket { get; set; } = "device_metrics";
}
