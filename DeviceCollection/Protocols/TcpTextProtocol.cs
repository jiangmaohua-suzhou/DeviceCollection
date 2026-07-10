using System.IO;
using System.Net.Sockets;
using System.Text;
using DeviceCollection.Models;

namespace DeviceCollection.Protocols;

/// <summary>
/// 基于 TCP 的纯文本协议实现。
/// 约定设备返回格式：每行 "参数名=数值"，例如 "Pressure=123.45"
/// 模拟模式下本地生成随机压力值。
/// </summary>
public sealed class TcpTextProtocol : IDeviceProtocol
{
    private readonly Random _random = new();
    private TcpClient? _client;
    private NetworkStream? _stream;

    public DeviceConfig Config { get; }
    public bool IsConnected => Config.Simulate || (_client?.Connected ?? false);

    public TcpTextProtocol(DeviceConfig config) => Config = config;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate)
        {
            await Task.Delay(100, cancellationToken);
            return;
        }

        _client = new TcpClient();
        await _client.ConnectAsync(Config.Host, Config.Port, cancellationToken);
        _stream = _client.GetStream();
    }

    public Task DisconnectAsync()
    {
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
        return Task.CompletedTask;
    }

    public async Task<bool> HeartbeatAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate) return true;
        if (_stream is null || !_client!.Connected) return false;

        try
        {
            var ping = Encoding.UTF8.GetBytes("PING\n");
            await _stream.WriteAsync(ping, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<Dictionary<string, double>> ReadParametersAsync(CancellationToken cancellationToken)
    {
        if (Config.Simulate)
        {
            var simulated = new Dictionary<string, double>();
            foreach (var p in Config.Parameters)
            {
                simulated[p.Name] = 100 + _random.NextDouble() * 50;
            }
            await Task.Delay(50, cancellationToken);
            return simulated;
        }

        if (_stream is null) throw new InvalidOperationException("未连接");

        var request = Encoding.UTF8.GetBytes("READ\n");
        await _stream.WriteAsync(request, cancellationToken);

        using var reader = new StreamReader(_stream, Encoding.UTF8, leaveOpen: true);
        var line = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(line))
            throw new IOException("设备返回空数据");

        return ParseLine(line);
    }

    /// <summary>解析 "Key=Value;Key2=Value2" 或单行 "Key=Value"</summary>
    private Dictionary<string, double> ParseLine(string line)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var pairs = line.Split(';', StringSplitOptions.RemoveEmptyEntries);

        foreach (var pair in pairs)
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && double.TryParse(parts[1].Trim(), out double value))
            {
                result[parts[0].Trim()] = value;
            }
        }

        return result;
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();
}
