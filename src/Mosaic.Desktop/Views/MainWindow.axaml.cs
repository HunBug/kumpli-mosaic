using Avalonia.Controls;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            if (DataContext is MainWindowViewModel viewModel) await viewModel.ConnectAsync();
        };
    }
}
