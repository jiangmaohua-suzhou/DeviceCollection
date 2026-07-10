using System.Text.Json;
using DeviceCollection.Models;
using MQTTnet;
using MQTTnet.Client;

namespace DeviceCollection.Protocols;

/// <summary>
/// MQTT 协议实现，订阅配置中的 Topic 接收 JSON 格式遥测数据。
/// JSON 示例：{"FlowRate": 12.5, "Temperature": 25.3}
/// 模拟模式下不连接 Broker，直接生成随机流量值。
/// </summary>
public sealed class MqttProtocol : IDeviceProtocol
{
    private readonly Random _random = new();
    private IMqttClient? _client;
    private readonly Dictionary<string, double> _lastPayload = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _payloadLock = new(1, 1);

    public DeviceConfig Config { get; }
    public bool IsConnected => Config.Simulate || (_client?.IsConnected ?? false);

    public MqttProtocol(DeviceConfig config) => Config = config;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate)
        {
            await Task.Delay(100, cancellationToken);
            return;
        }

        var factory = new MqttFactory();
        _client = factory.CreateMqttClient();

        _client.ApplicationMessageReceivedAsync += e =>
        {
            var json = e.ApplicationMessage.ConvertPayloadToString();
            try
            {
                var dict = JsonSerializer.Deserialize<Dictionary<string, double>>(json);
                if (dict is not null)
                {
                    _payloadLock.Wait();
                    try
                    {
                        foreach (var kv in dict)
                            _lastPayload[kv.Key] = kv.Value;
                    }
                    finally
                    {
                        _payloadLock.Release();
                    }
                }
            }
            catch
            {
                // 忽略无法解析的消息
            }

            return Task.CompletedTask;
        };

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(Config.Host, Config.Port)
            .WithClientId($"DeviceCollection_{Config.DeviceId}")
            .Build();

        var result = await _client.ConnectAsync(options, cancellationToken);
        if (result.ResultCode != MqttClientConnectResultCode.Success)
            throw new InvalidOperationException($"MQTT 连接失败: {result.ResultCode}");

        if (!string.IsNullOrWhiteSpace(Config.Topic))
        {
            await _client.SubscribeAsync(new MqttTopicFilterBuilder()
                .WithTopic(Config.Topic)
                .Build(), cancellationToken);
        }
    }

    public async Task DisconnectAsync()
    {
        if (_client is not null)
        {
            if (_client.IsConnected)
                await _client.DisconnectAsync();
            _client.Dispose();
            _client = null;
        }
    }

    public Task<bool> HeartbeatAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate) return Task.FromResult(true);
        return Task.FromResult(_client?.IsConnected ?? false);
    }

    public async Task<Dictionary<string, double>> ReadParametersAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate)
        {
            var simulated = new Dictionary<string, double>();
            foreach (var p in Config.Parameters)
            {
                simulated[p.Name] = 10 + _random.NextDouble() * 80;
            }
            await Task.Delay(50, cancellationToken);
            return simulated;
        }

        await _payloadLock.WaitAsync(cancellationToken);
        try
        {
            var snapshot = new Dictionary<string, double>(_lastPayload, StringComparer.OrdinalIgnoreCase);

            // 若 MQTT 尚未收到消息，对配置的参数填 0
            foreach (var p in Config.Parameters)
            {
                if (!snapshot.ContainsKey(p.Name))
                    snapshot[p.Name] = 0;
            }

            return snapshot;
        }
        finally
        {
            _payloadLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _payloadLock.Dispose();
    }
}
