using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Mosaic.Desktop.ViewModels;

namespace Mosaic.Desktop.Controls;

/// <summary>A line of the guide: words, with keys and strong words set apart.</summary>
public sealed class GuideText : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<GuidePart>?> PartsProperty =
        AvaloniaProperty.Register<GuideText, IReadOnlyList<GuidePart>?>(nameof(Parts));

    private static readonly IBrush KeyBack = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));

    public IReadOnlyList<GuidePart>? Parts { get => GetValue(PartsProperty); set => SetValue(PartsProperty, value); }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PartsProperty) return;
        Inlines ??= [];
        Inlines.Clear();
        foreach (var part in Parts ?? [])
            Inlines.Add(part.IsKey ? new Run(" " + part.Text + " ") { Background = KeyBack, FontWeight = FontWeight.SemiBold }
                : part.IsStrong ? new Run(part.Text) { FontWeight = FontWeight.Bold }
                : new Run(part.Text));
    }
}
