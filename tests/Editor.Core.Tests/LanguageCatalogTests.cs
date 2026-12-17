using Editor.Core.Languages;
using TextMateSharp.Grammars;
using Xunit;

namespace Editor.Core.Tests;

public sealed class LanguageCatalogTests
{
    private static readonly RegistryOptions RegistryOptions = new(ThemeName.DarkPlus);
    private static readonly EditorLanguageCatalog Catalog = new(RegistryOptions);

    [Fact]
    public void Catalog_contains_all_grammars_and_the_plain_text_fallback()
    {
        Assert.Equal(63, Catalog.All.Count);
        Assert.Equal(62, Catalog.All
            .Where(language => language.Id != "plaintext")
            .Select(language => language.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count());
        Assert.Equal("csharp", Catalog.Default.Id);
        Assert.Null(Catalog.PlainText.TextMateScope);
        Assert.Null(Catalog.PlainText.FoldingStrategy);
        Assert.Equal("plaintext", Catalog.PlainText.Id);
    }

    [Theory]
    [InlineData("Program.cs", "csharp")]
    [InlineData("script.csx", "csharp")]
    [InlineData("data.json", "json")]
    [InlineData("data.jsonc", "jsonc")]
    [InlineData(".eslintrc.json", "jsonc")]
    [InlineData("index.tsx", "typescriptreact")]
    [InlineData("index.ts", "typescript")]
    [InlineData("script.py", "python")]
    [InlineData("README.md", "markdown")]
    [InlineData("config.yml", "yaml")]
    [InlineData("page.html", "html")]
    [InlineData("App.axaml", "xml")]
    [InlineData("App.xaml", "xml")]
    [InlineData("app.config", "xml")]
    [InlineData("app.manifest", "xml")]
    [InlineData("Dockerfile", "dockerfile")]
    [InlineData("Makefile", "makefile")]
    [InlineData("my.dockerfile", "dockerfile")]
    [InlineData("notes.unknown", "plaintext")]
    [InlineData("README", "plaintext")]
    [InlineData("", "plaintext")]
    [InlineData(null, "plaintext")]
    public void FindByFileName_maps_names_and_extensions(string? fileName, string expectedId)
    {
        Assert.Equal(expectedId, Catalog.FindByFileName(fileName).Id);
    }

    [Fact]
    public void Catalog_uses_aliases_for_display_names_and_deduplicates_diff()
    {
        Assert.Equal("C#", Catalog.FindById("csharp")?.Name);
        Assert.Equal("JSON with Comments", Catalog.FindById("jsonc")?.Name);
        Assert.Single(Catalog.All, language => language.Id == "diff");
        Assert.Equal("source.cs", Catalog.FindById("csharp")?.TextMateScope);
        Assert.Equal("text.xml", Catalog.FindById("xml")?.TextMateScope);
    }

    [Fact]
    public void Folding_strategies_are_assigned_by_language_family()
    {
        foreach (var id in new[] { "csharp", "javascript", "typescriptreact", "json", "jsonc", "php", "rust" })
        {
            Assert.NotNull(Catalog.FindById(id)?.FoldingStrategy);
        }

        foreach (var id in new[] { "python", "yaml", "coffeescript", "fsharp", "jade", "dockercompose" })
        {
            Assert.NotNull(Catalog.FindById(id)?.FoldingStrategy);
        }

        Assert.NotNull(Catalog.FindById("html")?.FoldingStrategy);
        Assert.NotNull(Catalog.FindById("xml")?.FoldingStrategy);
        Assert.NotNull(Catalog.FindById("xsl")?.FoldingStrategy);
        Assert.NotNull(Catalog.FindById("markdown")?.FoldingStrategy);

        foreach (var id in new[] { "plaintext", "diff", "log", "clojure", "ruby" })
        {
            Assert.Null(Catalog.FindById(id)?.FoldingStrategy);
        }
    }
}
