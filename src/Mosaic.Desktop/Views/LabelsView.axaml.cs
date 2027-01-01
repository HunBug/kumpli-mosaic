using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Views;

public partial class LabelsView : UserControl
{
    private const double RowHeight = 168;

    public LabelsView()
    {
        InitializeComponent();
        GridScroll.SizeChanged += (_, e) => (DataContext as LabelsViewModel)?.SetGridWidth(e.NewSize.Width);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is LabelsViewModel viewModel) viewModel.PropertyChanged += OnViewModelChanged;
        Focus();   // this place is worked with the keys
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is LabelsViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Keeps the current photo in sight when the keys move it out of the shown rows.</summary>
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(LabelsViewModel.CurrentRow) or nameof(LabelsViewModel.Current)) || sender is not LabelsViewModel viewModel) return;
        var top = viewModel.CurrentRow * RowHeight;
        if (top < GridScroll.Offset.Y) GridScroll.Offset = new Vector(0, top);
        else if (top + RowHeight > GridScroll.Offset.Y + GridScroll.Viewport.Height)
            GridScroll.Offset = new Vector(0, top + RowHeight - GridScroll.Viewport.Height);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (DataContext is LabelsViewModel viewModel && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            var shift = e.KeyModifiers == KeyModifiers.Shift;
            e.Handled = true;
            switch (e.Key)
            {
                case Key.Tab: viewModel.NextBoxCommand.Execute(shift ? "previous" : "next"); break;
                case Key.D0 or Key.NumPad0 when !shift: viewModel.LevelCommand.Execute("none"); break;
                case Key.D1 or Key.NumPad1 when !shift: viewModel.LevelCommand.Execute("mild"); break;
                case Key.D2 or Key.NumPad2 when !shift: viewModel.LevelCommand.Execute("nude"); break;
                case Key.D3 or Key.NumPad3 when !shift: viewModel.LevelCommand.Execute("explicit"); break;
                case Key.Space or Key.Right when !shift: viewModel.StepCommand.Execute("next"); break;
                case Key.Left or Key.Back when !shift: viewModel.StepCommand.Execute("previous"); break;
                case Key.U when !shift: viewModel.UndoCommand.Execute(null); break;
                case Key.Y when !shift: viewModel.BoxCommand.Execute("yes"); break;
                case Key.N when !shift: viewModel.BoxCommand.Execute("no"); break;
                case Key.I when !shift: viewModel.BoxCommand.Execute("ignore"); break;
                case Key.R when !shift: viewModel.RelabelCommand.Execute(null); break;
                case Key.B when !shift: viewModel.ShowBoxes = !viewModel.ShowBoxes; break;
                case Key.F5 when !shift: viewModel.RefreshCommand.Execute(null); break;
                case Key.T when !shift: viewModel.TrainCommand.Execute(null); break;
                default: e.Handled = false; break;
            }
        }
        base.OnKeyDown(e);
    }
}
