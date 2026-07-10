using System.Windows;
using DeviceCollection.Models;
using DeviceCollection.Services;
using DeviceCollection.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeviceCollection;

/// <summary>
/// 应用程序入口。
/// 使用 Microsoft.Extensions.DependencyInjection 构建轻量级 DI 容器，
/// 将配置、服务、ViewModel 注册后注入主窗口。
/// </summary>
public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 加载 appsettings.json
        AppSettings settings = ConfigurationLoader.Load();

        var services = new ServiceCollection();

        // 日志（输出到 Debug 窗口，可在 Visual Studio 中查看）
        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        // 单例：配置与各服务在应用生命周期内共享
        services.AddSingleton(settings);
        services.AddSingleton<AlarmService>();
        services.AddSingleton<InfluxDbService>();
        services.AddSingleton<DeviceCollectionService>();
        services.AddSingleton<ExcelExportService>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        _serviceProvider = services.BuildServiceProvider();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_serviceProvider is not null)
        {
            var collection = _serviceProvider.GetService<DeviceCollectionService>();
            if (collection is not null)
                await collection.DisposeAsync();

            var influx = _serviceProvider.GetService<InfluxDbService>();
            if (influx is not null)
                await influx.DisposeAsync();

            var vm = _serviceProvider.GetService<MainViewModel>();
            vm?.Dispose();

            await _serviceProvider.DisposeAsync();
        }

        base.OnExit(e);
    }
}
