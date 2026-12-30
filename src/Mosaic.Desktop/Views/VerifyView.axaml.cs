using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Views;

public partial class VerifyView : UserControl
{
    private const double RowHeight = 136;

    public VerifyView()
    {
        InitializeComponent();
        GridScroll.SizeChanged += (_, e) => (DataContext as VerifyViewModel)?.SetGridWidth(e.NewSize.Width);
        // Ctrl+click on a box: that face, and its name can be typed at once.
        Photo.PickedWith += (_, keys) =>
        {
            if (!keys.HasFlag(KeyModifiers.Control) || DataContext is not VerifyViewModel viewModel) return;
            (viewModel.ChoosingAsked, viewModel.ChoosingPresent) = (false, false);
            NameBox.Focus();
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is VerifyViewModel viewModel) viewModel.PropertyChanged += OnViewModelChanged;
        Focus();   // this place is worked with the keys
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (DataContext is VerifyViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Keeps the current face in sight when the keys move it out of the shown rows.</summary>
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VerifyViewModel.CurrentRow) || sender is not VerifyViewModel viewModel) return;
        var top = viewModel.CurrentRow * RowHeight;
        if (top < GridScroll.Offset.Y) GridScroll.Offset = new Vector(0, top);
        else if (top + RowHeight > GridScroll.Offset.Y + GridScroll.Viewport.Height)
            GridScroll.Offset = new Vector(0, top + RowHeight - GridScroll.Viewport.Height);
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || DataContext is not VerifyViewModel viewModel) return;

        // While a name is typed, letters are letters: only Enter and Escape mean something else.
        if (e.Source is TextBox)
        {
            if (e.Key is Key.Down or Key.Up)
            {
                e.Handled = true;
                viewModel.PickNameCommand.Execute(e.Key == Key.Up ? "previous" : "next");
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (viewModel.ChoosingPresent) await viewModel.AddPresentCommand.ExecuteAsync(null);
                else if (viewModel.ChoosingAsked) await viewModel.AskCommand.ExecuteAsync(null);
                else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) await viewModel.NameGroupCommand.ExecuteAsync(null);
                else if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) await viewModel.NameNewCommand.ExecuteAsync(null);
                else await viewModel.NameCommand.ExecuteAsync(null);
                Focus();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                viewModel.NameText = "";
                (viewModel.ChoosingAsked, viewModel.ChoosingPresent) = (false, false);
                Focus();
            }
            return;
        }

        e.Handled = true;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // A number takes the name with that number; with Shift for the whole group.
        var digit = e.Key is >= Key.D1 and <= Key.D9 ? e.Key - Key.D0 : e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? e.Key - Key.NumPad0 : 0;
        if (digit > 0)
        {
            await viewModel.TakeCommand.ExecuteAsync((shift ? "g" : "") + digit.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        switch (e.Key)
        {
            case Key.Y when shift: await viewModel.AllTheRestCommand.ExecuteAsync(null); break;
            case Key.Y or Key.Enter: await viewModel.ConfirmCommand.ExecuteAsync(null); break;
            case Key.F: await viewModel.NotFaceCommand.ExecuteAsync(null); break;
            case Key.A:
                (viewModel.ChoosingAsked, viewModel.ChoosingPresent) = (false, true);
                NameBox.Focus();
                break;
            case Key.Q:
                (viewModel.ChoosingAsked, viewModel.ChoosingPresent) = (true, false);
                NameBox.Focus();
                break;
            case Key.Escape when viewModel.IsAsking: viewModel.StopAskingCommand.Execute(null); break;
            // With Shift an answer is for the rest of the photo: every guess of it that is in the list.
            case Key.N or Key.Delete when shift: await viewModel.RejectRestCommand.ExecuteAsync(null); break;
            case Key.I when shift: await viewModel.IgnoreRestCommand.ExecuteAsync(null); break;
            case Key.N or Key.Delete: await viewModel.RejectCommand.ExecuteAsync(null); break;
            case Key.I: await viewModel.IgnoreCommand.ExecuteAsync(null); break;
            case Key.O: viewModel.ShowOthers = !viewModel.ShowOthers; break;
            case Key.G: await viewModel.GroupCommand.ExecuteAsync(null); break;
            case Key.X: await viewModel.TakeOutCommand.ExecuteAsync(null); break;
            case Key.PageDown: viewModel.StepGroupCommand.Execute("next"); break;
            case Key.PageUp: viewModel.StepGroupCommand.Execute("previous"); break;
            case Key.U or Key.Z: await viewModel.UndoCommand.ExecuteAsync(null); break;
            case Key.Space or Key.Right: viewModel.MoveCommand.Execute("next"); break;
            case Key.Left or Key.Back: viewModel.MoveCommand.Execute("previous"); break;
            case Key.Down: viewModel.MoveCommand.Execute("down"); break;
            case Key.Up: viewModel.MoveCommand.Execute("up"); break;
            case Key.P or Key.F2:
                (viewModel.ChoosingAsked, viewModel.ChoosingPresent) = (false, false);
                NameBox.Focus();
                break;
            case Key.F5: await viewModel.RefreshCommand.ExecuteAsync(null); break;
            default: e.Handled = false; break;
        }
    }
}
