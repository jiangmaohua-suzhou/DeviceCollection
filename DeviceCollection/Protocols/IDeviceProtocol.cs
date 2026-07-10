using DeviceCollection.Models;

namespace DeviceCollection.Protocols;

/// <summary>
/// 多协议设备通信的统一抽象接口。
/// 每种协议（Modbus TCP、TCP 文本、MQTT）实现此接口，便于采集服务统一调度。
/// </summary>
public interface IDeviceProtocol : IAsyncDisposable
{
  /// <summary>关联的设备配置</summary>
  DeviceConfig Config { get; }

  /// <summary>当前是否已建立有效连接</summary>
  bool IsConnected { get; }

  /// <summary>
  /// 建立连接。失败时抛出异常，由上层采集循环捕获并触发重连。
  /// </summary>
  Task ConnectAsync(CancellationToken cancellationToken);

  /// <summary>
  /// 断开连接并释放底层资源（Socket、MQTT 客户端等）。
  /// </summary>
  Task DisconnectAsync();

  /// <summary>
  /// 心跳检测：验证链路是否仍然存活。
  /// 超时或失败时上层将标记 Faulted 并进入重连流程。
  /// </summary>
  Task<bool> HeartbeatAsync(CancellationToken cancellationToken);

  /// <summary>
  /// 读取设备所有配置参数的最新值。
  /// 返回 Key=参数名, Value=数值。
  /// </summary>
  Task<Dictionary<string, double>> ReadParametersAsync(CancellationToken cancellationToken);
}
