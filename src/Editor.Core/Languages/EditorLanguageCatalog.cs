using Editor.Core.Folding;
using TextMateSharp.Grammars;

namespace Editor.Core.Languages;

/// <summary>
/// Builds the editor language list from the TextMateSharp grammar package and
/// assigns folding strategies by language family.
/// </summary>
public sealed class EditorLanguageCatalog
{
    private static readonly IFoldingStrategy CLikeFolding = new BracketFoldingStrategy(BracketLexicalProfile.CLike);
    private static readonly IFoldingStrategy CSharpFolding = new BracketFoldingStrategy(BracketLexicalProfile.CSharp);
    private static readonly IFoldingStrategy JavaFolding = new BracketFoldingStrategy(BracketLexicalProfile.Java);
    private static readonly IFoldingStrategy JavaScriptFolding = new BracketFoldingStrategy(BracketLexicalProfile.JavaScript);
    private static readonly IFoldingStrategy GoFolding = new BracketFoldingStrategy(BracketLexicalProfile.Go);
    private static readonly IFoldingStrategy CssFolding = new BracketFoldingStrategy(BracketLexicalProfile.Css);
    private static readonly IFoldingStrategy ScssFolding = new BracketFoldingStrategy(BracketLexicalProfile.Scss);
    private static readonly IFoldingStrategy JsonFolding = new BracketFoldingStrategy(BracketLexicalProfile.Json);
    private static readonly IFoldingStrategy JsonWithCommentsFolding = new BracketFoldingStrategy(BracketLexicalProfile.JsonWithComments);
    private static readonly IFoldingStrategy PhpFolding = new BracketFoldingStrategy(BracketLexicalProfile.Php);
    private static readonly IFoldingStrategy PowerShellFolding = new BracketFoldingStrategy(BracketLexicalProfile.PowerShell);
    private static readonly IFoldingStrategy RFolding = new BracketFoldingStrategy(BracketLexicalProfile.R);
    private static readonly IFoldingStrategy SwiftFolding = new BracketFoldingStrategy(BracketLexicalProfile.Swift);
    private static readonly IFoldingStrategy DartFolding = new BracketFoldingStrategy(BracketLexicalProfile.Dart);
    private static readonly IFoldingStrategy GroovyFolding = new BracketFoldingStrategy(BracketLexicalProfile.Groovy);
    private static readonly IFoldingStrategy XmlFolding = new XmlFoldingStrategyAdapter();
    private static readonly IFoldingStrategy HtmlFolding = new HtmlFoldingStrategy();
    private static readonly IFoldingStrategy IndentationFolding = new IndentationFoldingStrategy();
    private static readonly IFoldingStrategy MarkdownFolding = new MarkdownHeadingFoldingStrategy();

    private static readonly IReadOnlyDictionary<string, IFoldingStrategy> FoldingByLanguageId =
        new Dictionary<string, IFoldingStrategy>(StringComparer.OrdinalIgnoreCase)
        {
            // Brace/bracket languages.
            ["c"] = CLikeFolding,
            ["cpp"] = CLikeFolding,
            ["cuda-cpp"] = CLikeFolding,
            ["hlsl"] = CLikeFolding,
            ["objective-c"] = CLikeFolding,
            ["objective-cpp"] = CLikeFolding,
            ["rust"] = CLikeFolding,
            ["shaderlab"] = CLikeFolding,
            ["csharp"] = CSharpFolding,
            ["java"] = JavaFolding,
            ["javascript"] = JavaScriptFolding,
            ["javascriptreact"] = JavaScriptFolding,
            ["typescript"] = JavaScriptFolding,
            ["typescriptreact"] = JavaScriptFolding,
            ["go"] = GoFolding,
            ["css"] = CssFolding,
            ["scss"] = ScssFolding,
            ["less"] = ScssFolding,
            ["json"] = JsonFolding,
            ["jsonc"] = JsonWithCommentsFolding,
            ["php"] = PhpFolding,
            ["powershell"] = PowerShellFolding,
            ["r"] = RFolding,
            ["swift"] = SwiftFolding,
            ["dart"] = DartFolding,
            ["groovy"] = GroovyFolding,

            // Markup and heading-based languages.
            ["html"] = HtmlFolding,
            ["xml"] = XmlFolding,
            ["xsl"] = XmlFolding,
            ["markdown"] = MarkdownFolding,

            // Indentation-based languages.
            ["coffeescript"] = IndentationFolding,
            ["dockercompose"] = IndentationFolding,
            ["fsharp"] = IndentationFolding,
            ["jade"] = IndentationFolding,
            ["python"] = IndentationFolding,
            ["yaml"] = IndentationFolding,
        };

    private static readonly IReadOnlyDictionary<string, string[]> ExtraExtensions =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["xml"] = [".config", ".manifest"]
        };

    private readonly Dictionary<string, EditorLanguage> _languagesById;
    private readonly (string Extension, EditorLanguage Language)[] _extensionMatches;

    public EditorLanguageCatalog(RegistryOptions registryOptions)
    {
        ArgumentNullException.ThrowIfNull(registryOptions);

        var languages = registryOptions.GetAvailableLanguages()
            .GroupBy(language => language.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(language => CreateLanguage(language, registryOptions))
            .OrderBy(language => language.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var plainText = new EditorLanguage("plaintext", "Plain Text", [], null, null);
        languages.Add(plainText);

        All = languages;
        Default = languages.FirstOrDefault(language =>
                      string.Equals(language.Id, "csharp", StringComparison.OrdinalIgnoreCase))
                  ?? plainText;
        PlainText = plainText;

        _languagesById = languages.ToDictionary(language => language.Id, StringComparer.OrdinalIgnoreCase);
        _extensionMatches = languages
            .SelectMany(language => language.Extensions
                .Where(IsMatchableExtension)
                .Select(extension => (Extension: extension, Language: language)))
            .OrderByDescending(match => match.Extension.Length)
            .ToArray();
    }

    public IReadOnlyList<EditorLanguage> All { get; }

    public EditorLanguage Default { get; }

    public EditorLanguage PlainText { get; }

    public EditorLanguage? FindById(string id)
    {
        return _languagesById.GetValueOrDefault(id);
    }

    /// <summary>
    /// Finds the language for a file by matching its name against the grammar's
    /// extension entries. Longer suffixes (for example ".eslintrc.json") win
    /// over shorter ones such as ".json".
    /// </summary>
    public EditorLanguage FindByFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return PlainText;
        }

        if (_languagesById.TryGetValue(fileName, out var languageWithMatchingName))
        {
            return languageWithMatchingName;
        }

        foreach (var match in _extensionMatches)
        {
            if (fileName.EndsWith(match.Extension, StringComparison.OrdinalIgnoreCase))
            {
                return match.Language;
            }
        }

        return PlainText;
    }

    private static EditorLanguage CreateLanguage(Language language, RegistryOptions registryOptions)
    {
        var extensions = (language.Extensions ?? [])
            .Concat(ExtraExtensions.TryGetValue(language.Id, out var extra) ? extra : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var aliases = language.Aliases ?? [];
        var displayName = aliases.FirstOrDefault(alias => !string.IsNullOrWhiteSpace(alias)) ?? language.Id;

        FoldingByLanguageId.TryGetValue(language.Id, out var foldingStrategy);

        return new EditorLanguage(
            language.Id,
            displayName,
            extensions,
            registryOptions.GetScopeByLanguageId(language.Id),
            foldingStrategy);
    }

    private static bool IsMatchableExtension(string extension)
    {
        return !string.IsNullOrWhiteSpace(extension)
               && !extension.Contains('*')
               && !extension.Contains('?');
    }
}
