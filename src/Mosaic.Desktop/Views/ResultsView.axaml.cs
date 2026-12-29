using Avalonia.Controls;
using Avalonia.Input;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Views;

public partial class ResultsView : UserControl
{
    public ResultsView()
    {
        InitializeComponent();
        GridScroll.SizeChanged += (_, e) => (DataContext as ResultsViewModel)?.SetGridWidth(e.NewSize.Width);
    }

    // The keys of the large view must arrive here, wherever the focus was. Listening only while shown,
    // so a view that was replaced by another place is let go.
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResultsViewModel.IsViewing) && sender is ResultsViewModel { IsViewing: true }) Focus();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is ResultsViewModel viewModel) viewModel.PropertyChanged += OnViewModelChanged;
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is ResultsViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (DataContext is ResultsViewModel { IsViewing: true } viewModel)
        {
            switch (e.Key)
            {
                case Key.Escape: viewModel.CloseViewerCommand.Execute(null); e.Handled = true; break;
                case Key.Right or Key.Space: viewModel.StepCommand.Execute("next"); e.Handled = true; break;
                case Key.Left or Key.Back: viewModel.StepCommand.Execute("previous"); e.Handled = true; break;
            }
        }
        base.OnKeyDown(e);
    }
}
