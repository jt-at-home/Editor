using Avalonia;
using Avalonia.Markup.Xaml.Styling;

namespace Editor.Views;

/// <summary>
/// Registers application-scoped styles and resources on first use. This keeps
/// editor and Markdown visual stacks out of an empty shell startup until they
/// are actually needed.
/// </summary>
internal static class DeferredThemeLoader
{
    private static readonly HashSet<string> LoadedStyles = new(StringComparer.Ordinal);
    private static readonly HashSet<string> LoadedResources = new(StringComparer.Ordinal);

    public static void EnsureStyle(string source)
    {
        if (LoadedStyles.Contains(source))
        {
            return;
        }

        if (Application.Current is not { } application)
        {
            return;
        }

        application.Styles.Add(new StyleInclude(new Uri("avares://Editor/"))
        {
            Source = new Uri(source)
        });
        LoadedStyles.Add(source);
    }

    public static void EnsureResources(string source)
    {
        if (LoadedResources.Contains(source))
        {
            return;
        }

        if (Application.Current is not { } application)
        {
            return;
        }

        application.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Editor/"))
        {
            Source = new Uri(source)
        });
        LoadedResources.Add(source);
    }
}
