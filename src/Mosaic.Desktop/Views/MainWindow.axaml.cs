using Avalonia.Controls;
using Avalonia.Input;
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

    /// <summary>The keys every screen has, when the screen itself has no use for them and no text is being typed.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not MainWindowViewModel viewModel) return;
        if (e.Key == Key.F1) viewModel.Look.ShowTips = !viewModel.Look.ShowTips;
        else if (e.Source is TextBox) return;
        else if (e.Key == Key.L) viewModel.Look.Lighten = !viewModel.Look.Lighten;
        else if (e.Key == Key.C) viewModel.Look.CloseUp = !viewModel.Look.CloseUp;
        else return;
        e.Handled = true;
    }
}
