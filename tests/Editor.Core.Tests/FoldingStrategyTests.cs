using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using Editor.Core.Folding;
using Xunit;

namespace Editor.Core.Tests;

public sealed class FoldingStrategyTests
{
    [Fact]
    public void Bracket_folding_ignores_braces_in_comments_strings_and_char_literals()
    {
        const string text = """
            class A
            {
                void M()
                {
                    var value = "{";
                    var verbatim = @"also }";
                    // }
                    /* { */
                }
            }
            """;

        var (document, folds) = CreateFoldsWithDocument(text, new BracketFoldingStrategy(BracketLexicalProfile.CSharp));
        Assert.Equal(2, folds.Count);
        Assert.Equal(new[] { 2, 4 }, folds.Select(fold => document.GetLineByOffset(fold.StartOffset).LineNumber).ToArray());
    }

    [Fact]
    public void Bracket_folding_ignores_braces_in_javascript_template_literals_and_go_raw_strings()
    {
        const string js = "const value = `{`;\nconst other = `}`;\nfunction run()\n{\n}\n";
        var jsFolds = CreateFolds(js, new BracketFoldingStrategy(BracketLexicalProfile.JavaScript));
        Assert.Single(jsFolds);

        const string go = "const raw = `{`\nfunc run() {\n}\n";
        var goFolds = CreateFolds(go, new BracketFoldingStrategy(BracketLexicalProfile.Go));
        Assert.Single(goFolds);
    }

    [Fact]
    public void Bracket_folding_handles_json_objects_and_arrays()
    {
        const string json = """
            {
              "items": [
                1,
                2
              ]
            }
            """;

        var folds = CreateFolds(json, new BracketFoldingStrategy(BracketLexicalProfile.Json));
        Assert.Equal(["{...}", "[...]"], folds.Select(f => f.Name).ToArray());
    }

    [Fact]
    public void Bracket_folding_ignores_unmatched_closing_brackets()
    {
        const string text = "}\n{\n}\n";
        var (document, folds) = CreateFoldsWithDocument(text, new BracketFoldingStrategy(BracketLexicalProfile.Json));
        Assert.Single(folds);
        Assert.Equal(2, document.GetLineByOffset(folds[0].StartOffset).LineNumber);
        Assert.Equal(3, document.GetLineByOffset(folds[0].EndOffset).LineNumber);
    }

    [Fact]
    public void Xml_folding_uses_the_built_in_xml_parser()
    {
        const string xml = """
            <root>
              <child>
                value
              </child>
            </root>
            """;

        var folds = CreateFolds(xml, new XmlFoldingStrategyAdapter());
        Assert.Equal(2, folds.Count);
    }

    [Fact]
    public void Html_folding_handles_raw_text_void_and_self_closing_elements()
    {
        const string html = """
            <html>
              <body>
                <img src="x">
                <div class="a">
                  <span>one</span>
                </div>
                <script>
                  const value = "<div>";
                </script>
              </body>
            </html>
            """;

        var folds = CreateFolds(html, new HtmlFoldingStrategy());
        Assert.Equal(4, folds.Count);
        Assert.All(folds, fold => Assert.True(fold.EndOffset > fold.StartOffset));
    }

    [Fact]
    public void Indentation_folding_folds_python_blocks_and_ignores_blank_and_comment_lines()
    {
        const string python = """
            def outer():
                # a comment at the block's indentation
                if ready:
                    run()

            # column-zero comment
            next_value = 1
            """;

        var (document, folds) = CreateFoldsWithDocument(python, new IndentationFoldingStrategy());
        Assert.Equal(2, folds.Count);
        Assert.Equal(new[] { 1, 3 }, folds.Select(fold => document.GetLineByOffset(fold.StartOffset).LineNumber).ToArray());
        Assert.Equal(new[] { 4, 4 }, folds.Select(fold => document.GetLineByOffset(fold.EndOffset).LineNumber).ToArray());
    }

    [Fact]
    public void Markdown_folding_creates_sections_until_the_next_same_or_higher_heading()
    {
        const string markdown = """
            # One
            text
            ## Two
            more
            ### Three
            deepest
            ## Four
            end
            """;

        var folds = CreateFolds(markdown, new MarkdownHeadingFoldingStrategy());
        Assert.Equal(4, folds.Count);
        Assert.All(folds, fold => Assert.True(fold.EndOffset > fold.StartOffset));
    }

    [Fact]
    public void Markdown_folding_ignores_headings_inside_fences_and_front_matter()
    {
        const string markdown = """
            ---
            title: Demo
            ---
            # Real

            ```markdown
            # Not a heading
            ```

            ## Also real
            text
            """;

        var folds = CreateFolds(markdown, new MarkdownHeadingFoldingStrategy());
        Assert.Equal(2, folds.Count);
    }

    [Fact]
    public void Markdown_folding_supports_setext_headings()
    {
        const string markdown = """
            Title
            =====
            body

            Subtitle
            --------
            body
            """;

        var folds = CreateFolds(markdown, new MarkdownHeadingFoldingStrategy());
        Assert.Equal(2, folds.Count);
    }

    [Fact]
    public void All_strategies_return_sorted_foldings()
    {
        const string csharp = "class A\n{\n  void B()\n  {\n  }\n}\n";
        const string python = "def f():\n    x = 1\n    if x:\n        pass\n";
        const string html = "<div>\n  <span>x</span>\n</div>\n";
        const string markdown = "# One\nbody\n## Two\nbody\n";

        var strategies = new IFoldingStrategy[]
        {
            new BracketFoldingStrategy(BracketLexicalProfile.CSharp),
            new IndentationFoldingStrategy(),
            new HtmlFoldingStrategy(),
            new MarkdownHeadingFoldingStrategy()
        };
        var documents = new[] { csharp, python, html, markdown };

        for (var i = 0; i < strategies.Length; i++)
        {
            var folds = CreateFolds(documents[i], strategies[i]);
            Assert.Equal(folds.OrderBy(fold => fold.StartOffset).Select(fold => fold.StartOffset), folds.Select(fold => fold.StartOffset));
        }
    }

    private static IReadOnlyList<NewFolding> CreateFolds(string text, IFoldingStrategy strategy)
    {
        return CreateFoldsWithDocument(text, strategy).Folds;
    }

    private static (TextDocument Document, IReadOnlyList<NewFolding> Folds) CreateFoldsWithDocument(
        string text,
        IFoldingStrategy strategy)
    {
        var document = new TextDocument(text);
        return (document, strategy.CreateFoldings(document).Foldings);
    }
}
