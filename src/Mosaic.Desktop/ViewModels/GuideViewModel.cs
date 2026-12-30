using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Mosaic.Desktop.ViewModels;

/// <summary>A piece of a line: plain words, a key or a button to press, or words that stand out.</summary>
public sealed record GuidePart(string Text, bool IsKey = false, bool IsStrong = false);

/// <summary>One line of a task: a numbered step, a note, or plain words.</summary>
public sealed record GuideLine(string? Number, bool IsNote, IReadOnlyList<GuidePart> Parts)
{
    public string Marker => Number is not null ? Number + "." : IsNote ? "•" : "";
    public bool IsStep => Number is not null;
}

public sealed record GuideTopic(string Title, IReadOnlyList<GuideLine> Lines);

/// <summary>
/// The Guide place: how to do things, one task at a time. The words come from docs/guide.md, which is
/// built into the app, so the guide in the app and the one in the repository are the same file.
/// </summary>
public sealed partial class GuideViewModel : ViewModelBase
{
    public GuideViewModel()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("guide.md");
        Topics = stream is null ? [] : Parse(new StreamReader(stream).ReadToEnd());
        SelectedTopic = Topics.FirstOrDefault();
    }

    public IReadOnlyList<GuideTopic> Topics { get; }

    [ObservableProperty]
    public partial GuideTopic? SelectedTopic { get; set; }

    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("Click a task", "its steps are shown on the right"),
        new("↑ ↓", "the task before / after"),
        new("docs/guide.md", "the same text as a file; change it there"),
    ];

    /// <summary>Each "## " heading starts a task. "1. " is a step, "- " a note, anything else plain words.</summary>
    public static IReadOnlyList<GuideTopic> Parse(string text)
    {
        var topics = new List<GuideTopic>();
        string? title = null;
        var lines = new List<GuideLine>();
        void Close()
        {
            if (title is not null) topics.Add(new GuideTopic(title, [.. lines]));
            lines = [];
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Close();
                title = line[3..].Trim();
            }
            else if (title is null || line.Length == 0) continue;
            else if (line.IndexOf(". ", StringComparison.Ordinal) is > 0 and < 3 and var dot && line[..dot].All(char.IsDigit))
                lines.Add(new GuideLine(line[..dot], false, Parts(line[(dot + 2)..])));
            else if (line.StartsWith("- ", StringComparison.Ordinal))
                lines.Add(new GuideLine(null, true, Parts(line[2..])));
            else lines.Add(new GuideLine(null, false, Parts(line)));
        }
        Close();
        return topics;
    }

    /// <summary>`like this` is a key or a command; **like this** stands out.</summary>
    private static IReadOnlyList<GuidePart> Parts(string text)
    {
        var parts = new List<GuidePart>();
        var at = 0;
        while (at < text.Length)
        {
            var (mark, key) = text[at] == '`' ? ("`", true) : text.AsSpan(at).StartsWith("**") ? ("**", false) : ("", false);
            if (mark.Length > 0 && text.IndexOf(mark, at + mark.Length, StringComparison.Ordinal) is > 0 and var end)
            {
                parts.Add(new GuidePart(text[(at + mark.Length)..end], IsKey: key, IsStrong: !key));
                at = end + mark.Length;
                continue;
            }
            var next = text.IndexOfAny(['`', '*'], at + 1);
            if (next < 0) next = text.Length;
            parts.Add(new GuidePart(text[at..next]));
            at = next;
        }
        return parts;
    }
}
