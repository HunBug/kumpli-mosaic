using Avalonia.Controls;
using Avalonia.Input;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Views;

public partial class CompareView : UserControl
{
    public CompareView()
    {
        InitializeComponent();
        GridScroll.SizeChanged += (_, e) => (DataContext as CompareViewModel)?.SetGridWidth(e.NewSize.Width);
    }

    // The keys of the large view must arrive here, wherever the focus was. Listening only while shown,
    // so a view that was replaced by another place is let go.
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CompareViewModel.IsViewing) && sender is CompareViewModel { IsViewing: true }) Focus();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is CompareViewModel viewModel) viewModel.PropertyChanged += OnViewModelChanged;
        Focus();   // so that J works without a click first
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is CompareViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.J && e.Source is not TextBox && DataContext is CompareViewModel judging)
        {
            judging.JudgeCommand.Execute(null);
            e.Handled = true;
        }
        else if (DataContext is CompareViewModel { IsViewing: true } viewModel)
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
