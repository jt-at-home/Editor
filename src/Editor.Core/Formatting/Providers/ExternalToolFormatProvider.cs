namespace Editor.Core.Formatting.Providers;

internal sealed class ExternalToolFormatProvider : IDocumentFormatProvider
{
    private static readonly IReadOnlyDictionary<string, string> DefaultExtensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["c"] = ".c",
            ["cpp"] = ".cpp",
            ["cuda-cpp"] = ".cu",
            ["objective-c"] = ".m",
            ["objective-cpp"] = ".mm",
            ["java"] = ".java",
            ["javascript"] = ".js",
            ["javascriptreact"] = ".jsx",
            ["typescript"] = ".ts",
            ["typescriptreact"] = ".tsx",
            ["html"] = ".html",
            ["css"] = ".css",
            ["scss"] = ".scss",
            ["less"] = ".less",
            ["jsonc"] = ".jsonc",
            ["markdown"] = ".md",
            ["yaml"] = ".yaml",
            ["dockercompose"] = ".yaml",
            ["handlebars"] = ".hbs",
            ["python"] = ".py",
            ["go"] = ".go",
            ["rust"] = ".rs"
        };

    private static readonly IReadOnlyList<string> WebLanguages =
    [
        "javascript", "javascriptreact", "typescript", "typescriptreact", "html",
        "css", "scss", "less", "jsonc", "markdown", "yaml", "dockercompose", "handlebars"
    ];

    private static readonly IReadOnlyList<string> CLanguages =
    [
        "c", "cpp", "cuda-cpp", "objective-c", "objective-cpp", "java"
    ];

    private static readonly IReadOnlyList<ExternalToolSpec> Tools =
    [
        new(
            "Prettier",
            "prettier",
            WebLanguages,
            (_, path) => ["--stdin-filepath", path]),
        new(
            "clang-format",
            "clang-format",
            CLanguages,
            (_, path) => ["--style=file", "--assume-filename=" + path]),
        new(
            "Black",
            "black",
            ["python"],
            (_, path) => ["--quiet", "--stdin-filename", path, "-"]),
        new(
            "Ruff",
            "ruff",
            ["python"],
            (_, path) => ["format", "--stdin-filename", path, "--quiet", "-"]),
        new(
            "YAPF",
            "yapf",
            ["python"],
            (_, _) => []),
        new(
            "gofmt",
            "gofmt",
            ["go"],
            (_, _) => []),
        new(
            "rustfmt",
            "rustfmt",
            ["rust"],
            (_, _) => [])
    ];

    private readonly IReadOnlyList<ExternalToolSpec> _tools;
    private readonly IExecutableLocator _executableLocator;
    private readonly IExternalProcessRunner _processRunner;
    private readonly TimeSpan _timeout;

    public ExternalToolFormatProvider()
        : this(Tools, new PathExecutableLocator(), new ExternalProcessRunner(), TimeSpan.FromSeconds(15))
    {
    }

    internal ExternalToolFormatProvider(
        IExecutableLocator executableLocator,
        IExternalProcessRunner processRunner,
        TimeSpan? timeout = null)
        : this(Tools, executableLocator, processRunner, timeout ?? TimeSpan.FromSeconds(15))
    {
    }

    internal ExternalToolFormatProvider(
        IReadOnlyList<ExternalToolSpec> tools,
        IExecutableLocator executableLocator,
        IExternalProcessRunner processRunner,
        TimeSpan timeout)
    {
        _tools = tools;
        _executableLocator = executableLocator;
        _processRunner = processRunner;
        _timeout = timeout;
    }

    public string Name => "External formatter";

    public bool CanFormat(string languageId)
    {
        return _tools.Any(tool => Supports(tool, languageId));
    }

    public async Task<DocumentFormatResult> FormatAsync(
        DocumentFormatRequest request,
        CancellationToken cancellationToken)
    {
        var candidates = _tools.Where(tool => Supports(tool, request.LanguageId)).ToArray();
        var selectedTool = candidates
            .Select(tool => (Tool: tool, Executable: _executableLocator.FindExecutable(tool.ExecutableName)))
            .FirstOrDefault(candidate => candidate.Executable is not null);

        if (selectedTool.Tool is null || selectedTool.Executable is null)
        {
            var names = string.Join(", ", candidates.Select(tool => tool.Name).Distinct(StringComparer.OrdinalIgnoreCase));
            return DocumentFormatResult.Unsupported(
                $"No formatter tool is installed for '{request.LanguageId}'. Install one of: {names}.");
        }

        var inputPath = ResolveInputPath(request);
        var workingDirectory = ResolveWorkingDirectory(request.FilePath);
        var arguments = selectedTool.Tool.CreateArguments(request, inputPath);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(_timeout);

        ExternalProcessResult processResult;
        try
        {
            processResult = await _processRunner
                .RunAsync(
                    selectedTool.Executable,
                    arguments,
                    request.Text,
                    workingDirectory,
                    timeoutSource.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return DocumentFormatResult.Failed(
                selectedTool.Tool.Name,
                $"{selectedTool.Tool.Name} did not finish within {_timeout.TotalSeconds:0} seconds.");
        }
        catch (Exception exception)
        {
            return DocumentFormatResult.Failed(
                selectedTool.Tool.Name,
                $"Could not run {selectedTool.Tool.Name}: {exception.Message}");
        }

        if (processResult.ExitCode != 0)
        {
            var details = string.IsNullOrWhiteSpace(processResult.StandardError)
                ? processResult.StandardOutput
                : processResult.StandardError;
            details = details.Trim();
            if (details.Length > 4000)
            {
                details = details[..4000] + Environment.NewLine + "...";
            }

            var message = $"{selectedTool.Tool.Name} failed with exit code {processResult.ExitCode}.";
            if (details.Length > 0)
            {
                message += Environment.NewLine + Environment.NewLine + details;
            }

            return DocumentFormatResult.Failed(selectedTool.Tool.Name, message);
        }

        return DocumentFormatResult.Success(processResult.StandardOutput, selectedTool.Tool.Name);
    }

    private static bool Supports(ExternalToolSpec tool, string languageId)
    {
        return tool.LanguageIds.Contains(languageId, StringComparer.OrdinalIgnoreCase);
    }

    private static string ResolveInputPath(DocumentFormatRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.FilePath))
        {
            return request.FilePath;
        }

        return "Untitled" + DefaultExtensions.GetValueOrDefault(request.LanguageId, string.Empty);
    }

    private static string? ResolveWorkingDirectory(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(filePath);
        return string.IsNullOrEmpty(directory) || !Directory.Exists(directory) ? null : directory;
    }
}
