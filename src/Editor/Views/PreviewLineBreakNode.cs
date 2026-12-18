using Avalonia.Controls.Documents;
using LiveMarkdown.Avalonia;
using Markdig.Syntax.Inlines;
using Inline = Avalonia.Controls.Documents.Inline;

namespace Editor.Views;

/// <summary>
/// Standard Markdown soft line breaks join lines with a space; only hard breaks
/// (two trailing spaces or a trailing backslash) produce a visual line break.
/// </summary>
internal sealed class PreviewLineBreakNode : InlineNode<LineBreakInline>
{
    private readonly Run _run = new();

    public override Inline Inline => _run;

    protected override bool UpdateCore(
        DocumentNode documentNode,
        LineBreakInline lineBreak,
        in ObservableStringBuilderChangedEventArgs change,
        CancellationToken cancellationToken)
    {
        _run.Text = lineBreak.IsHard ? "\n" : " ";
        return true;
    }
}
