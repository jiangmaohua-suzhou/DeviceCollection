using System.IO;
using System.Net.Sockets;
using DeviceCollection.Models;

namespace DeviceCollection.Protocols;

/// <summary>
/// Modbus TCP 协议实现。
/// 学习要点：
/// - 真实模式：通过 TcpClient 连接 502 端口，发送 Modbus 读保持寄存器请求（功能码 0x03）
/// - 模拟模式：不连接真实设备，用随机数模拟温湿度变化
/// </summary>
public sealed class ModbusTcpProtocol : IDeviceProtocol
{
    private readonly Random _random = new();
    private TcpClient? _client;
    private NetworkStream? _stream;

    public DeviceConfig Config { get; }
    public bool IsConnected => Config.Simulate || (_client?.Connected ?? false);

    public ModbusTcpProtocol(DeviceConfig config) => Config = config;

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
            // 读取一个寄存器作为心跳探测
            await ReadHoldingRegistersAsync((ushort)0, (ushort)1, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<Dictionary<string, double>> ReadParametersAsync(CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, double>();

        if (Config.Simulate)
        {
            foreach (var p in Config.Parameters)
            {
                // 模拟数据：温度 20~30，湿度 40~70
                result[p.Name] = p.Name.Contains("Temp", StringComparison.OrdinalIgnoreCase)
                    ? 20 + _random.NextDouble() * 10
                    : 40 + _random.NextDouble() * 30;
            }
            await Task.Delay(50, cancellationToken);
            return result;
        }

        if (Config.Parameters.Count == 0) return result;

        int minAddr = Config.Parameters.Min(p => p.Address);
        int maxAddr = Config.Parameters.Max(p => p.Address);
        int count = maxAddr - minAddr + 1;

        var registers = await ReadHoldingRegistersAsync((ushort)minAddr, (ushort)count, cancellationToken);

        foreach (var p in Config.Parameters)
        {
            int index = p.Address - minAddr;
            // Modbus 寄存器为 16 位无符号，此处简化为直接转 double
            result[p.Name] = registers[index];
        }

        return result;
    }

    /// <summary>
    /// 发送 Modbus TCP 读保持寄存器请求（功能码 0x03）。
    /// 报文结构：MBAP 头(7字节) + PDU(功能码+起始地址+数量)。
    /// </summary>
    private async Task<ushort[]> ReadHoldingRegistersAsync(ushort startAddress, ushort quantity, CancellationToken ct)
    {
        if (_stream is null) throw new InvalidOperationException("未连接");

        byte slaveId = Config.SlaveId;
        ushort transactionId = 1;

        // MBAP Header
        var request = new byte[12];
        request[0] = (byte)(transactionId >> 8);
        request[1] = (byte)(transactionId & 0xFF);
        request[2] = 0; // Protocol ID
        request[3] = 0;
        request[4] = 0; // Length high
        request[5] = 6; // Length low (unit id + pdu)
        request[6] = slaveId;
        request[7] = 0x03; // Function: Read Holding Registers
        request[8] = (byte)(startAddress >> 8);
        request[9] = (byte)(startAddress & 0xFF);
        request[10] = (byte)(quantity >> 8);
        request[11] = (byte)(quantity & 0xFF);

        await _stream.WriteAsync(request, ct);

        var header = new byte[9];
        await ReadExactAsync(_stream, header, ct);

        int byteCount = header[8];
        var data = new byte[byteCount];
        await ReadExactAsync(_stream, data, ct);

        var registers = new ushort[quantity];
        for (int i = 0; i < quantity; i++)
        {
            registers[i] = (ushort)((data[i * 2] << 8) | data[i * 2 + 1]);
        }

        return registers;
    }

    private static async Task ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) throw new IOException("连接已关闭");
            offset += read;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
    }
}
