using Editor.Core.Formatting;
using Editor.Core.Formatting.Providers;
using Xunit;

namespace Editor.Core.Tests;

public sealed class DocumentFormatterTests
{
    [Fact]
    public void Request_detects_lf_and_crlf_line_endings()
    {
        Assert.Equal("\n", DocumentFormatRequest.Create("csharp", "a\nb", null).NewLine);
        Assert.Equal("\r\n", DocumentFormatRequest.Create("csharp", "a\r\nb", null).NewLine);
    }

    [Fact]
    public async Task Formats_csharp_with_csharpier()
    {
        var input = "public class Sample{public int Value{get;set;}}";

        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("csharp", input, null));

        Assert.Equal(DocumentFormatStatus.Success, result.Status);
        Assert.Equal("CSharpier", result.FormatterName);
        Assert.NotEqual(input, result.Text);
        Assert.Contains("public class Sample", result.Text);
        Assert.Contains("public int Value { get; set; }", result.Text);
        Assert.Contains("\n", result.Text);
    }

    [Fact]
    public async Task Formats_csharp_using_requested_line_endings()
    {
        var result = await new DocumentFormatter().FormatAsync(
            new DocumentFormatRequest(
                "csharp",
                "public class Sample{public int Value{get;set;}}",
                null,
                "\r\n"));

        Assert.True(result.IsSuccess);
        Assert.Contains("\r\n", result.Text);
        Assert.DoesNotContain("\n", result.Text!.Replace("\r\n", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Formats_xml_with_csharpier()
    {
        var input = "<root><child>value</child></root>";

        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("xml", input, null));

        Assert.Equal(DocumentFormatStatus.Success, result.Status);
        Assert.Equal("CSharpier", result.FormatterName);
        Assert.NotEqual(input, result.Text);
        Assert.Contains("<root>", result.Text);
        Assert.Contains("<child>value</child>", result.Text);
        Assert.Contains("\n    <child>value</child>", result.Text);
    }

    [Fact]
    public async Task Formats_json_with_two_space_indentation()
    {
        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("json", "{\"name\":\"Editor\",\"items\":[1,2]}", null));

        Assert.True(result.IsSuccess);
        Assert.Equal("System.Text.Json", result.FormatterName);
        Assert.Equal(
            "{\n  \"name\": \"Editor\",\n  \"items\": [\n    1,\n    2\n  ]\n}",
            result.Text);
    }

    [Fact]
    public async Task Preserves_json_trailing_newline_and_uses_requested_newline()
    {
        var result = await new DocumentFormatter().FormatAsync(
            new DocumentFormatRequest("json", "{\"a\":1}\n", null, "\r\n"));

        Assert.True(result.IsSuccess);
        Assert.Equal("{\r\n  \"a\": 1\r\n}\r\n", result.Text);
    }

    [Fact]
    public async Task Invalid_json_reports_content_error_without_output()
    {
        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("json", "{not json", null));

        Assert.Equal(DocumentFormatStatus.InvalidContent, result.Status);
        Assert.Null(result.Text);
        Assert.Contains("not valid JSON", result.Message);
    }

    [Fact]
    public async Task Invalid_csharp_reports_diagnostics_without_output()
    {
        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("csharp", "public class Broken {", null));

        Assert.Equal(DocumentFormatStatus.InvalidContent, result.Status);
        Assert.Null(result.Text);
        Assert.Contains("syntax errors", result.Message);
    }

    [Fact]
    public async Task Invalid_xml_reports_content_error_without_output()
    {
        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("xml", "<root><child></root>", null));

        Assert.Equal(DocumentFormatStatus.InvalidContent, result.Status);
        Assert.Null(result.Text);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task Unsupported_language_reports_no_formatter()
    {
        var result = await new DocumentFormatter().FormatAsync(
            DocumentFormatRequest.Create("plaintext", "hello", null));

        Assert.Equal(DocumentFormatStatus.Unsupported, result.Status);
        Assert.Null(result.Text);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task Empty_formatter_output_does_not_replace_a_nonempty_document()
    {
        var formatter = new DocumentFormatter([new EmptyOutputProvider()]);

        var result = await formatter.FormatAsync(
            DocumentFormatRequest.Create("test", "content", null));

        Assert.Equal(DocumentFormatStatus.Failed, result.Status);
        Assert.Null(result.Text);
        Assert.Contains("no output", result.Message);
    }

    [Fact]
    public async Task External_tool_provider_uses_prettier_for_javascript_and_passes_file_path()
    {
        var filePath = Path.Combine(Path.GetTempPath(), "editor-format-test.js");
        var locator = new FakeExecutableLocator().Add("prettier", "/opt/tools/prettier");
        var runner = new FakeProcessRunner(new ExternalProcessResult(0, "formatted", string.Empty));
        var provider = new ExternalToolFormatProvider(locator, runner);

        var result = await provider.FormatAsync(
            DocumentFormatRequest.Create("javascript", "var x=1;", filePath),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Prettier", result.FormatterName);
        Assert.Equal("formatted", result.Text);
        Assert.Equal("/opt/tools/prettier", runner.ExecutablePath);
        Assert.Equal(new[] { "--stdin-filepath", filePath }, runner.Arguments);
        Assert.Equal("var x=1;", runner.Input);
        Assert.Equal(Path.GetDirectoryName(filePath), runner.WorkingDirectory);
    }

    [Fact]
    public async Task External_tool_provider_skips_unavailable_python_tools()
    {
        var locator = new FakeExecutableLocator().Add("ruff", "/opt/tools/ruff");
        var runner = new FakeProcessRunner(new ExternalProcessResult(0, "formatted", string.Empty));
        var provider = new ExternalToolFormatProvider(locator, runner);

        var result = await provider.FormatAsync(
            DocumentFormatRequest.Create("python", "x=1", null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Ruff", result.FormatterName);
        Assert.Equal("/opt/tools/ruff", runner.ExecutablePath);
        Assert.Equal(
            new[] { "format", "--stdin-filename", "Untitled.py", "--quiet", "-" },
            runner.Arguments);
        Assert.Null(runner.WorkingDirectory);
    }

    [Fact]
    public async Task Missing_external_tools_report_installation_names()
    {
        var provider = new ExternalToolFormatProvider(
            new FakeExecutableLocator(),
            new FakeProcessRunner(new ExternalProcessResult(0, string.Empty, string.Empty)));

        var result = await provider.FormatAsync(
            DocumentFormatRequest.Create("javascript", "var x=1;", null),
            CancellationToken.None);

        Assert.Equal(DocumentFormatStatus.Unsupported, result.Status);
        Assert.Contains("Prettier", result.Message);
    }

    [Fact]
    public async Task External_tool_failure_includes_stderr()
    {
        var locator = new FakeExecutableLocator().Add("prettier", "/opt/tools/prettier");
        var runner = new FakeProcessRunner(new ExternalProcessResult(1, string.Empty, "syntax error"));
        var provider = new ExternalToolFormatProvider(locator, runner);

        var result = await provider.FormatAsync(
            DocumentFormatRequest.Create("javascript", "var x=1;", null),
            CancellationToken.None);

        Assert.Equal(DocumentFormatStatus.Failed, result.Status);
        Assert.Contains("Prettier", result.Message);
        Assert.Contains("syntax error", result.Message);
    }

    [Fact]
    public async Task External_tool_timeout_is_reported()
    {
        var locator = new FakeExecutableLocator().Add("prettier", "/opt/tools/prettier");
        var runner = new FakeProcessRunner(
            async cancellationToken =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return new ExternalProcessResult(0, string.Empty, string.Empty);
            });
        var provider = new ExternalToolFormatProvider(locator, runner, TimeSpan.FromMilliseconds(20));

        var result = await provider.FormatAsync(
            DocumentFormatRequest.Create("javascript", "var x=1;", null),
            CancellationToken.None);

        Assert.Equal(DocumentFormatStatus.Failed, result.Status);
        Assert.Contains("did not finish", result.Message);
    }

    private sealed class EmptyOutputProvider : IDocumentFormatProvider
    {
        public string Name => "Empty";

        public bool CanFormat(string languageId) => true;

        public Task<DocumentFormatResult> FormatAsync(
            DocumentFormatRequest request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(DocumentFormatResult.Success(string.Empty, Name));
        }
    }

    private sealed class FakeExecutableLocator : IExecutableLocator
    {
        private readonly Dictionary<string, string> _executables = new(StringComparer.Ordinal);

        public FakeExecutableLocator Add(string name, string path)
        {
            _executables[name] = path;
            return this;
        }

        public string? FindExecutable(string executableName)
        {
            return _executables.GetValueOrDefault(executableName);
        }
    }

    private sealed class FakeProcessRunner : IExternalProcessRunner
    {
        private readonly Func<CancellationToken, Task<ExternalProcessResult>> _handler;

        public FakeProcessRunner(ExternalProcessResult result)
            : this(_ => Task.FromResult(result))
        {
        }

        public FakeProcessRunner(Func<CancellationToken, Task<ExternalProcessResult>> handler)
        {
            _handler = handler;
        }

        public string? ExecutablePath { get; private set; }

        public IReadOnlyList<string>? Arguments { get; private set; }

        public string? Input { get; private set; }

        public string? WorkingDirectory { get; private set; }

        public Task<ExternalProcessResult> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            string input,
            string? workingDirectory,
            CancellationToken cancellationToken)
        {
            ExecutablePath = executablePath;
            Arguments = arguments;
            Input = input;
            WorkingDirectory = workingDirectory;
            return _handler(cancellationToken);
        }
    }
}
