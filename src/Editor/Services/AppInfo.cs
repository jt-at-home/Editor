using System.Reflection;

namespace Editor.Services;

public static class AppInfo
{
    public const string Name = "Editor";
    public const string Description = "A Linux desktop text editor built with Avalonia.";
    public const string RepositoryUrl = "https://github.com/jt-at-home/Editor";
    public const string ReleasesUrl = "https://github.com/jt-at-home/Editor/releases";
    public const string IssuesUrl = "https://github.com/jt-at-home/Editor/issues";
    public const string LicenseUrl = "https://github.com/jt-at-home/Editor/blob/main/LICENSE";
    public const string Credits = "Built with .NET 10, Avalonia, AvaloniaEdit, LiveMarkdown.Avalonia, Markdig and CSharpier.";
    public const string Copyright = "Copyright © 2026 jt-at-home";

    public static string Version { get; } = GetVersion();

    private static string GetVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        var informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var metadataIndex = informational.IndexOf('+');
            return metadataIndex >= 0 ? informational[..metadataIndex] : informational;
        }

        return assembly.GetName().Version is { } version
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : "0.0.0";
    }
}
