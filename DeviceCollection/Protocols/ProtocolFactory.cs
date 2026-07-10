using DeviceCollection.Models;

namespace DeviceCollection.Protocols;

/// <summary>
/// 协议工厂：根据 DeviceConfig.Protocol 创建对应的 IDeviceProtocol 实例。
/// 这是简单工厂模式，便于采集服务与具体协议解耦。
/// </summary>
public static class ProtocolFactory
{
    public static IDeviceProtocol Create(DeviceConfig config) => config.Protocol switch
    {
        ProtocolType.ModbusTcp => new ModbusTcpProtocol(config),
        ProtocolType.TcpText => new TcpTextProtocol(config),
        ProtocolType.Mqtt => new MqttProtocol(config),
        _ => throw new NotSupportedException($"不支持的协议: {config.Protocol}")
    };
}
