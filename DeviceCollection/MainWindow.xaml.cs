using DeviceCollection.ViewModels;
using System.Windows;

namespace DeviceCollection;

/// <summary>
/// 主窗口：通过 DI 注入 ViewModel，避免在 XAML 中直接 new ViewModel。
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
