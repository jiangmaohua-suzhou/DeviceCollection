using DeviceCollection.Models;
using InfluxDB.Client;
using InfluxDB.Client.Api.Domain;
using InfluxDB.Client.Writes;
using Microsoft.Extensions.Logging;

namespace DeviceCollection.Services;

/// <summary>
/// InfluxDB 时序数据读写服务。
/// 数据模型：
///   measurement = device_metric
///   tags: device_id, device_name, parameter, protocol, unit
///   field: value
/// </summary>
public sealed class InfluxDbService : IAsyncDisposable
{
    private readonly InfluxDbSettings _settings;
    private readonly ILogger<InfluxDbService> _logger;
    private InfluxDBClient? _client;
    private WriteApiAsync? _writeApi;

    public InfluxDbService(AppSettings appSettings, ILogger<InfluxDbService> logger)
    {
        _settings = appSettings.InfluxDB;
        _logger = logger;
    }

    /// <summary>尝试连接 InfluxDB，失败时仅记录日志不阻断采集（数据可暂存内存或由 Channel 背压）</summary>
    public async Task InitializeAsync()
    {
        try
        {
            _client = new InfluxDBClient(_settings.Url, _settings.Token);
            _writeApi = _client.GetWriteApiAsync();

            // 健康检查
            var health = await _client.PingAsync();
            _logger.LogInformation("InfluxDB 连接成功: {Health}", health);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "InfluxDB 连接失败，写入将跳过。请检查 appsettings.json 中的 Token 与服务是否启动。");
            _client = null;
            _writeApi = null;
        }
    }

  /// <summary>将单条采集数据写入 InfluxDB</summary>
    public async Task WritePointAsync(DeviceDataPoint point)
    {
        if (_writeApi is null) return;

        try
        {
            var influxPoint = PointData
                .Measurement("device_metric")
                .Tag("device_id", point.DeviceId)
                .Tag("device_name", point.DeviceName)
                .Tag("parameter", point.ParameterName)
                .Tag("protocol", point.Protocol.ToString())
                .Tag("unit", point.Unit)
                .Field("value", point.Value)
                .Timestamp(point.Timestamp.ToUniversalTime(), WritePrecision.Ns);

            await _writeApi.WritePointAsync(influxPoint, _settings.Bucket, _settings.Org);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "写入 InfluxDB 失败: {Device}/{Param}", point.DeviceId, point.ParameterName);
        }
    }

    /// <summary>
    /// 查询历史数据，供曲线图与 Excel 导出使用。
    /// Flux 查询语法参考 InfluxDB 官方文档。
    /// </summary>
    public async Task<List<DeviceDataPoint>> QueryHistoryAsync(
        string? deviceId,
        string? parameterName,
        DateTime start,
        DateTime end)
    {
        if (_client is null) return [];

        try
        {
            var flux = $@"
from(bucket: ""{_settings.Bucket}"")
  |> range(start: {start.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}, stop: {end.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ})
  |> filter(fn: (r) => r._measurement == ""device_metric"")
  |> filter(fn: (r) => r._field == ""value"")";

            if (!string.IsNullOrEmpty(deviceId))
                flux += $@"
  |> filter(fn: (r) => r.device_id == ""{deviceId}"")";

            if (!string.IsNullOrEmpty(parameterName))
                flux += $@"
  |> filter(fn: (r) => r.parameter == ""{parameterName}"")";

            var queryApi = _client.GetQueryApi();
            var tables = await queryApi.QueryAsync(flux, _settings.Org);

            var results = new List<DeviceDataPoint>();
            foreach (var table in tables)
            {
                foreach (var record in table.Records)
                {
                    results.Add(new DeviceDataPoint
                    {
                        DeviceId = record.GetValueByKey("device_id")?.ToString() ?? "",
                        DeviceName = record.GetValueByKey("device_name")?.ToString() ?? "",
                        ParameterName = record.GetValueByKey("parameter")?.ToString() ?? "",
                        Unit = record.GetValueByKey("unit")?.ToString() ?? "",
                        Value = Convert.ToDouble(record.GetValue()),
                        Timestamp = record.GetTime()?.ToDateTimeUtc() ?? DateTime.UtcNow,
                        Protocol = Enum.TryParse<ProtocolType>(record.GetValueByKey("protocol")?.ToString(), out var pt)
                            ? pt : ProtocolType.ModbusTcp
                    });
                }
            }

            return results.OrderBy(p => p.Timestamp).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "查询 InfluxDB 历史数据失败");
            return [];
        }
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        _writeApi = null;
        return ValueTask.CompletedTask;
    }
}
