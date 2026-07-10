using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeviceCollection.Models;
using DeviceCollection.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace DeviceCollection.ViewModels;

/// <summary>
/// 主窗口 ViewModel：协调采集服务、曲线图、告警与导出功能。
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MaxChartPoints = 120;

    private readonly AppSettings _settings;
    private readonly DeviceCollectionService _collectionService;
    private readonly InfluxDbService _influxDb;
    private readonly AlarmService _alarmService;
    private readonly ExcelExportService _excelExport;
    private readonly Dispatcher _dispatcher;

    private readonly Dictionary<string, DeviceItemViewModel> _deviceVmMap = new();
    private readonly Dictionary<string, ObservableCollection<DateTimePoint>> _seriesData = new();

    [ObservableProperty] private bool _isCollecting;
    [ObservableProperty] private string _statusMessage = "就绪";
    [ObservableProperty] private DeviceItemViewModel? _selectedDevice;
    [ObservableProperty] private string _selectedParameter = string.Empty;
    [ObservableProperty] private DateTime _historyStart = DateTime.Today;
    [ObservableProperty] private DateTime _historyEnd = DateTime.Now;

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = [];
    public ObservableCollection<AlarmItemViewModel> Alarms { get; } = [];
    public ObservableCollection<string> ParameterOptions { get; } = [];

    /// <summary>LiveCharts 曲线序列集合</summary>
    public ObservableCollection<ISeries> ChartSeries { get; } = [];

    public ObservableCollection<Axis> XAxes { get; } =
    [
        new Axis
        {
            Labeler = value => new DateTime((long)value).ToString("HH:mm:ss"),
            LabelsRotation = 15
        }
    ];

    public ObservableCollection<Axis> YAxes { get; } =
    [
        new Axis
        {
            Name = "数值"
        }
    ];

    public MainViewModel(
        AppSettings settings,
        DeviceCollectionService collectionService,
        InfluxDbService influxDb,
        AlarmService alarmService,
        ExcelExportService excelExport)
    {
        _settings = settings;
        _collectionService = collectionService;
        _influxDb = influxDb;
        _alarmService = alarmService;
        _excelExport = excelExport;
        _dispatcher = Application.Current.Dispatcher;

        InitializeDevices();
        InitializeChart();

        _collectionService.DataReceived += OnDataReceived;
        _collectionService.DeviceStatusChanged += OnDeviceStatusChanged;
        _alarmService.AlarmRaised += OnAlarmRaised;
    }

    private void InitializeDevices()
    {
        foreach (var device in _settings.Devices.Where(d => d.Enabled))
        {
            var vm = new DeviceItemViewModel
            {
                DeviceId = device.DeviceId,
                Name = device.Name,
                Protocol = device.Protocol,
                State = DeviceConnectionState.Disconnected
            };
            Devices.Add(vm);
            _deviceVmMap[device.DeviceId] = vm;

            foreach (var param in device.Parameters)
            {
                string key = $"{device.DeviceId}:{param.Name}";
                _seriesData[key] = new ObservableCollection<DateTimePoint>();

                ChartSeries.Add(new LineSeries<DateTimePoint>
                {
                    Name = $"{device.Name}-{param.Name}",
                    Values = _seriesData[key],
                    GeometrySize = 0,
                    LineSmoothness = 0.3,
                    Stroke = new SolidColorPaint(GetSeriesColor(ChartSeries.Count)) { StrokeThickness = 2 },
                    Fill = null
                });
            }
        }

        if (Devices.Count > 0)
        {
            SelectedDevice = Devices[0];
            RefreshParameterOptions();
        }
    }

    private void InitializeChart()
    {
        // 图表轴在属性中已初始化
    }

    partial void OnSelectedDeviceChanged(DeviceItemViewModel? value) => RefreshParameterOptions();

    private void RefreshParameterOptions()
    {
        ParameterOptions.Clear();
        if (SelectedDevice is null) return;

        var device = _settings.Devices.FirstOrDefault(d => d.DeviceId == SelectedDevice.DeviceId);
        if (device is null) return;

        foreach (var p in device.Parameters)
            ParameterOptions.Add(p.Name);

        if (ParameterOptions.Count > 0)
            SelectedParameter = ParameterOptions[0];
    }

    [RelayCommand]
    private async Task StartCollectionAsync()
    {
        if (IsCollecting) return;

        await _influxDb.InitializeAsync();
        _collectionService.Start();
        IsCollecting = true;
        StatusMessage = "采集中...";
    }

    [RelayCommand]
    private async Task StopCollectionAsync()
    {
        if (!IsCollecting) return;

        await _collectionService.StopAsync();
        IsCollecting = false;
        StatusMessage = "已停止采集";
    }

    [RelayCommand]
    private void AcknowledgeAlarm(AlarmItemViewModel? alarm)
    {
        if (alarm is null) return;
        _alarmService.Acknowledge(alarm.Id);
        alarm.IsAcknowledged = true;
    }

    [RelayCommand]
    private void ClearAlarms()
    {
        _alarmService.ClearAll();
        Alarms.Clear();
    }

    /// <summary>从 InfluxDB 查询历史数据并刷新曲线</summary>
    [RelayCommand]
    private async Task LoadHistoryAsync()
    {
        string? deviceId = SelectedDevice?.DeviceId;
        string? param = string.IsNullOrEmpty(SelectedParameter) ? null : SelectedParameter;

        StatusMessage = "正在查询历史数据...";
        var history = await _influxDb.QueryHistoryAsync(deviceId, param, HistoryStart, HistoryEnd);

        _dispatcher.Invoke(() =>
        {
            // 清空现有曲线数据
            foreach (var series in _seriesData.Values)
                series.Clear();

            foreach (var point in history)
            {
                string key = $"{point.DeviceId}:{point.ParameterName}";
                if (_seriesData.TryGetValue(key, out var collection))
                {
                    collection.Add(new DateTimePoint(point.Timestamp.ToLocalTime(), point.Value));

                    // 限制点数
                    while (collection.Count > MaxChartPoints * 5)
                        collection.RemoveAt(0);
                }
            }

            StatusMessage = $"已加载 {history.Count} 条历史数据";
        });
    }

    /// <summary>导出历史数据到 Excel</summary>
    [RelayCommand]
    private async Task ExportExcelAsync()
    {
        string? deviceId = SelectedDevice?.DeviceId;
        string? param = string.IsNullOrEmpty(SelectedParameter) ? null : SelectedParameter;

        var history = await _influxDb.QueryHistoryAsync(deviceId, param, HistoryStart, HistoryEnd);

        if (history.Count == 0)
        {
            // 若 InfluxDB 无数据，导出内存中曲线缓存
            history = _seriesData
                .SelectMany(kv =>
                {
                    var parts = kv.Key.Split(':', 2);
                    var device = _settings.Devices.FirstOrDefault(d => d.DeviceId == parts[0]);
                    var paramName = parts.Length > 1 ? parts[1] : "";
                    var unit = device?.Parameters.FirstOrDefault(p => p.Name == paramName)?.Unit ?? "";

                    return kv.Value.Select(dp => new DeviceDataPoint
                    {
                        DeviceId = parts[0],
                        DeviceName = device?.Name ?? parts[0],
                        ParameterName = paramName,
                        Unit = unit,
                        Value = dp.Value ?? 0,
                        Timestamp = dp.DateTime
                    });
                })
                .OrderBy(p => p.Timestamp)
                .ToList();
        }

        if (history.Count == 0)
        {
            StatusMessage = "没有可导出的数据";
            return;
        }

        bool ok = _excelExport.ExportToExcel(history);
        StatusMessage = ok ? $"已导出 {history.Count} 条数据" : "导出已取消";
    }

    private void OnDataReceived(DeviceDataPoint point)
    {
        _dispatcher.BeginInvoke(() =>
        {
            string key = $"{point.DeviceId}:{point.ParameterName}";
            if (_seriesData.TryGetValue(key, out var collection))
            {
                collection.Add(new DateTimePoint(point.Timestamp.ToLocalTime(), point.Value));
                while (collection.Count > MaxChartPoints)
                    collection.RemoveAt(0);
            }
        });
    }

    private void OnDeviceStatusChanged(DeviceRuntimeStatus status)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (_deviceVmMap.TryGetValue(status.DeviceId, out var vm))
                vm.UpdateFrom(status);
        });
    }

    private void OnAlarmRaised(AlarmRecord record)
    {
        _dispatcher.BeginInvoke(() =>
        {
            Alarms.Insert(0, AlarmItemViewModel.From(record));
            while (Alarms.Count > 100)
                Alarms.RemoveAt(Alarms.Count - 1);

            StatusMessage = $"告警: {record.Message}";
        });
    }

    private static SKColor GetSeriesColor(int index)
    {
        SKColor[] palette =
        [
            SKColor.Parse("#1976D2"),
            SKColor.Parse("#388E3C"),
            SKColor.Parse("#F57C00"),
            SKColor.Parse("#7B1FA2"),
            SKColor.Parse("#C2185B"),
            SKColor.Parse("#0097A7")
        ];
        return palette[index % palette.Length];
    }

    public void Dispose()
    {
        _collectionService.DataReceived -= OnDataReceived;
        _collectionService.DeviceStatusChanged -= OnDeviceStatusChanged;
        _alarmService.AlarmRaised -= OnAlarmRaised;
    }
}
