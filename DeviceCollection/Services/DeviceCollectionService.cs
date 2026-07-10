using System.Threading.Channels;
using DeviceCollection.Models;
using DeviceCollection.Protocols;
using Microsoft.Extensions.Logging;

namespace DeviceCollection.Services;

/// <summary>
/// 多设备并发采集核心服务 —— 本项目的学习重点。
///
/// 架构说明：
/// ┌─────────────┐     ┌──────────────────┐     ┌─────────────┐
/// │ DeviceWorker│────▶│ Channel 有界队列  │────▶│ Consumer    │
/// │ (多个并行)   │     │ DeviceDataPoint  │     │ 写 InfluxDB │
/// └─────────────┘     └──────────────────┘     └─────────────┘
///        ▲
///        │ SemaphoreSlim 限制同时活跃的设备采集任务数
///
/// 每个 DeviceWorker 独立负责：
///   1. 连接 / 断线自动重连
///   2. 周期性心跳检测
///   3. 定时读取参数并写入 Channel
/// </summary>
public sealed class DeviceCollectionService : IAsyncDisposable
{
    private readonly AppSettings _settings;
    private readonly InfluxDbService _influxDb;
    private readonly AlarmService _alarmService;
    private readonly ILogger<DeviceCollectionService> _logger;

    /// <summary>
    /// 有界 Channel：生产者（设备读数）与消费者（持久化）解耦。
    /// FullMode.Wait 表示队列满时生产者异步等待，形成背压。
    /// </summary>
    private readonly Channel<DeviceDataPoint> _dataChannel;

    /// <summary>
    /// 信号量：限制最大并发设备采集数，防止线程/连接数爆炸。
    /// </summary>
    private readonly SemaphoreSlim _concurrencyLimiter;

    private readonly Dictionary<string, DeviceRuntimeStatus> _deviceStatuses = new();
    private readonly List<Task> _workerTasks = [];
    private CancellationTokenSource? _cts;
    private Task? _consumerTask;

    /// <summary>新数据到达时通知 UI 刷新曲线</summary>
    public event Action<DeviceDataPoint>? DataReceived;

    /// <summary>设备状态变化时通知 UI</summary>
    public event Action<DeviceRuntimeStatus>? DeviceStatusChanged;

    public IReadOnlyDictionary<string, DeviceRuntimeStatus> DeviceStatuses => _deviceStatuses;

    public bool IsRunning => _cts is not null && !_cts.IsCancellationRequested;

    public DeviceCollectionService(
        AppSettings settings,
        InfluxDbService influxDb,
        AlarmService alarmService,
        ILogger<DeviceCollectionService> logger)
    {
        _settings = settings;
        _influxDb = influxDb;
        _alarmService = alarmService;
        _logger = logger;

        _concurrencyLimiter = new SemaphoreSlim(
            _settings.Collection.MaxConcurrentDevices,
            _settings.Collection.MaxConcurrentDevices);

        _dataChannel = Channel.CreateBounded<DeviceDataPoint>(new BoundedChannelOptions(
            _settings.Collection.ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    /// <summary>启动所有已启用设备的采集任务与 Channel 消费者</summary>
    public void Start()
    {
        if (IsRunning) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        // 启动单一消费者：从 Channel 读数据 → 写 InfluxDB + 告警检测 + 通知 UI
        _consumerTask = Task.Run(() => ConsumeDataAsync(token), token);

        foreach (var device in _settings.Devices.Where(d => d.Enabled))
        {
            var status = new DeviceRuntimeStatus
            {
                DeviceId = device.DeviceId,
                Name = device.Name,
                Protocol = device.Protocol
            };
            _deviceStatuses[device.DeviceId] = status;

            // 每个设备一个长期运行的 Worker 任务
            var worker = Task.Run(() => DeviceWorkerAsync(device, status, token), token);
            _workerTasks.Add(worker);
        }

        _logger.LogInformation("采集服务已启动，设备数: {Count}", _workerTasks.Count);
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;

        _cts.Cancel();
        _dataChannel.Writer.TryComplete();

        try
        {
            await Task.WhenAll(_workerTasks.Append(_consumerTask ?? Task.CompletedTask));
        }
        catch (OperationCanceledException)
        {
            // 正常停止
        }

        _workerTasks.Clear();
        _cts.Dispose();
        _cts = null;

        _logger.LogInformation("采集服务已停止");
    }

    /// <summary>
    /// 单设备采集循环：连接 → 心跳 → 读数 → 断线重连。
    /// </summary>
    private async Task DeviceWorkerAsync(DeviceConfig config, DeviceRuntimeStatus status, CancellationToken token)
    {
        IDeviceProtocol? protocol = null;

        while (!token.IsCancellationRequested)
        {
            bool needReconnectDelay = false;

            // ① 获取并发许可（SemaphoreSlim 核心用法）
            await _concurrencyLimiter.WaitAsync(token);

            try
            {
                protocol ??= ProtocolFactory.Create(config);

                if (!protocol.IsConnected)
                {
                    UpdateStatus(status, DeviceConnectionState.Connecting);
                    _logger.LogInformation("正在连接设备 {Device} ({Protocol})...", config.Name, config.Protocol);

                    try
                    {
                        await protocol.ConnectAsync(token);
                        UpdateStatus(status, DeviceConnectionState.Connected);
                        status.ReconnectCount = 0;
                        status.LastError = null;
                    }
                    catch (Exception ex)
                    {
                        status.ReconnectCount++;
                        status.LastError = ex.Message;
                        UpdateStatus(status, DeviceConnectionState.Faulted);
                        _logger.LogWarning(ex, "设备 {Device} 连接失败，{Sec}s 后重连",
                            config.Name, _settings.Collection.ReconnectIntervalSeconds);

                        await protocol.DisconnectAsync();
                        needReconnectDelay = true;
                    }
                }

                if (!needReconnectDelay)
                {
                    // ② 心跳检测
                    var heartbeatOk = await protocol.HeartbeatAsync(token);
                    status.LastHeartbeat = DateTime.Now;

                    if (!heartbeatOk)
                    {
                        _logger.LogWarning("设备 {Device} 心跳失败，准备重连", config.Name);
                        UpdateStatus(status, DeviceConnectionState.Faulted);
                        await protocol.DisconnectAsync();
                        needReconnectDelay = true;
                    }
                }

                if (!needReconnectDelay)
                {
                    // ③ 读取参数并写入 Channel
                    var values = await protocol.ReadParametersAsync(token);

                    foreach (var param in config.Parameters)
                    {
                        if (!values.TryGetValue(param.Name, out double value))
                            continue;

                        status.LatestValues[param.Name] = value;
                        NotifyStatusChanged(status);

                        var dataPoint = new DeviceDataPoint
                        {
                            DeviceId = config.DeviceId,
                            DeviceName = config.Name,
                            ParameterName = param.Name,
                            Unit = param.Unit,
                            Value = value,
                            Timestamp = DateTime.UtcNow,
                            Protocol = config.Protocol
                        };

                        // 写入 Channel（队列满时会异步等待）
                        await _dataChannel.Writer.WriteAsync(dataPoint, token);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                status.LastError = ex.Message;
                UpdateStatus(status, DeviceConnectionState.Faulted);
                _logger.LogError(ex, "设备 {Device} 采集异常", config.Name);

                if (protocol is not null)
                    await protocol.DisconnectAsync();

                needReconnectDelay = true;
            }
            finally
            {
                // ⑤ 释放并发许可 —— 连接/读数阶段结束即释放，等待间隔不占用槽位
                _concurrencyLimiter.Release();
            }

            if (needReconnectDelay)
            {
                await DelayReconnectAsync(token);
                continue;
            }

            // ④ 采集间隔
            await Task.Delay(_settings.Collection.ReadIntervalMilliseconds, token);
        }

        if (protocol is not null)
            await protocol.DisposeAsync();
    }

    /// <summary>
    /// Channel 消费者：单线程顺序处理，保证写入顺序与背压控制。
    /// </summary>
    private async Task ConsumeDataAsync(CancellationToken token)
    {
        await foreach (var point in _dataChannel.Reader.ReadAllAsync(token))
        {
            // 持久化到时序库
            await _influxDb.WritePointAsync(point);

            // 告警阈值检测
            var device = _settings.Devices.FirstOrDefault(d => d.DeviceId == point.DeviceId);
            var param = device?.Parameters.FirstOrDefault(p => p.Name == point.ParameterName);
            if (param is not null)
                _alarmService.Evaluate(point, param);

            // 通知 UI 更新实时曲线
            DataReceived?.Invoke(point);
        }
    }

    private async Task DelayReconnectAsync(CancellationToken token)
    {
        UpdateStatusForAllConnecting();
        await Task.Delay(TimeSpan.FromSeconds(_settings.Collection.ReconnectIntervalSeconds), token);
    }

    private void UpdateStatus(DeviceRuntimeStatus status, DeviceConnectionState state)
    {
        status.State = state;
        NotifyStatusChanged(status);
    }

    private void NotifyStatusChanged(DeviceRuntimeStatus status) =>
        DeviceStatusChanged?.Invoke(status);

    private void UpdateStatusForAllConnecting()
    {
        // 重连等待期间保持 Faulted 状态即可
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _concurrencyLimiter.Dispose();
    }
}
